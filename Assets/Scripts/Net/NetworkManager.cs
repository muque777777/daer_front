using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using ChangPai.Proto;
using Google.Protobuf;
using UnityEngine;
using Api = Daer.Api;

namespace ChangPai.Net
{
    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting,
    }

    /// <summary>
    /// 网络核心：连接管理、protobuf 收发、请求响应、心跳、断线重连。
    /// 收发接口：
    ///   Send(cmd, body)                      —— 单向发送
    ///   Request(cmd, body, onResponse)       —— 请求并等待同 seq 的回包
    ///   Register&lt;T&gt;(cmd, handler)            —— 注册推送/回包处理
    /// 所有回调都在主线程执行。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkManager : MonoBehaviour
    {
        // ==================== 服务器地址（后期只改这两行） ====================
        /// <summary>PC / 编辑器使用的 WebSocket 地址（Nakama 的 /ws 需要携带登录得到的 token）。</summary>
        public const string PcServerUrl = "ws://192.168.0.23:7350/ws";

        /// <summary>微信小游戏使用的 Nakama 地址：与 PC 一样走 HTTP 认证 + WebSocket。</summary>
        public const string MiniGameServerUrl = "http://192.168.0.23:7350";
        // ======================================================================

        [Header("心跳")]
        [SerializeField] private float heartbeatInterval = 5f;
        [SerializeField] private float heartbeatTimeout = 12f;

        [Header("重连")]
        [SerializeField] private float reconnectBaseDelay = 1f;
        [SerializeField] private float reconnectMaxDelay = 10f;
        [SerializeField] private float connectTimeout = 6f;
        [SerializeField] private float reconnectRequestTimeout = 10f;

        private static NetworkManager s_instance;
        public static NetworkManager Instance => s_instance;
        public static bool Exists => s_instance != null;

        public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
        public bool IsConnected => State == ConnectionState.Connected;

        /// <summary>当前平台实际使用的服务器地址。</summary>
        public string ServerUrl => IsMiniGameRuntime ? MiniGameServerUrl : PcServerUrl;

        /// <summary>微信小游戏运行时（真机/开发者工具）走 Nakama HTTP + WS，编辑器与其他平台走 NakamaTransport。</summary>
        private static bool IsMiniGameRuntime
        {
            get
            {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }
        public long LastReceiveSeq { get; private set; }
        public int ReconnectAttempt { get; private set; }

        /// <summary>会话 token，断线重连凭据。</summary>
        public string SessionToken;
        public long PlayerId;

        public event Action<ConnectionState> StateChanged;

        /// <summary>重连完成（视图模型，供界面直接使用）。</summary>
        public event Action<ReconnectResp> ReconnectFinished;
        public event Action<string> FatalError;
        public event Action<Api.Envelope> MessageReceived;

        private enum SignalType { Connected, Closed }

        private struct Signal
        {
            public SignalType Type;
            public string Reason;
        }

        private sealed class PendingRequest
        {
            public Action<Api.Envelope> Callback;
            public float Deadline;
            public Action<string> OnTimeout;
        }

        private ITransport _transport;
        private readonly FrameCodec.FrameBuffer _frameBuffer = new FrameCodec.FrameBuffer();
        private readonly ConcurrentQueue<byte[]> _inbox = new ConcurrentQueue<byte[]>();
        private readonly ConcurrentQueue<Signal> _signals = new ConcurrentQueue<Signal>();
        private readonly Dictionary<uint, Action<Api.Envelope>> _handlers = new Dictionary<uint, Action<Api.Envelope>>();
        private Api.Envelope _pendingRoomState;
        private readonly Dictionary<uint, PendingRequest> _pending = new Dictionary<uint, PendingRequest>();

        private uint _seq;
        private float _nextHeartbeatTime;
        private float _connectDeadline;
        private bool _manualClose;
        private Coroutine _reconnectRoutine;

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            DontDestroyOnLoad(gameObject);

            _transport = CreateTransport();
            _transport.OnConnected += () => _signals.Enqueue(new Signal { Type = SignalType.Connected });
            _transport.OnClosed += reason => _signals.Enqueue(new Signal { Type = SignalType.Closed, Reason = reason });
            _transport.OnData += OnTransportData;

            _handlers[MessageIds.ReconnectResp] = HandleReconnectResp;
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        /// <summary>按平台选择传输层：微信小游戏走 Nakama HTTP+WS 实现，编辑器/PC 走 Nakama 桥接。</summary>
        private ITransport CreateTransport()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            return new WxNakamaTransport();
#else
            return new NakamaTransport();
#endif
        }

        /// <summary>Nakama 需要先做 HTTP 设备认证再连 WebSocket，留出更长的连接时间。</summary>
        private bool IsNakamaTransport
        {
            get
            {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
                return _transport is WxNakamaTransport;
#else
                return _transport is NakamaTransport;
#endif
            }
        }

        private float ConnectTimeout => IsNakamaTransport ? Mathf.Max(connectTimeout, 20f) : connectTimeout;

        private void OnApplicationPause(bool pause)
        {
            // 小游戏切后台/回前台：回到前台时如果心跳超时会自动进入重连
            if (!pause) LastReceiveTick = Time.unscaledTime;
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            ProcessSignals(now);
            ProcessIncoming();
            _transport?.Tick();
            UpdatePendingRequests(now);
            UpdateHeartbeat(now);

            if (State == ConnectionState.Connecting && now > _connectDeadline)
            {
                _transport.Close();
                HandleTransportLost("连接超时");
            }
        }

        // ============================== 对外接口 ==============================

        /// <summary>建立连接（连接成功后由业务层发送登录/重连请求）。</summary>
        public void Connect()
        {
            if (State == ConnectionState.Connected || State == ConnectionState.Connecting) return;

            _manualClose = false;
            StopReconnectRoutine();
            SetState(ConnectionState.Connecting);
            _connectDeadline = Time.unscaledTime + ConnectTimeout;
            _transport.Connect(ServerUrl);
        }

        /// <summary>主动断开（退出登录、被踢下线）。</summary>
        public void Disconnect()
        {
            _manualClose = true;
            _pendingRoomState = null;
            StopReconnectRoutine();
            FailAllPending("连接已关闭");
            _transport?.Close();
            SetState(ConnectionState.Disconnected);
        }

        /// <summary>清空会话（退出登录）。</summary>
        public void ClearSession()
        {
            SessionToken = null;
            PlayerId = 0;
            LastReceiveSeq = 0;
            _pendingRoomState = null;
            PlayerData.Clear();
        }

        /// <summary>调试用：模拟网络断开，验证重连流程（编辑器内按 R 触发）。</summary>
        public void SimulateConnectionLoss()
        {
            Debug.LogWarning("[Net] 模拟断线，开始重连流程");
            _transport?.Close();
            HandleTransportLost("模拟断线");
        }

        /// <summary>发送单向消息。</summary>
        public void Send(uint cmd, IMessage body, uint seq = 0)
        {
            if (!IsConnected)
            {
                Debug.LogWarning($"[Net][SEND][未连接] {MessageTypeName(body)} cmd={cmd}");
                return;
            }

            var payload = ProtocolCodec.Encode(cmd, seq, body);
            LogOutgoing(cmd, seq, body, payload.Length);
            _transport.Send(FrameCodec.Pack(payload));
        }

        /// <summary>打印发出消息：先显示 proto 消息名（如 CreateRoomRequest），再给出 JSON 明细。</summary>
        private static void LogOutgoing(uint cmd, uint seq, IMessage body, int byteCount)
        {
            Debug.Log($"[Net][SEND] {MessageTypeName(body)} cmd={cmd} seq={seq} bytes={byteCount}\n{ProtocolCodec.ToJson(body)}");
        }

        /// <summary>打印收到消息：先显示 proto 消息名（如 CreateRoomResponse），错误码非 0 时用警告级别。</summary>
        private static void LogIncoming(Api.Envelope envelope, bool handled)
        {
            string name = "未注册消息";
            string detail = "{}";

            if (MessageRegistry.TryGetParser(envelope.Cmd, out var parser))
            {
                try
                {
                    var message = parser.ParseFrom(envelope.Body ?? ByteString.Empty);
                    name = message.Descriptor.Name;
                    detail = ProtocolCodec.ToJson(message);
                }
                catch
                {
                    detail = envelope.Body == null || envelope.Body.Length == 0 ? "{}" : envelope.Body.ToBase64();
                }
            }
            else if (envelope.Body != null && envelope.Body.Length > 0)
            {
                detail = envelope.Body.ToBase64();
            }

            string head = $"[Net][RECV] {name} cmd={envelope.Cmd} seq={envelope.Seq} code={envelope.Code}";
            if (!string.IsNullOrEmpty(envelope.Msg)) head += $" msg={envelope.Msg}";
            if (!handled) head += "（未处理）";

            if (envelope.Code != 0) Debug.LogWarning($"{head}\n{detail}");
            else Debug.Log($"{head}\n{detail}");
        }

        /// <summary>发送消息体对应的 proto 消息名。</summary>
        private static string MessageTypeName(IMessage body)
        {
            return body == null ? "空消息体" : body.Descriptor.Name;
        }

        /// <summary>
        /// 发送请求，收到相同 seq 的回包后回调（回调在主线程）。
        /// 返回请求序号，0 表示发送失败。
        /// </summary>
        public uint Request(uint cmd, IMessage body, Action<Api.Envelope> onResponse, float timeout = 8f, Action<string> onTimeout = null)
        {
            if (!IsConnected)
            {
                onTimeout?.Invoke("未连接到服务器");
                return 0;
            }

            uint seq = NextSeq();
            _pending[seq] = new PendingRequest
            {
                Callback = onResponse,
                Deadline = Time.unscaledTime + timeout,
                OnTimeout = onTimeout,
            };
            Send(cmd, body, seq);
            return seq;
        }

        /// <summary>注册消息处理（推送或回包），相同命令号会覆盖。</summary>
        public void Register<T>(uint cmd, Action<T> handler) where T : class, IMessage<T>, new()
        {
            _handlers[cmd] = envelope =>
            {
                try { handler(ProtocolCodec.ParseBody<T>(envelope)); }
                catch (Exception e) { Debug.LogError($"[Net] 解析消息失败 cmd={cmd}: {e}"); }
            };

            // 大厅切到牌桌时房间推送可能早于牌桌注册处理器的瞬间到达，补投递一次，避免玩家列表丢失。
            if (cmd == MessageIds.RoomStatePush && _pendingRoomState != null)
            {
                var pending = _pendingRoomState;
                _pendingRoomState = null;
                Debug.Log("[Net] 补投递暂存的房间状态推送");
                _handlers[cmd](pending);
            }
        }

        public void RegisterRaw(uint cmd, Action<Api.Envelope> handler)
        {
            _handlers[cmd] = handler;
        }

        public void Unregister(uint cmd)
        {
            _handlers.Remove(cmd);
        }

        // ============================== 内部实现 ==============================

        private uint NextSeq()
        {
            _seq++;
            if (_seq == 0) _seq = 1;
            return _seq;
        }

        private void OnTransportData(byte[] buffer, int count)
        {
            if (this == null) return;
            var copy = new byte[count];
            Buffer.BlockCopy(buffer, 0, copy, 0, count);
            _inbox.Enqueue(copy);
        }

        private void ProcessSignals(float now)
        {
            while (_signals.TryDequeue(out var signal))
            {
                if (signal.Type == SignalType.Connected)
                {
                    bool wasReconnecting = State == ConnectionState.Reconnecting;
                    SetState(ConnectionState.Connected);
                    LastReceiveTick = now;
                    _nextHeartbeatTime = now + heartbeatInterval;

                    if (wasReconnecting && !string.IsNullOrEmpty(SessionToken))
                        SendReconnectRequest();
                }
                else
                {
                    if (_manualClose)
                    {
                        SetState(ConnectionState.Disconnected);
                    }
                    else
                    {
                        HandleTransportLost(signal.Reason);
                    }
                }
            }
        }

        private void ProcessIncoming()
        {
            while (_inbox.TryDequeue(out var chunk))
            {
                List<byte[]> frames;
                try { frames = _frameBuffer.Append(chunk, chunk.Length); }
                catch (Exception e)
                {
                    Debug.LogError($"[Net] 分帧异常: {e}");
                    continue;
                }

                foreach (var frame in frames)
                {
                    Api.Envelope envelope;
                    try { envelope = ProtocolCodec.Decode(frame); }
                    catch (Exception e)
                    {
                        Debug.LogError($"[Net] 信封解析失败: {e}");
                        continue;
                    }
                    Dispatch(envelope);
                }
            }
        }

        private void Dispatch(Api.Envelope envelope)
        {
            LastReceiveTick = Time.unscaledTime;
            if (envelope.Seq > LastReceiveSeq) LastReceiveSeq = envelope.Seq;

            bool handled = (envelope.Seq != 0 && _pending.ContainsKey(envelope.Seq))
                || _handlers.ContainsKey(envelope.Cmd);
            LogIncoming(envelope, handled);

            if (envelope.Seq != 0 && _pending.TryGetValue(envelope.Seq, out var pending))
            {
                _pending.Remove(envelope.Seq);
                try { pending.Callback?.Invoke(envelope); }
                catch (Exception e) { Debug.LogError($"[Net] 请求回调异常: {e}"); }
            }

            if (_handlers.TryGetValue(envelope.Cmd, out var handler))
            {
                try { handler(envelope); }
                catch (Exception e) { Debug.LogError($"[Net] 消息处理异常 cmd={envelope.Cmd}: {e}"); }
            }
            else if (envelope.Cmd == MessageIds.RoomStatePush && envelope.Code == 0)
            {
                // 场景切换期间暂时没有处理者，先暂存最新房间状态，等牌桌注册时补投递。
                _pendingRoomState = envelope;
            }

            MessageReceived?.Invoke(envelope);
        }

        private void UpdatePendingRequests(float now)
        {
            if (_pending.Count == 0) return;

            List<uint> expired = null;
            foreach (var pair in _pending)
            {
                if (pair.Value.Deadline > now) continue;
                (expired ??= new List<uint>()).Add(pair.Key);
            }

            if (expired == null) return;
            foreach (var seq in expired)
            {
                var pending = _pending[seq];
                _pending.Remove(seq);
                pending.OnTimeout?.Invoke("请求超时");
            }
        }

        private void UpdateHeartbeat(float now)
        {
            if (State != ConnectionState.Connected) return;

            // Nakama 自带 WebSocket 心跳，不能发送自定义 HeartbeatReq 信封。
            if (IsNakamaTransport) return;

            if (now - LastReceiveTick > heartbeatTimeout)
            {
                Debug.LogWarning("[Net] 心跳超时，开始重连");
                _transport.Close();
                HandleTransportLost("心跳超时");
                return;
            }

            if (now < _nextHeartbeatTime) return;

            _nextHeartbeatTime = now + heartbeatInterval;
            Send(MessageIds.HeartbeatReq, new Api.HeartbeatReq());
        }

        private void SendReconnectRequest()
        {
            var request = new Api.ReconnectReq();

            Request(MessageIds.ReconnectReq, request, envelope =>
            {
                if (envelope.Code != 0)
                {
                    FatalError?.Invoke(string.IsNullOrEmpty(envelope.Msg) ? "重连失败" : envelope.Msg);
                    return;
                }

                Api.ReconnectResp response;
                try { response = ProtocolCodec.ParseBody<Api.ReconnectResp>(envelope); }
                catch (Exception e)
                {
                    Debug.LogError($"[Net] 重连回包解析失败: {e}");
                    return;
                }

                var result = ProtoMapper.ToDomainReconnect(response);
                if (result.Player != null) PlayerData.Apply(result.Player);
                ReconnectFinished?.Invoke(result);
                Debug.Log("[Net] 重连成功");
            }, reconnectRequestTimeout, _ =>
            {
                Debug.LogWarning("[Net] 重连请求超时，继续重试");
                _transport.Close();
                HandleTransportLost("重连超时");
            });
        }

        private void HandleReconnectResp(Api.Envelope envelope)
        {
            // 重连回包由 Request 回调处理，这里只做兜底日志
            if (envelope.Code != 0)
                Debug.LogWarning($"[Net] ReconnectResp code={envelope.Code} msg={envelope.Msg}");
        }

        private void HandleTransportLost(string reason)
        {
            FailAllPending(reason);
            if (_manualClose)
            {
                SetState(ConnectionState.Disconnected);
                return;
            }

            Debug.LogWarning($"[Net] 连接断开: {reason}，开始重连");
            StartReconnect();
        }

        private void StartReconnect()
        {
            if (_reconnectRoutine != null) return;
            SetState(ConnectionState.Reconnecting);
            ReconnectAttempt = 0;
            _reconnectRoutine = StartCoroutine(ReconnectRoutine());
        }

        private System.Collections.IEnumerator ReconnectRoutine()
        {
            while (!_manualClose)
            {
                ReconnectAttempt++;
                float delay = Mathf.Min(reconnectBaseDelay * Mathf.Pow(2f, ReconnectAttempt - 1), reconnectMaxDelay);
                Debug.Log($"[Net] 第 {ReconnectAttempt} 次重连将在 {delay:0.0}s 后开始");
                yield return new WaitForSecondsRealtime(delay);

                if (_manualClose) break;

                SetState(ConnectionState.Reconnecting);
                float timeout = ConnectTimeout;
                _connectDeadline = Time.unscaledTime + timeout;
                _transport.Connect(ServerUrl);

                float waited = 0f;
                while (waited < timeout && State != ConnectionState.Connected && !_manualClose)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (State == ConnectionState.Connected)
                {
                    _reconnectRoutine = null;
                    yield break;
                }

                _transport.Close();
            }

            _reconnectRoutine = null;
        }

        private void StopReconnectRoutine()
        {
            if (_reconnectRoutine == null) return;
            StopCoroutine(_reconnectRoutine);
            _reconnectRoutine = null;
        }

        private void FailAllPending(string reason)
        {
            if (_pending.Count == 0) return;
            foreach (var pair in _pending)
                pair.Value.OnTimeout?.Invoke(reason);
            _pending.Clear();
        }

        private void SetState(ConnectionState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private float LastReceiveTick
        {
            get => _lastReceiveTick;
            set => _lastReceiveTick = value;
        }

        private float _lastReceiveTick;
    }
}
