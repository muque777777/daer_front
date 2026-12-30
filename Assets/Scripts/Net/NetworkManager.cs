using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Proto;
using Daer.Api;
using Google.Protobuf;
using UnityEngine;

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
    /// 网络核心（Meta + Gateway 协议）：
    ///   1. HTTP：设备登录 / 刷新会话 / 换取 WS 票据 / protobuf RPC；
    ///   2. WebSocket：子协议携带票据，收到 Welcome 后视为已连接；
    ///   3. 帧：uvarint 长度 + 8 字节头 + protobuf；Control/RoomCmd/GameCmd 上行，RoomEvent 下行；
    ///   4. 断线重连后通过 Control.Resume 恢复房间，Ack 推进服务端重放缓冲。
    /// 业务层仍然使用 Envelope + cmd 的统一接口（Send/Request/Register）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkManager : MonoBehaviour
    {
        // ==================== 服务器地址（后期只改这几行） ====================
        /// <summary>可选的服务器环境；新增服务器时在这里加一项，并在 ServerEndpoints 里补上对应地址。</summary>
        public enum ServerEnv
        {
            Local, // 局域网本地服
            Test,  // 线上测试服
        }

        /// <summary>当前使用的服务器环境：改这一行即可切换。</summary>
        public const ServerEnv CurrentServer = ServerEnv.Local;

        private struct ServerEndpoint
        {
            public readonly string ApiUrl;
            public readonly string WsUrl;

            public ServerEndpoint(string apiUrl, string wsUrl)
            {
                ApiUrl = apiUrl;
                WsUrl = wsUrl;
            }
        }

        private static readonly Dictionary<ServerEnv, ServerEndpoint> ServerEndpoints = new Dictionary<ServerEnv, ServerEndpoint>
        {
            { ServerEnv.Local, new ServerEndpoint("http://192.168.0.13:18080", "ws://192.168.0.13:18081/ws") },
            { ServerEnv.Test, new ServerEndpoint("https://api-test.daer-ysf.com", "wss://ws-test.daer-ysf.com/ws") },
        };

        /// <summary>
        /// 小程序是否使用微信登录（wx code 换 openid）。
        /// 服务端配置好 WECHAT_APP_ID / WECHAT_APP_SECRET 后改为 true；
        /// 未配置时保持 false，继续走设备号登录，保证开发期能正常进入游戏。
        /// </summary>
        public const bool UseWechatLogin = false;
        // ======================================================================

        private const string PrefDeviceId = "daer.device_id";
        private const string PrefRoomId = "daer.room_id";
        private const uint ProtocolVersion = 1;
        private const float AckInterval = 1.5f;

        private static NetworkManager s_instance;
        public static NetworkManager Instance => s_instance;
        public static bool Exists => s_instance != null;

        public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
        public bool IsConnected => State == ConnectionState.Connected;

        /// <summary>当前服务器环境的 Meta 服务地址（PC 与微信小游戏共用）。</summary>
        public string ServerUrl => ServerEndpoints[CurrentServer].ApiUrl;

        /// <summary>当前服务器环境的 WebSocket 地址。</summary>
        public string WsUrl => ServerEndpoints[CurrentServer].WsUrl;

        public long LastReceiveSeq => _lastSeq;
        public int ReconnectAttempt { get; private set; }

        /// <summary>会话 token（access token），断线刷新后更新。</summary>
        public string SessionToken;

        public long PlayerId;

        /// <summary>握手时服务端回报的当前房间号；非空表示服务端仍认为玩家在房间内，可恢复原牌桌。</summary>
        public string ServerRoomId => _serverRoomId;

        public event Action<ConnectionState> StateChanged;
        public event Action<string> FatalError;
        public event Action<Envelope> MessageReceived;

        /// <summary>重连完成后供界面刷新使用（当前协议不再下发该结构，保留事件以兼容界面订阅）。</summary>
        public event Action<ChangPai.Proto.ReconnectResp> ReconnectFinished;

        /// <summary>协议层/业务层错误码与可直接展示的文案。</summary>
        public event Action<int, string> WireError;

        private enum RoomIntent { None, Create, Join, Match }

        private struct PendingRequest
        {
            public Action<Envelope> Callback;
            public float Deadline;
            public Action<string> OnTimeout;
        }

        private readonly Dictionary<uint, PendingRequest> _pending = new Dictionary<uint, PendingRequest>();
        private readonly Dictionary<uint, Action<Envelope>> _handlers = new Dictionary<uint, Action<Envelope>>();
        // 处理器归属 token：场景切换时旧界面晚销毁，不能误删新界面刚注册的同命令处理器。
        private readonly Dictionary<uint, int> _handlerTokens = new Dictionary<uint, int>();
        private int _nextHandlerToken;
        private readonly ConcurrentQueue<byte[]> _inbox = new ConcurrentQueue<byte[]>();
        private readonly WireCodec.FrameBuffer _frameBuffer = new WireCodec.FrameBuffer();
        private Envelope _pendingRoomState;
        private Envelope _pendingGameStart;
        private Envelope _pendingGameState;

        private IMetaApi _api;
        private IWireSocket _socket;
        private AuthSession _session;
        private string _deviceId;
        /// <summary>小程序待使用的 wx.login code：连接前设置，BeginAuth 优先用它换 openid 账号。</summary>
        private string _pendingWxCode;
        private string _pendingWxNickname;
        private string _pendingWxAvatar;
        /// <summary>当前会话是否来自微信登录；来自微信登录后不再回退到设备账号。</summary>
        private bool _sessionFromWechat;

        private uint _seq;
        private ushort _epoch;
        private bool _epochSeen;
        private uint _lastSeq;
        private bool _ackStarted;
        private float _nextAckTime;
        private float _nextHeartbeatTime;
        private uint _heartbeatIntervalMs;
        private long _serverClockOffsetMs;
        private float _nextTokenRefresh;
        private int _tokenExpiresIn = 900;

        private float _connectDeadline;
        private float _reconnectAt;
        private bool _helloDone;
        private bool _manualClose;

        /// <summary>本次会话是否已点击登录并拿到 LoginResp；未登录前不能补发房间 Resume。</summary>
        private bool _loggedIn;
        /// <summary>握手时存在待恢复房间但尚未登录，登录成功后补发一次 Resume。</summary>
        private bool _resumePending;

        private string _roomId;
        /// <summary>握手时服务端回报的当前房间号，用于判断是否还在原牌桌内。</summary>
        private string _serverRoomId = string.Empty;
        private RoomIntent _roomIntent = RoomIntent.None;
        private WechatLoginRequest _loginRequest;

        /// <summary>昵称是否已完善：服务器要求昵称非空才允许签发 WS 票据。</summary>
        private bool _profileReady;

        /// <summary>资料检查/初始化请求是否进行中，避免重复发起。</summary>
        private bool _profileInFlight;

        // ===== 连接生命周期诊断（定位“Welcome 后被对端静默关闭”）=====
        private float _openedAt;
        private float _welcomedAt;
        private float _lastRecvAt;
        private float _lastSendAt;
        private int _sentFrames;

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            DontDestroyOnLoad(gameObject);

            _api = MetaApiFactory.Create(ServerUrl);
            _socket = WireSocketFactory.Create();
            _deviceId = LoadDeviceId();
            _roomId = PlayerPrefs.GetString(PrefRoomId, string.Empty);

            _handlers[MessageIds.ReconnectResp] = envelope =>
            {
                if (envelope.Code != 0)
                    Debug.LogWarning($"[Net] 重连回包 code={envelope.Code} msg={envelope.Msg}");
            };
        }

        private void OnDestroy()
        {
            if (s_instance != this) return;
            s_instance = null;

            // 退出 Play / 切换场景时必须真正关闭底层连接：
            // PcWireSocket 的收发循环跑在线程池上，不 Close 会继续存活，
            // 服务端就会保留多条同账号会话互相踢下线（表现为无限重连）。
            _manualClose = true;
            try { _socket?.Close(); } catch { }
        }

        private void OnApplicationPause(bool pause)
        {
            if (pause || _manualClose) return;

            // 回到前台时如果连接已丢失，立即走重连（Resume 会补发房间状态）。
            if (State == ConnectionState.Disconnected) Connect();
            else if (State == ConnectionState.Reconnecting) _reconnectAt = Time.unscaledTime;
        }

        private void Update()
        {
            NetDispatcher.Pump();

            float now = Time.unscaledTime;

            ProcessIncoming();
            UpdatePendingRequests(now);

            if (State == ConnectionState.Connecting && now > _connectDeadline)
            {
                _socket?.Close();
                ScheduleReconnect("连接超时");
            }

            if (State == ConnectionState.Reconnecting && now >= _reconnectAt)
            {
                BeginReconnectAttempt();
            }

            if (State == ConnectionState.Connected && _helloDone)
            {
                UpdateAck(now);
                UpdateHeartbeat(now);
                UpdateTokenRefresh(now);
            }
        }

        // ============================== 对外接口 ==============================

        /// <summary>建立连接：设备登录 → 换票 → WebSocket → Hello → Welcome。</summary>
        public void Connect()
        {
            if (State == ConnectionState.Connected || State == ConnectionState.Connecting) return;

            _manualClose = false;
            ReconnectAttempt = 0;
            SetState(ConnectionState.Connecting);
            _connectDeadline = Time.unscaledTime + 20f;
            BeginAuth();
        }

        /// <summary>主动断开（退出登录、被踢下线）。</summary>
        public void Disconnect()
        {
            _manualClose = true;
            _pendingRoomState = null;
            FailAllPending("连接已关闭");
            _socket?.Close();
            SetState(ConnectionState.Disconnected);
        }

        /// <summary>清空会话（退出登录）。</summary>
        public void ClearSession()
        {
            _session = null;
            _profileReady = false;
            _profileInFlight = false;
            _loggedIn = false;
            _resumePending = false;
            _sessionFromWechat = false;
            _pendingWxCode = null;
            _pendingWxNickname = null;
            _pendingWxAvatar = null;
            SessionToken = null;
            PlayerId = 0;
            _lastSeq = 0;
            _epoch = 0;
            _epochSeen = false;
            _pendingRoomState = null;
            _roomIntent = RoomIntent.None;
            ClearRoomLocally();
            PlayerData.Clear();
        }

        /// <summary>调试用：模拟网络断开，验证重连流程。</summary>
        public void SimulateConnectionLoss()
        {
            Debug.LogWarning("[Net] 模拟断线，开始重连流程");
            _socket?.Close();
            ScheduleReconnect("模拟断线");
        }

        /// <summary>发送单向消息。</summary>
        public void Send(uint cmd, IMessage body, uint seq = 0)
        {
            if (cmd == MessageIds.HeartbeatReq) return;

            switch (cmd)
            {
                case MessageIds.LoginReq:
                    HandleLogin(body as WechatLoginRequest, seq);
                    return;
                case MessageIds.LobbyInfoReq:
                    HandleLobbyInfo(seq);
                    return;
                case MessageIds.ReconnectReq:
                    return;
            }

            if (TryGetRpcName(cmd, out string rpcName))
            {
                SendRpcAndDispatch(cmd, rpcName, body, seq);
                return;
            }

            if (!IsConnected || !_helloDone)
            {
                Debug.LogWarning($"[Net][SEND][未连接] {MessageTypeName(body)} cmd={cmd}");
                return;
            }

            uint wireSeq = seq != 0 ? seq : NextSeq();
            RoomCmd roomCmd = null;
            GameCmd gameCmd = null;

            switch (cmd)
            {
                case MessageIds.CreateRoomReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), Create = body as CreateRoomRequest };
                    _roomIntent = RoomIntent.Create;
                    break;
                case MessageIds.JoinRoomReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), Join = body as JoinRoomRequest };
                    _roomIntent = RoomIntent.Join;
                    break;
                case MessageIds.MatchRoomReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), Match = body as MatchRoomRequest };
                    _roomIntent = RoomIntent.Match;
                    break;
                case MessageIds.ChangeTableReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), ChangeTable = new ChangeTableRequest() };
                    break;
                case MessageIds.LeaveRoomReq:
                {
                    var request = body as LeaveRoomRequest;
                    string roomId = request != null && !string.IsNullOrEmpty(request.RoomId) ? request.RoomId : _roomId;
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), Leave = new LeaveRoomRequest { RoomId = roomId ?? string.Empty } };
                    break;
                }
                case MessageIds.DissolveRoomReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), Dissolve = body as DissolveRoomRequest };
                    break;
                case MessageIds.VoteDissolveReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), VoteDissolve = body as VoteDissolveRequest };
                    break;
                case MessageIds.VoteKickReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), VoteKick = body as VoteKickRequest };
                    break;
                case MessageIds.ReadyReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), Ready = body as ReadyRequest };
                    break;
                case MessageIds.LocationConfirmReq:
                    roomCmd = new RoomCmd { ClientMsgId = NewMsgId(), LocationConfirm = body as LocationConfirmRequest };
                    break;
                case MessageIds.PlayCardsReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), Discard = body as DiscardRequest };
                    break;
                case MessageIds.PassReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), Pass = new PassRequest() };
                    break;
                case MessageIds.DeclareBaoReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), DeclareBao = new DeclareBaoRequest() };
                    break;
                case MessageIds.ClaimChiReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), ClaimChi = body as ClaimChiRequest };
                    break;
                case MessageIds.ClaimPengReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), ClaimPeng = new ClaimPengRequest() };
                    break;
                case MessageIds.ClaimZhaoReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), ClaimZhao = new ClaimZhaoRequest() };
                    break;
                case MessageIds.ClaimHuReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), ClaimHu = new ClaimHuRequest() };
                    break;
                case MessageIds.SelfDrawWinReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), SelfDrawWin = new SelfDrawWinRequest() };
                    break;
                case MessageIds.DeclareQuadReq:
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), DeclareQuad = body as DeclareQuadRequest };
                    break;
                case MessageIds.VoiceReq:
                {
                    var voice = body as VoiceRequest ?? new VoiceRequest();
                    gameCmd = new GameCmd { ClientMsgId = NewMsgId(), Voice = voice };
                    break;
                }
                default:
                    Debug.LogWarning($"[Net][SEND] 未支持的指令 cmd={cmd} {MessageTypeName(body)}");
                    return;
            }

            if (roomCmd != null)
            {
                if (roomCmd.BodyCase == RoomCmd.BodyOneofCase.None)
                {
                    Debug.LogWarning($"[Net][SEND] 房间指令缺少消息体 cmd={cmd}");
                    return;
                }

                LogOutgoing(cmd, wireSeq, roomCmd, roomCmd.CalculateSize());
                SendWire(WireCodec.Pack(WireKind.Room, _epoch, wireSeq, roomCmd.ToByteArray()), null);

                if (cmd == MessageIds.LeaveRoomReq)
                {
                    string roomId = roomCmd.Leave?.RoomId ?? _roomId;
                    ClearRoomLocally();
                    Emit(MessageIds.LeaveRoomResp, new DissolveRoomResponse { Dissolved = true, RoomId = roomId ?? string.Empty });
                }
            }
            else if (gameCmd != null)
            {
                if (gameCmd.BodyCase == GameCmd.BodyOneofCase.None)
                {
                    Debug.LogWarning($"[Net][SEND] 行牌指令缺少消息体 cmd={cmd}");
                    return;
                }

                LogOutgoing(cmd, wireSeq, gameCmd, gameCmd.CalculateSize());
                SendWire(WireCodec.Pack(WireKind.Game, _epoch, wireSeq, gameCmd.ToByteArray()), null);
            }
        }

        /// <summary>发送请求，收到相同 seq 的回包后回调（回调在主线程）。</summary>
        public uint Request(uint cmd, IMessage body, Action<Envelope> onResponse,
            float timeout = 8f, Action<string> onTimeout = null)
        {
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

        /// <summary>注册消息处理（推送或回包），相同命令号会覆盖。返回本次注册的 token，用于安全注销。</summary>
        public int Register<T>(uint cmd, Action<T> handler) where T : class, IMessage<T>, new()
        {
            int token = ++_nextHandlerToken;
            _handlers[cmd] = envelope =>
            {
                try { handler(ProtocolCodec.ParseBody<T>(envelope)); }
                catch (Exception e) { Debug.LogError($"[Net] 解析消息失败 cmd={cmd}: {e}"); }
            };
            _handlerTokens[cmd] = token;

            // 场景切换时推送可能早于牌桌注册处理器到达，这里补投递最近一次状态。
            Envelope pending = null;
            switch (cmd)
            {
                case MessageIds.RoomStatePush: pending = _pendingRoomState; _pendingRoomState = null; break;
                case MessageIds.GameStartPush: pending = _pendingGameStart; _pendingGameStart = null; break;
                case MessageIds.GameStatePush: pending = _pendingGameState; _pendingGameState = null; break;
            }

            if (pending != null)
            {
                Debug.Log($"[Net] 补投递暂存推送 cmd={cmd}");
                _handlers[cmd](pending);
            }

            return token;
        }

        public int RegisterRaw(uint cmd, Action<Envelope> handler)
        {
            int token = ++_nextHandlerToken;
            _handlers[cmd] = handler;
            _handlerTokens[cmd] = token;
            return token;
        }

        public void Unregister(uint cmd)
        {
            _handlers.Remove(cmd);
            _handlerTokens.Remove(cmd);
        }

        /// <summary>仅当命令号当前处理器仍属于该 token 时才注销，避免旧界面误删新界面的处理器。</summary>
        public void Unregister(uint cmd, int token)
        {
            if (!_handlerTokens.TryGetValue(cmd, out var current) || current != token) return;
            _handlers.Remove(cmd);
            _handlerTokens.Remove(cmd);
        }

        // ============================== 连接流程 ==============================

        /// <summary>小程序登录前登记 wx.login 的 code：连接时优先用它换同一微信账号的会话。</summary>
        public void SetWechatLogin(string code, string nickname, string avatarUrl)
        {
            _pendingWxCode = code;
            _pendingWxNickname = nickname;
            _pendingWxAvatar = avatarUrl;
        }

        private void BeginAuth()
        {
            if (_manualClose) return;

            if (UseWechatLogin && !string.IsNullOrEmpty(_pendingWxCode))
            {
                string code = _pendingWxCode;
                string nickname = _pendingWxNickname;
                string avatar = _pendingWxAvatar;
                // code 只能用一次（无论成功失败），避免重连时拿旧 code 反复请求。
                _pendingWxCode = null;
                _pendingWxNickname = null;
                _pendingWxAvatar = null;

                _api.WechatLogin(code, nickname, avatar, _deviceId, (session, error) =>
                {
                    if (_manualClose) return;
                    if (session == null || error != null)
                    {
                        Debug.LogWarning($"[Net] 微信登录失败: {error}");
                        ScheduleReconnect(error ?? "微信登录失败");
                        return;
                    }

                    _sessionFromWechat = true;
                    ApplySession(session);
                    FetchTicketAndConnect();
                });
                return;
            }

            if (_session != null && !string.IsNullOrEmpty(_session.AccessToken))
            {
                FetchTicketAndConnect();
                return;
            }

            _api.DeviceLogin(_deviceId, (session, error) =>
            {
                if (_manualClose) return;
                if (error != null || session == null)
                {
                    Debug.LogWarning($"[Net] 设备登录失败: {error}");
                    ScheduleReconnect(error ?? "登录失败");
                    return;
                }

                ApplySession(session);
                FetchTicketAndConnect();
            });
        }

        private void ApplySession(AuthSession session)
        {
            // 账号变化时重新检查昵称；同一账号刷新 token 不必重复检查。
            if (_session == null || _session.UserId != session.UserId) _profileReady = false;

            _session = session;
            SessionToken = session.AccessToken;
            PlayerId = ProtoMapper.ParseUserId(session.UserId);
            _tokenExpiresIn = session.ExpiresIn > 0 ? session.ExpiresIn : 900;
            _nextTokenRefresh = Time.unscaledTime + Mathf.Max(60f, _tokenExpiresIn * 0.6f);
            Debug.Log($"[Net] 登录成功 user={session.UserId} session={session.SessionId}");
        }

        /// <summary>与 H5 一致：按过期时间的 60% 定时刷新 access token。</summary>
        private void UpdateTokenRefresh(float now)
        {
            if (now < _nextTokenRefresh) return;

            _nextTokenRefresh = now + Mathf.Max(60f, _tokenExpiresIn * 0.6f);
            if (_session == null || string.IsNullOrEmpty(_session.RefreshToken)) return;

            _api.Refresh(_session.RefreshToken, (session, error) =>
            {
                if (session != null)
                {
                    ApplySession(session);
                }
                else
                {
                    Debug.LogWarning($"[Net] 定时刷新 token 失败: {error}");
                }
            });
        }

        private void FetchTicketAndConnect()
        {
            if (_session == null || string.IsNullOrEmpty(_session.AccessToken))
            {
                BeginAuth();
                return;
            }

            // 与 H5 一致：资料不完整时服务器拒绝签发票据（403 profile incomplete），必须先补昵称。
            if (!_profileReady)
            {
                EnsureProfile(FetchTicketAndConnect);
                return;
            }

            _api.FetchTicket(_session.AccessToken, (ticket, error) =>
            {
                if (_manualClose) return;
                if (error != null || string.IsNullOrEmpty(ticket))
                {
                    Debug.LogWarning($"[Net] 获取 WS 票据失败: {error}");
                    // 票据失败可能是资料又变空（例如后台改档），下次重试前重新检查资料。
                    _profileReady = false;
                    if (!string.IsNullOrEmpty(_session.RefreshToken))
                    {
                        _api.Refresh(_session.RefreshToken, (refreshed, refreshError) =>
                        {
                            if (refreshed != null) ApplySession(refreshed);
                            ScheduleReconnect(error ?? "获取票据失败");
                        });
                    }
                    else
                    {
                        ScheduleReconnect(error ?? "获取票据失败");
                    }

                    return;
                }

                try
                {
                    _frameBuffer.Clear();
                    _helloDone = false;
                    _socket.Connect(WsUrl, "daer-ticket." + ticket, HandleSocketOpen, HandleSocketClosed, HandleSocketData);
                }
                catch (Exception e)
                {
                    ScheduleReconnect(e.Message);
                }
            });
        }

        /// <summary>
        /// 微信 PC 端（Windows 微信/开发者工具）会把空的 POST body 传成非法字节，
        /// 服务器按 protobuf 解码会返回 INVALID_ARGUMENT。所有空请求消息（GetProfileRequest、
        /// GetWalletRequest、ListInventoryRequest 等）都统一补一个合法的未知字段
        /// （field 1, varint 0），语义等价且规避空 body。
        /// </summary>
        private static readonly byte[] EmptyProtobufBody = { 0x08, 0x00 };

        /// <summary>
        /// 换票前确认昵称已完善：先 user_get_profile，昵称为空/需完善时调用 user_update_profile，
        /// 成功后继续换票。服务器对未完善资料的账号直接拒绝 ws-ticket。
        /// </summary>
        private void EnsureProfile(Action onReady)
        {
            if (_profileReady)
            {
                onReady?.Invoke();
                return;
            }

            if (_profileInFlight) return;
            _profileInFlight = true;

            _api.Rpc(_session.AccessToken, "user_get_profile", EmptyProtobufBody, (data, status, text) =>
            {
                _profileInFlight = false;
                if (_manualClose) return;

                if (status == 401)
                {
                    _session = null;
                    _profileReady = false;
                    BeginAuth();
                    return;
                }

                if (status != 0 && status != 200)
                {
                    ScheduleReconnect(string.IsNullOrEmpty(text) ? $"读取资料失败({status})" : text);
                    return;
                }

                var profile = new GetProfileResponse();
                try
                {
                    if (data != null && data.Length > 0) profile.MergeFrom(data);
                }
                catch (Exception e)
                {
                    ScheduleReconnect($"解析资料失败: {e.Message}");
                    return;
                }

                if (!profile.NeedProfile && !string.IsNullOrEmpty(profile.Nickname))
                {
                    _profileReady = true;
                    onReady?.Invoke();
                    return;
                }

                string nickname = LoginReq.PendingNickname;
                if (string.IsNullOrEmpty(nickname)) nickname = profile.Nickname;
                if (string.IsNullOrEmpty(nickname))
                {
                    string uid = string.IsNullOrEmpty(profile.UserId) ? _session.UserId : profile.UserId;
                    nickname = "玩家" + (uid.Length > 4 ? uid.Substring(0, 4) : uid);
                }

                if (nickname.Length > 32) nickname = nickname.Substring(0, 32);

                var update = new UpdateProfileRequest { Nickname = nickname };
                _api.Rpc(_session.AccessToken, "user_update_profile", update.ToByteArray(),
                    (_, updateStatus, updateText) =>
                    {
                        if (_manualClose) return;

                        if (updateStatus == 401)
                        {
                            _session = null;
                            _profileReady = false;
                            BeginAuth();
                            return;
                        }

                        if (updateStatus != 0 && updateStatus != 200)
                        {
                            ScheduleReconnect(string.IsNullOrEmpty(updateText)
                                ? $"初始化资料失败({updateStatus})"
                                : updateText);
                            return;
                        }

                        _profileReady = true;
                        Debug.Log($"[Net] 已初始化昵称: {nickname}");
                        onReady?.Invoke();
                    });
            });
        }

        private void BeginReconnectAttempt()
        {
            if (_manualClose) return;

            SetState(ConnectionState.Connecting);
            _connectDeadline = Time.unscaledTime + 20f;

            // 刷新连续失败时退回设备登录（同一 device_id 仍是同一账号），避免 refresh_token 失效后卡死。
            // 微信账号不能回退到设备账号，否则会悄悄换成另一个账号导致数据错乱。
            if (ReconnectAttempt >= 3 && !_sessionFromWechat)
            {
                _session = null;
                _profileReady = false;
                BeginAuth();
                return;
            }

            if (_session != null && !string.IsNullOrEmpty(_session.RefreshToken))
            {
                _api.Refresh(_session.RefreshToken, (session, error) =>
                {
                    if (_manualClose) return;
                    if (session != null) ApplySession(session);
                    FetchTicketAndConnect();
                });
            }
            else
            {
                _session = null;
                BeginAuth();
            }
        }

        private void ScheduleReconnect(string reason)
        {
            FailAllPending(reason);
            if (_manualClose)
            {
                SetState(ConnectionState.Disconnected);
                return;
            }

            SetState(ConnectionState.Reconnecting);
            ReconnectAttempt++;

            if (ReconnectAttempt > 8)
            {
                SetState(ConnectionState.Disconnected);
                FatalError?.Invoke("无法恢复与服务器的连接，请稍后重试");
                return;
            }

            float delay;
            switch (ReconnectAttempt)
            {
                case 1: delay = 0.5f; break;
                case 2: delay = 1f; break;
                case 3: delay = 2f; break;
                default: delay = 5f; break;
            }

            _reconnectAt = Time.unscaledTime + delay * UnityEngine.Random.Range(0.8f, 1.2f);
            Debug.LogWarning($"[Net] 连接断开: {reason}，第 {ReconnectAttempt} 次重连将在 {_reconnectAt - Time.unscaledTime:0.0}s 后开始");
        }

        private void HandleSocketOpen()
        {
            _frameBuffer.Clear();
            _lastSeq = 0;
            _epoch = 0;
            _epochSeen = false;
            _ackStarted = false;
            _heartbeatIntervalMs = 0;
            _nextHeartbeatTime = float.MaxValue;

            float now = Time.unscaledTime;
            _openedAt = now;
            _welcomedAt = 0f;
            _lastRecvAt = now;
            _lastSendAt = now;
            _sentFrames = 0;

            var hello = new Control
            {
                Hello = new Hello
                {
                    ProtocolVersion = ProtocolVersion,
                    ClientVersion = Application.version,
                    DeviceId = _deviceId,
                },
            };

            Debug.Log($"[Net] WebSocket 已打开 t={now:0.00}s");
            SendWire(WireCodec.Pack(WireKind.Control, 0, 0, hello.ToByteArray()), "Hello");
        }

        private void HandleSocketClosed(int closeCode, string reason)
        {
            float now = Time.unscaledTime;
            float alive = _openedAt > 0f ? now - _openedAt : -1f;
            float afterWelcome = _welcomedAt > 0f ? now - _welcomedAt : -1f;
            float sinceRecv = _lastRecvAt > 0f ? now - _lastRecvAt : -1f;
            float sinceSend = _lastSendAt > 0f ? now - _lastSendAt : -1f;
            Debug.Log($"[Net] 连接关闭 code={closeCode} reason={reason} 存活={alive:0.0}s " +
                      $"Welcome后={afterWelcome:0.0}s 距收包={sinceRecv:0.0}s 距发包={sinceSend:0.0}s 已发={_sentFrames}");
            _helloDone = false;

            // 4001：同账号在别处建立了新连接；4000：服务端要求下线。都不再自动重连。
            if (closeCode == 4001)
            {
                _manualClose = true;
                SetState(ConnectionState.Disconnected);
                FatalError?.Invoke("账号已在其他端登录，请重新登录");
                return;
            }

            if (closeCode == 4000)
            {
                _manualClose = true;
                SetState(ConnectionState.Disconnected);
                return;
            }

            if (_manualClose)
            {
                SetState(ConnectionState.Disconnected);
                return;
            }

            ScheduleReconnect(string.IsNullOrEmpty(reason) ? "连接已断开" : reason);
        }

        private void HandleSocketData(byte[] data, int count)
        {
            if (this == null) return;
            _lastRecvAt = Time.unscaledTime;
            var copy = new byte[count];
            Buffer.BlockCopy(data, 0, copy, 0, count);
            _inbox.Enqueue(copy);
        }

        /// <summary>所有上行帧统一出口，便于统计发送时间/帧数。</summary>
        private void SendWire(byte[] data, string tag)
        {
            if (data == null || data.Length == 0) return;
            _lastSendAt = Time.unscaledTime;
            _sentFrames++;
            if (!string.IsNullOrEmpty(tag))
                Debug.Log($"[Net][SEND] {tag} t={_lastSendAt:0.00}s frame#{_sentFrames}");
            _socket.Send(data);
        }

        // ============================== 收包 ==============================

        private void ProcessIncoming()
        {
            while (_inbox.TryDequeue(out var chunk))
            {
                List<WireFrame> frames;
                try { frames = _frameBuffer.Append(chunk, chunk.Length); }
                catch (Exception e)
                {
                    Debug.LogError($"[Net] 分帧异常: {e}");
                    _socket?.Close();
                    ScheduleReconnect("帧格式错误");
                    return;
                }

                foreach (var frame in frames)
                {
                    try { HandleFrame(frame); }
                    catch (Exception e) { Debug.LogError($"[Net] 帧处理异常 kind={frame.Kind} seq={frame.Seq}: {e}"); }
                }
            }
        }

        private void HandleFrame(WireFrame frame)
        {
            if (frame.Version != WireCodec.Version)
            {
                Debug.LogWarning($"[Net] 忽略版本不符的帧 version={frame.Version}");
                return;
            }

            if (frame.Kind == (int)WireKind.Control)
            {
                var control = Control.Parser.ParseFrom(frame.Payload);
                HandleControl(control);
                return;
            }

            if (frame.Kind != (int)WireKind.Room && frame.Kind != (int)WireKind.Game)
            {
                Debug.LogWarning($"[Net] 未知帧类型 kind={frame.Kind}");
                return;
            }

            if (_epochSeen && frame.Epoch != _epoch)
            {
                // 与 H5 一致：世代变化只重置本地序号，不额外发送补发请求。
                Debug.LogWarning($"[Net] 房间世代变化 {_epoch} -> {frame.Epoch}");
                _lastSeq = 0;
            }

            _epoch = frame.Epoch;
            _epochSeen = true;

            // 与 H5 一致：收到第一条下行房间帧（seq>0）后才开始按 1.5s 回 Ack。
            if (frame.Seq > 0 && !_ackStarted)
            {
                _ackStarted = true;
                _nextAckTime = Time.unscaledTime + AckInterval;
            }

            if (frame.Seq != 0 && frame.Seq <= _lastSeq)
            {
                Debug.Log($"[Net] 丢弃重复帧 seq={frame.Seq} last={_lastSeq}");
                return;
            }

            if (frame.Seq > _lastSeq) _lastSeq = frame.Seq;

            var roomEvent = RoomEvent.Parser.ParseFrom(frame.Payload);
            Debug.Log($"[Net][RECV] {roomEvent.BodyCase} epoch={frame.Epoch} seq={frame.Seq}\n{ProtocolCodec.ToJson(roomEvent)}");
            HandleRoomEvent(roomEvent);
        }

        private void HandleControl(Control control)
        {
            Debug.Log($"[Net][RECV] Control {control.BodyCase} t={Time.unscaledTime:0.00}s");
            switch (control.BodyCase)
            {
                case Control.BodyOneofCase.Welcome:
                    HandleWelcome(control.Welcome);
                    break;
                case Control.BodyOneofCase.Heartbeat:
                    _serverClockOffsetMs = control.Heartbeat.ServerMs - NowMs();
                    break;
                case Control.BodyOneofCase.GoAway:
                    HandleGoAway(control.GoAway);
                    break;
                case Control.BodyOneofCase.Error:
                    HandleWireError(control.Error);
                    break;
                default:
                    Debug.LogWarning($"[Net] 未处理的控制帧 {control.BodyCase}");
                    break;
            }
        }

        private void HandleWelcome(Welcome welcome)
        {
            _helloDone = true;
            _serverRoomId = welcome.RoomId ?? string.Empty;
            _welcomedAt = Time.unscaledTime;
            _heartbeatIntervalMs = welcome.HeartbeatIntervalMs;
            // 与 H5 一致：heartbeatIntervalMs 为 0 时客户端完全不发心跳。
            _nextHeartbeatTime = _heartbeatIntervalMs > 0
                ? Time.unscaledTime + _heartbeatIntervalMs / 1000f
                : float.MaxValue;
            _serverClockOffsetMs = welcome.ServerMs - NowMs();

            Debug.Log($"[Net] Welcome session={welcome.SessionId} heartbeat={welcome.HeartbeatIntervalMs}ms " +
                      $"resume={welcome.ResumeWindowMs}ms room={(string.IsNullOrEmpty(welcome.RoomId) ? "-" : welcome.RoomId)} " +
                      $"握手后={(_welcomedAt - _openedAt):0.00}s");

            if (ReconnectAttempt > 0) Debug.Log($"[Net] 重连成功（第 {ReconnectAttempt} 次），session={welcome.SessionId}");
            ReconnectAttempt = 0;
            SetState(ConnectionState.Connected);

            // 以服务端握手结果为准：服务端已无该房间时清理本地残留，避免对无效房间发 Resume。
            string room = welcome.RoomId;
            if (!string.IsNullOrEmpty(room))
            {
                _roomId = room;
                SaveRoomId(room);
                // 还没登录时只记下恢复意图，等 LoginResp 返回后再 Resume，
                // 避免刚连上、用户还没点登录就被直接拉回房间。
                if (_loggedIn) SendResume();
                else _resumePending = true;
            }
            else if (!string.IsNullOrEmpty(_roomId))
            {
                // 服务端已无该房间：清空本地并让牌桌退回大厅。
                ClearRoomLocally();
                Emit(MessageIds.LeaveRoomResp, new DissolveRoomResponse { Dissolved = true, RoomId = string.Empty });
            }
        }

        private void HandleGoAway(GoAway goAway)
        {
            Debug.LogWarning($"[Net] 服务端要求断开 reason={goAway.Reason} retry={goAway.RetryAfterMs}ms");

            if (goAway.Reason == GoAwayReason.GoAwaySameUserLogin || goAway.Reason == GoAwayReason.GoAwayKickedByAdmin)
            {
                _manualClose = true;
                FatalError?.Invoke("账号已在其他设备登录");
                return;
            }

            _socket?.Close();
            ScheduleReconnect("服务端下线");
        }

        private void HandleWireError(WireError error)
        {
            int code = (int)error.Code;
            string message = string.IsNullOrEmpty(error.Message) ? DefaultErrorText(code) : error.Message;
            Debug.LogWarning($"[Net][ERROR] code={code} req={error.ReqId} retryable={error.Retryable} msg={message}");

            if (error.ReqId != 0 && _pending.TryGetValue(error.ReqId, out var pending))
            {
                _pending.Remove(error.ReqId);
                pending.OnTimeout?.Invoke(message);
            }

            WireError?.Invoke(code, message);

            if (code >= 1000 && code < 2000)
            {
                switch ((ErrorCode)code)
                {
                    case ErrorCode.SessionKicked:
                    case ErrorCode.Unauthenticated:
                    case ErrorCode.UnsupportedVersion:
                    case ErrorCode.MalformedFrame:
                        _manualClose = true;
                        FatalError?.Invoke(message);
                        return;
                    default:
                        _socket?.Close();
                        ScheduleReconnect(message);
                        return;
                }
            }

            if (code >= 2000 && code < 3000)
            {
                switch ((ErrorCode)code)
                {
                    case ErrorCode.RoomNotFound:
                    case ErrorCode.RoomFull:
                    case ErrorCode.AlreadyInRoom:
                    case ErrorCode.LocationTooFar:
                    case ErrorCode.RoomDissolved:
                    {
                        string roomId = _roomId;
                        ClearRoomLocally();
                        if (!string.IsNullOrEmpty(roomId))
                            Emit(MessageIds.LeaveRoomResp, new DissolveRoomResponse { Dissolved = true, RoomId = roomId });
                        break;
                    }
                }
            }
        }

        private void HandleRoomEvent(RoomEvent roomEvent)
        {
            switch (roomEvent.BodyCase)
            {
                case RoomEvent.BodyOneofCase.Room:
                    ApplyRoomState(roomEvent.Room);
                    break;

                case RoomEvent.BodyOneofCase.Start:
                {
                    AdoptRoom(roomEvent.Start.RoomId);
                    var envelope = BuildEnvelope(MessageIds.GameStartPush, roomEvent.Start);
                    Dispatch(envelope);
                    _pendingGameStart = envelope;
                    _pendingGameState = null;
                    break;
                }

                case RoomEvent.BodyOneofCase.State:
                {
                    var envelope = BuildEnvelope(MessageIds.GameStatePush, roomEvent.State);
                    Dispatch(envelope);
                    _pendingGameState = envelope;
                    break;
                }

                case RoomEvent.BodyOneofCase.Result:
                    _pendingGameStart = null;
                    _pendingGameState = null;
                    Emit(MessageIds.GameResultPush, roomEvent.Result);
                    break;

                case RoomEvent.BodyOneofCase.Voice:
                    Emit(MessageIds.VoicePush, roomEvent.Voice);
                    break;

                case RoomEvent.BodyOneofCase.LocationConflict:
                    Emit(MessageIds.LocationConflictPush, roomEvent.LocationConflict);
                    break;

                case RoomEvent.BodyOneofCase.Snapshot:
                    ApplySnapshot(roomEvent.Snapshot);
                    break;

                case RoomEvent.BodyOneofCase.Closed:
                    HandleRoomClosed(roomEvent.Closed);
                    break;

                case RoomEvent.BodyOneofCase.VoteResult:
                    Emit(MessageIds.VoteResultPush, roomEvent.VoteResult);
                    break;

                case RoomEvent.BodyOneofCase.KickVoteResult:
                    Emit(MessageIds.KickVoteResultPush, roomEvent.KickVoteResult);
                    break;

                case RoomEvent.BodyOneofCase.VoiceRevoked:
                    Emit(MessageIds.VoiceRevokedPush, roomEvent.VoiceRevoked);
                    break;

                case RoomEvent.BodyOneofCase.SessionResult:
                    Emit(MessageIds.SessionResultPush, roomEvent.SessionResult);
                    break;
            }
        }

        private void ApplyRoomState(Daer.Api.RoomState room)
        {
            AdoptRoom(room.RoomId);
            if (room.Status != "playing")
            {
                _pendingGameStart = null;
                _pendingGameState = null;
            }

            var envelope = BuildEnvelope(MessageIds.RoomStatePush, room);
            Dispatch(envelope);
            // 牌桌场景可能还没注册处理器：暂存最新房间状态，注册时补投递。
            _pendingRoomState = envelope;
        }

        private void ApplySnapshot(RoomSnapshot snapshot)
        {
            if (snapshot.Room == null)
            {
                Debug.LogWarning("[Net] 收到空快照");
                return;
            }

            AdoptRoom(snapshot.Room.RoomId);
            bool enteringRoom = _roomIntent != RoomIntent.None;

            // 建房/进房的响应统一为 snapshot：转换成旧响应类型，兼容现有业务层。
            switch (_roomIntent)
            {
                case RoomIntent.Create:
                    Emit(MessageIds.CreateRoomResp, BuildCreateRoomResponse(snapshot.Room));
                    break;
                case RoomIntent.Join:
                    Emit(MessageIds.JoinRoomResp, BuildJoinRoomResponse(snapshot.Room));
                    break;
            }

            _roomIntent = RoomIntent.None;

            var roomEnvelope = BuildEnvelope(MessageIds.RoomStatePush, snapshot.Room);
            Dispatch(roomEnvelope);
            // 进房瞬间牌桌场景还没注册处理器，暂存快照里的房间状态供注册时补投递。
            if (enteringRoom || !string.IsNullOrEmpty(_roomId)) _pendingRoomState = roomEnvelope;

            if (snapshot.HasGame && snapshot.Game != null)
            {
                // 让牌桌清空上一局 UI 后再应用牌局快照。
                var startEnvelope = BuildEnvelope(MessageIds.GameStartPush, BuildGameStart(snapshot.Room));
                Dispatch(startEnvelope);
                _pendingGameStart = startEnvelope;

                var stateEnvelope = BuildEnvelope(MessageIds.GameStatePush, snapshot.Game);
                Dispatch(stateEnvelope);
                _pendingGameState = stateEnvelope;
            }
            else
            {
                _pendingGameStart = null;
                _pendingGameState = null;
            }

            if (snapshot.HasResult && snapshot.Result != null)
                Emit(MessageIds.GameResultPush, snapshot.Result);

            // 快照里的最近一场场结算只用于「上场战绩」回看，不自动弹窗。
            if (snapshot.HasLastSession && snapshot.LastSession != null)
                Emit(MessageIds.LastSessionPush, snapshot.LastSession);
        }

        private void HandleRoomClosed(RoomClosed closed)
        {
            Debug.LogWarning($"[Net] 房间关闭 room={closed.RoomId} reason={closed.Reason}");

            // 主动换桌：服务端会紧接着推送新房间，这里只清本地房间号，不退回大厅。
            if (closed.Reason == "left")
            {
                ClearRoomLocally();
                return;
            }

            string roomId = string.IsNullOrEmpty(closed.RoomId) ? _roomId : closed.RoomId;
            // 与 H5 一致：回大厅后再展示解散结算（H5 先 showView('lobby') 再弹汇总）。
            PlayerData.PendingRoomClosed = closed;
            ClearRoomLocally();
            Emit(MessageIds.LeaveRoomResp, new DissolveRoomResponse
            {
                Dissolved = closed.Reason == "dissolved" || closed.Reason == "timeout",
                RoomId = roomId ?? string.Empty,
            });
        }

        private void AdoptRoom(string roomId)
        {
            if (string.IsNullOrEmpty(roomId) || roomId == _roomId) return;
            _roomId = roomId;
            SaveRoomId(roomId);
        }

        private void SendResume()
        {
            if (!_loggedIn || string.IsNullOrEmpty(_roomId) || !_helloDone) return;

            var control = new Control
            {
                Resume = new Daer.Api.Resume
                {
                    RoomId = _roomId,
                    Epoch = _epoch,
                    LastSeq = _lastSeq,
                },
            };

            Debug.Log($"[Net][SEND] Resume room={_roomId} epoch={_epoch} seq={_lastSeq}");
            SendWire(WireCodec.Pack(WireKind.Control, 0, 0, control.ToByteArray()), null);
        }

        private void UpdateAck(float now)
        {
            // 与 H5 完全一致：只有收到过下行房间帧（seq>0）后才开始按 1.5s 回 Ack。
            // 大厅里没有房间帧时客户端保持静默，发任何多余的上行帧都可能被网关判为异常。
            if (!_ackStarted || now < _nextAckTime) return;

            _nextAckTime = now + AckInterval;
            var control = new Control { Ack = new Ack { Epoch = _epoch, Seq = _lastSeq } };
            SendWire(WireCodec.Pack(WireKind.Control, 0, 0, control.ToByteArray()), null);
        }

        private void UpdateHeartbeat(float now)
        {
            // 与 H5 完全一致：Welcome.heartbeatIntervalMs 为 0 时客户端不发心跳，
            // 保活由服务端 Ping/Pong 负责。
            if (_heartbeatIntervalMs == 0 || now < _nextHeartbeatTime) return;

            float interval = Mathf.Max(5f, _heartbeatIntervalMs / 1000f);
            _nextHeartbeatTime = now + interval;
            var control = new Control { Heartbeat = new Heartbeat { ClientMs = NowMs() } };
            SendWire(WireCodec.Pack(WireKind.Control, 0, 0, control.ToByteArray()), "Heartbeat");
        }

        // ============================== 登录 / RPC ==============================

        private void HandleLogin(WechatLoginRequest request, uint seq)
        {
            _loginRequest = request ?? new WechatLoginRequest();

            if (_session == null)
            {
                var failure = new Envelope { Cmd = MessageIds.LoginResp, Seq = seq, Code = 1001, Msg = "尚未登录服务器" };
                Dispatch(failure);
                return;
            }

            // 小程序首次连接可能已用设备号建了临时会话：用 wx code 换成微信账号后重连，
            // 否则 PC 和手机是两条独立的设备账号，既不会互踢也不会共享数据。
            if (UseWechatLogin && WxUserAuth.IsMiniGameRuntime && !_sessionFromWechat && !string.IsNullOrEmpty(_loginRequest.Code))
            {
                _api.WechatLogin(_loginRequest.Code, _loginRequest.Nickname, _loginRequest.AvatarUrl, _deviceId,
                    (session, error) =>
                    {
                        if (session == null || error != null)
                        {
                            var failed = new Envelope
                            {
                                Cmd = MessageIds.LoginResp,
                                Seq = seq,
                                Code = 1,
                                Msg = string.IsNullOrEmpty(error) ? "微信登录失败" : error,
                            };
                            Dispatch(failed);
                            return;
                        }

                        _sessionFromWechat = true;
                        ApplySession(session);
                        // 旧连接仍绑着设备账号，主动断开让重连流程用新 token 重新换票握手。
                        _socket?.Close();
                        ContinueLogin(seq);
                    });
                return;
            }

            ContinueLogin(seq);
        }

        /// <summary>拿到最终会话后读取/补全资料并回 LoginResp。</summary>
        private void ContinueLogin(uint seq)
        {
            SendRpc(MessageIds.LoginResp, "user_get_profile", new GetProfileRequest(), 0,
                (payload, status, errorText) =>
                {
                    if (!ParseOrFail<GetProfileResponse>(MessageIds.LoginResp, seq, payload, status, errorText, out var profile))
                        return;

                    string nickname = !string.IsNullOrEmpty(_loginRequest.Nickname)
                        ? _loginRequest.Nickname.Trim()
                        : profile.Nickname;

                    if (string.IsNullOrEmpty(nickname))
                    {
                        string uid = string.IsNullOrEmpty(profile.UserId) ? _session.UserId : profile.UserId;
                        nickname = "玩家" + (uid.Length > 4 ? uid.Substring(0, 4) : uid);
                    }

                    if (nickname.Length > 32) nickname = nickname.Substring(0, 32);

                    bool avatarChanged = !string.IsNullOrEmpty(_loginRequest.AvatarUrl)
                        && _loginRequest.AvatarUrl != profile.AvatarUrl;
                    if (profile.NeedProfile || nickname != profile.Nickname || avatarChanged)
                    {
                        var update = new UpdateProfileRequest { Nickname = nickname };
                        if (!string.IsNullOrEmpty(_loginRequest.AvatarUrl))
                            update.AvatarUrl = _loginRequest.AvatarUrl;

                        SendRpc(MessageIds.LoginResp, "user_update_profile", update, 0,
                            (_, updateStatus, updateError) =>
                            {
                                if (updateStatus != 200)
                                {
                                    var failed = new Envelope
                                    {
                                        Cmd = MessageIds.LoginResp,
                                        Seq = seq,
                                        Code = updateStatus == 0 ? 1 : updateStatus,
                                        Msg = string.IsNullOrEmpty(updateError) ? "更新资料失败" : updateError,
                                    };
                                    Dispatch(failed);
                                    return;
                                }

                                EmitLoginResponse(profile, nickname, seq);
                            });
                        return;
                    }

                    EmitLoginResponse(profile, nickname, seq);
                });
        }

        private void EmitLoginResponse(GetProfileResponse profile, string nickname, uint seq)
        {
            _profileReady = true;
            _loggedIn = true;

            var resp = new WechatLoginResponse
            {
                UserId = profile?.UserId ?? _session.UserId,
                Username = string.IsNullOrEmpty(nickname) ? profile?.Username ?? string.Empty : nickname,
                Token = _session.AccessToken,
                RefreshToken = _session.RefreshToken,
                Created = _session.Created,
                NeedProfile = false,
            };

            Emit(MessageIds.LoginResp, resp, seq);
        }

        /// <summary>
        /// 登录完成后由大厅界面调用：补发握手时挂起的房间恢复请求。
        /// 必须等房间推送处理器注册后再发，否则 Resume 的 RoomState 会被丢掉。
        /// </summary>
        public void ResumePendingRoom()
        {
            if (!_resumePending) return;
            _resumePending = false;
            SendResume();
        }

        /// <summary>
        /// 上传一段录音语音，成功后在回调里拿到 voice_key，再通过 GameCmd.voice 广播给房间。
        /// 音频本体走 HTTP RPC（/api/v1/rpc/voice_upload），不进 WebSocket。
        /// </summary>
        public void UploadVoice(byte[] audio, int durationMs, string roomId, string contentType,
            Action<VoiceUploadResponse> onSuccess, Action<string> onError)
        {
            if (audio == null || audio.Length == 0)
            {
                onError?.Invoke("录音数据为空");
                return;
            }
            if (_session == null || string.IsNullOrEmpty(_session.AccessToken))
            {
                onError?.Invoke("尚未登录服务器");
                return;
            }

            var request = new VoiceUploadRequest
            {
                Audio = ByteString.CopyFrom(audio),
                DurationMs = durationMs,
                RoomId = roomId ?? string.Empty,
                ContentType = string.IsNullOrEmpty(contentType) ? "audio/mpeg" : contentType,
            };

            _api.Rpc(_session.AccessToken, "voice_upload", request.ToByteArray(), (data, status, text) =>
            {
                if (status != 0 && status != 200)
                {
                    onError?.Invoke(string.IsNullOrEmpty(text) ? $"语音上传失败({status})" : text);
                    return;
                }

                try
                {
                    var response = new VoiceUploadResponse();
                    response.MergeFrom(data ?? Array.Empty<byte>());
                    if (string.IsNullOrEmpty(response.VoiceKey))
                    {
                        onError?.Invoke("语音上传回包缺少 voice_key");
                        return;
                    }
                    onSuccess?.Invoke(response);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Net] 语音上传回包解析失败: {e}");
                    onError?.Invoke("语音上传回包解析失败");
                }
            });
        }

        private void HandleLobbyInfo(uint seq)
        {
            SendRpc(MessageIds.LobbyInfoResp, "user_get_profile", new GetProfileRequest(), seq,
                (payload, status, errorText) =>
                {
                    ParseOrFail<GetProfileResponse>(MessageIds.LobbyInfoResp, seq, payload, status, errorText, out _);
                });
        }

        private void SendRpc(uint cmd, string name, IMessage body, uint seq,
            Action<byte[], int, string> done = null)
        {
            if (_session == null || string.IsNullOrEmpty(_session.AccessToken))
            {
                Debug.LogWarning($"[Net][RPC] 未登录，无法调用 {name}");
                EmitRpcError(cmd, seq, 401, "尚未登录服务器");
                return;
            }

            byte[] payload = body?.ToByteArray() ?? Array.Empty<byte>();
            // 空 body 在微信 PC 端会被传成非法字节，统一补一个合法的 protobuf 未知字段。
            if (payload.Length == 0) payload = EmptyProtobufBody;
            Debug.Log($"[Net][RPC][SEND] {name}\n{ProtocolCodec.ToJson(body)}");

            _api.Rpc(_session.AccessToken, name, payload, (data, status, text) =>
            {
                if (status == 401)
                {
                    _manualClose = true;
                    FatalError?.Invoke("登录已过期，请重新登录");
                    EmitRpcError(cmd, seq, 401, "登录已过期，请重新登录");
                    return;
                }

                if (status != 0 && status != 200)
                {
                    EmitRpcError(cmd, seq, status == 0 ? 1 : status,
                        string.IsNullOrEmpty(text) ? $"请求失败({status})" : text);
                    return;
                }

                Debug.Log($"[Net][RPC][RECV] {name} status={status} bytes={data?.Length ?? 0}");
                done?.Invoke(data ?? Array.Empty<byte>(), status, null);
            });
        }

        private bool ParseOrFail<T>(uint cmd, uint seq, byte[] payload, int status, string errorText,
            out T message) where T : class, IMessage<T>, new()
        {
            message = null;

            if (status != 0 && status != 200)
            {
                EmitRpcError(cmd, seq, status == 0 ? 1 : status,
                    string.IsNullOrEmpty(errorText) ? $"请求失败({status})" : errorText);
                return false;
            }

            try
            {
                message = new T();
                message.MergeFrom(payload ?? Array.Empty<byte>());
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Net] RPC 回包解析失败 cmd={cmd}: {e}");
                EmitRpcError(cmd, seq, 1, "消息解析失败");
                return false;
            }
        }

        private void EmitRpcError(uint cmd, uint seq, int code, string message)
        {
            Dispatch(new Envelope { Cmd = cmd, Seq = seq, Code = code, Msg = message ?? string.Empty });
        }

        private static bool TryGetRpcName(uint cmd, out string name)
        {
            switch (cmd)
            {
                case MessageIds.ShopWalletReq: name = "shop_wallet_get"; return true;
                case MessageIds.ShopProductsReq: name = "shop_products_list"; return true;
                case MessageIds.ShopRechargeCreateReq: name = "shop_recharge_create"; return true;
                case MessageIds.ShopRechargeGetReq: name = "shop_recharge_get"; return true;
                case MessageIds.ShopRechargeListReq: name = "shop_recharge_list"; return true;
                case MessageIds.ShopInventoryReq: name = "shop_items_list"; return true;
                case MessageIds.ShopItemPurchaseReq: name = "shop_item_purchase"; return true;

                case MessageIds.CompetitionListReq: name = "competition_list"; return true;
                case MessageIds.CompetitionCreateReq: name = "competition_create"; return true;
                case MessageIds.CompetitionDetailReq: name = "competition_detail"; return true;
                case MessageIds.CompetitionApplyReq: name = "competition_apply"; return true;
                case MessageIds.CompetitionReviewReq: name = "competition_review"; return true;
                case MessageIds.CompetitionLeaveReq: name = "competition_leave"; return true;
                case MessageIds.CompetitionRemoveMemberReq: name = "competition_remove_member"; return true;
                case MessageIds.CompetitionEndReq: name = "competition_end"; return true;
                case MessageIds.CompetitionLeaderboardReq: name = "competition_leaderboard"; return true;

                case MessageIds.HistoryListReq: name = "game_history_list"; return true;
                case MessageIds.HistoryGetReq: name = "game_history_get"; return true;

                default: name = null; return false;
            }
        }

        // ============================== 消息分发 ==============================

        private void Emit(uint cmd, IMessage body, uint seq = 0)
        {
            Dispatch(BuildEnvelope(cmd, body, seq));
        }

        private static Envelope BuildEnvelope(uint cmd, IMessage body, uint seq = 0)
        {
            var envelope = new Envelope { Cmd = cmd, Seq = seq };
            if (body != null) envelope.Body = body.ToByteString();
            return envelope;
        }

        /// <summary>商店/比赛/历史等 protobuf RPC：把回包还原成 Envelope，交给业务层的请求回调。</summary>
        private void SendRpcAndDispatch(uint cmd, string name, IMessage body, uint seq)
        {
            SendRpc(cmd, name, body, seq, (payload, status, errorText) =>
            {
                if (!string.IsNullOrEmpty(errorText))
                {
                    EmitRpcError(cmd, seq, 1, errorText);
                    return;
                }

                var envelope = new Envelope
                {
                    Cmd = cmd,
                    Seq = seq,
                    Body = ByteString.CopyFrom(payload ?? Array.Empty<byte>()),
                };
                Dispatch(envelope);
            });
        }

        private void Dispatch(Envelope envelope)
        {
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

        private void FailAllPending(string reason)
        {
            if (_pending.Count == 0) return;

            foreach (var pair in _pending)
            {
                try { pair.Value.OnTimeout?.Invoke(reason); }
                catch (Exception e) { Debug.LogError($"[Net] 请求失败回调异常: {e}"); }
            }
            _pending.Clear();
        }

        // ============================== 工具 ==============================

        private void SetState(ConnectionState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private uint NextSeq()
        {
            _seq++;
            if (_seq == 0) _seq = 1;
            return _seq;
        }

        private static string NewMsgId() => Guid.NewGuid().ToString("N");

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        private string LoadDeviceId()
        {
            string id = PlayerPrefs.GetString(PrefDeviceId, string.Empty);
            if (!string.IsNullOrEmpty(id)) return id;

            id = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(PrefDeviceId, id);
            PlayerPrefs.Save();
            return id;
        }

        private static void SaveRoomId(string roomId)
        {
            PlayerPrefs.SetString(PrefRoomId, roomId ?? string.Empty);
            PlayerPrefs.Save();
        }

        private void ClearRoomLocally()
        {
            _roomId = string.Empty;
            _serverRoomId = string.Empty;
            _roomIntent = RoomIntent.None;
            _pendingRoomState = null;
            _pendingGameStart = null;
            _pendingGameState = null;
            // 房间帧序号按房间从 1 递增：离开/关闭房间后必须清空，否则新房间的 seq 会被当成重复帧丢弃。
            _lastSeq = 0;
            _epoch = 0;
            _epochSeen = false;
            _ackStarted = false;
            PlayerPrefs.SetString(PrefRoomId, string.Empty);
            PlayerPrefs.Save();
        }

        private static CreateRoomResponse BuildCreateRoomResponse(Daer.Api.RoomState room)
        {
            return new CreateRoomResponse
            {
                RoomId = room.RoomId,
                MatchId = string.Empty,
                GameMode = room.GameMode,
                MaxPlayers = room.MaxPlayers,
                Status = room.Status,
                Rules = room.Rules,
                CompetitionId = room.CompetitionId,
            };
        }

        private static JoinRoomResponse BuildJoinRoomResponse(Daer.Api.RoomState room)
        {
            return new JoinRoomResponse
            {
                RoomId = room.RoomId,
                MatchId = string.Empty,
                GameMode = room.GameMode,
                MaxPlayers = room.MaxPlayers,
                Status = room.Status,
                Rules = room.Rules,
                CompetitionId = room.CompetitionId,
            };
        }

        private static GameStartEvent BuildGameStart(Daer.Api.RoomState room)
        {
            var start = new GameStartEvent
            {
                RoomId = room.RoomId,
                GameMode = room.GameMode,
                BaseScore = room.BaseScore,
                Rounds = room.Rounds,
                Rules = room.Rules,
                CurrentRound = room.CurrentRound,
                RoundId = string.Empty,
            };
            start.Players.AddRange(room.Players);
            start.TotalDeltas.AddRange(room.TotalDeltas);
            return start;
        }

        private static string DefaultErrorText(int code)
        {
            switch ((ErrorCode)code)
            {
                case ErrorCode.Unauthenticated: return "登录状态失效，请重新登录";
                case ErrorCode.UnsupportedVersion: return "客户端版本过低，请更新";
                case ErrorCode.SessionExpired: return "登录已过期";
                case ErrorCode.SessionKicked: return "账号已在其他设备登录";
                case ErrorCode.MalformedFrame: return "网络数据异常";
                case ErrorCode.RoomNotFound: return "房间不存在或已解散";
                case ErrorCode.RoomFull: return "房间已满";
                case ErrorCode.AlreadyInRoom: return "已在其他房间中";
                case ErrorCode.SeatTaken: return "座位被占用，请稍后重试";
                case ErrorCode.LocationTooFar: return "距牌桌太远";
                case ErrorCode.RoomDissolved: return "房间已解散";
                case ErrorCode.RoomNotReady: return "当前状态不允许该操作";
                case ErrorCode.DissolveVoteRequired: return "行牌中需所有在线玩家投票解散";
                case ErrorCode.CannotLeaveDuringRound: return "行牌中不能退出房间";
                case ErrorCode.DissolveVoteCooldown: return "解散投票冷却中，请稍后再试";
                case ErrorCode.IllegalAction: return "当前状态不允许该操作";
                case ErrorCode.NotYourTurn: return "还没轮到你";
                case ErrorCode.ActionExpired: return "操作已超时";
                case ErrorCode.DuplicateRequest: return "重复请求";
                case ErrorCode.InvalidCard: return "牌型不合法";
                case ErrorCode.ServerBusy: return "服务器繁忙，请稍后重试";
                case ErrorCode.RateLimited: return "操作过于频繁";
                default: return $"操作失败({code})";
            }
        }

        private static void LogOutgoing(uint cmd, uint seq, IMessage body, int byteCount)
        {
            Debug.Log($"[Net][SEND] {MessageTypeName(body)} cmd={cmd} seq={seq} bytes={byteCount}\n{ProtocolCodec.ToJson(body)}");
        }

        private static void LogIncoming(Envelope envelope, bool handled)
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

        private static string MessageTypeName(IMessage body)
        {
            return body == null ? "空消息体" : body.Descriptor.Name;
        }
    }
}
