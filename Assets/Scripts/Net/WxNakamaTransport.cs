#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Daer.Api;
using ChangPai.Core;
using Google.Protobuf;
using UnityEngine;
using UnityEngine.Networking;

namespace ChangPai.Net
{
    /// <summary>
    /// 微信小游戏 / WebGL 端的 Nakama 传输实现（回调式，单线程，不使用 async/await）。
    /// 协议与 PC 端 NakamaTransport 完全一致：
    ///   1. UnityWebRequest 走 HTTP 设备认证换取 token；
    ///   2. jslib 的 wx.connectSocket 连接 Nakama /ws；
    ///   3. Envelope 请求翻译成 Nakama RPC / match_data，回包再翻译成 Envelope。
    /// 所有 UnityWebRequest 由 HttpPump 每帧轮询，回调都发生在主线程。
    /// </summary>
    public sealed class WxNakamaTransport : ITransport
    {
        private const string ServerKey = "defaultkey";
        private const string DeviceIdPrefsKey = "daer_device_id";

        private string _httpBase;
        private string _wsBase;

        private string _token;
        private string _refreshToken;
        private string _userId;
        private string _username;
        private string _authId;
        private string _matchId;
        private string _roomId;
        private byte[] _cachedJoinResponse;

        private bool _connected;
        private bool _closing;
        private bool _closedNotified;
        private int _generation;

        private WxWsBridge _bridge;
        private Action _onOpen;
        private Action _onOpenFailed;

        public bool IsConnected => _connected;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        // ============================== ITransport ==============================

        public void Connect(string url)
        {
            ParseBaseUrl(url);

            _connected = false;
            _closing = false;
            _closedNotified = false;
            _onOpen = null;
            _onOpenFailed = null;

            int generation = ++_generation;
            // 重连时沿用上次登录使用的账号标识，避免切回默认设备账号。
            string authId = string.IsNullOrEmpty(_authId) ? ResolveDeviceId() : _authId;

            Authenticate(authId, ok =>
            {
                if (generation != _generation) return;
                if (!ok)
                {
                    RaiseClosed("设备认证失败");
                    return;
                }

                Debug.Log("[WxNakama] 设备认证成功，开始连接 WebSocket");
                OpenSocket(BuildWsUrl(_token), generation,
                    () => { if (generation == _generation) OnConnected?.Invoke(); },
                    () => { if (generation == _generation) RaiseClosed("WebSocket 连接失败"); });
            });
        }

        public void Send(byte[] bytes)
        {
            if (!_connected || bytes == null || bytes.Length < FrameCodec.HeaderSize) return;

            int length = (bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3];
            if (length <= 0 || length > bytes.Length - FrameCodec.HeaderSize) return;

            var payload = new byte[length];
            Buffer.BlockCopy(bytes, FrameCodec.HeaderSize, payload, 0, length);

            Envelope envelope;
            try { envelope = Envelope.Parser.ParseFrom(payload); }
            catch (Exception e)
            {
                Debug.LogError($"[WxNakama] 信封解析失败: {e.Message}");
                return;
            }

            HandleEnvelope(envelope);
        }

        public void Close()
        {
            _generation++;
            _closing = true;
            _connected = false;
            _onOpen = null;
            _onOpenFailed = null;
            AbortSocket();
        }

        public void Tick()
        {
        }

        // ============================== 建立连接 ==============================

        private void OpenSocket(string wsUrl, int generation, Action onOpen, Action onOpenFailed)
        {
            EnsureBridge();

            _onOpen = onOpen;
            _onOpenFailed = onOpenFailed;

            if (generation != _generation) return;

            Debug.Log($"[WxNakama][WS][CONNECT] {wsUrl}");
            WxWsBridge.WXWS_Connect(wsUrl);
        }

        /// <summary>登录账号变化时换一个 token 重开 WebSocket（不触发 NetworkManager 的重连流程）。</summary>
        private void RestartSocket(int generation, Action<bool> onDone)
        {
            AbortSocket();

            OpenSocket(BuildWsUrl(_token), generation,
                () => { if (generation == _generation) onDone(true); },
                () => { if (generation == _generation) onDone(false); });
        }

        private void AbortSocket()
        {
            _connected = false;
            try { WxWsBridge.WXWS_Close(); } catch { }
        }

        private void RaiseClosed(string reason)
        {
            if (_closing || _closedNotified) return;
            _closedNotified = true;
            _connected = false;
            _onOpen = null;
            _onOpenFailed = null;
            OnClosed?.Invoke(string.IsNullOrEmpty(reason) ? "连接已断开" : reason);
        }

        private void InvokeOpenFailed()
        {
            var failed = _onOpenFailed;
            _onOpen = null;
            _onOpenFailed = null;
            if (failed == null) return;
            try { failed(); }
            catch (Exception e) { Debug.LogError($"[WxNakama] 连接失败回调异常: {e}"); }
        }

        private void EnsureBridge()
        {
            if (_bridge == null)
            {
                if (WxWsBridge.Instance != null)
                {
                    _bridge = WxWsBridge.Instance;
                }
                else
                {
                    var go = new GameObject("WxWsBridge");
                    _bridge = go.AddComponent<WxWsBridge>();
                }
            }

            // 先减后加，避免重复订阅。
            _bridge.OnOpen -= HandleWsOpen;
            _bridge.OnMessage -= HandleWsMessage;
            _bridge.OnError -= HandleWsError;
            _bridge.OnClosed -= HandleWsClosed;

            _bridge.OnOpen += HandleWsOpen;
            _bridge.OnMessage += HandleWsMessage;
            _bridge.OnError += HandleWsError;
            _bridge.OnClosed += HandleWsClosed;
        }

        private void HandleWsOpen()
        {
            _connected = true;
            Debug.Log($"[WxNakama] 已连接 {_httpBase}，账号 {_authId}，用户 {_userId}");

            if (!string.IsNullOrEmpty(_matchId)) JoinMatchWithLocation(_matchId);

            var callback = _onOpen;
            _onOpen = null;
            _onOpenFailed = null;
            if (callback == null) return;
            try { callback(); }
            catch (Exception e) { Debug.LogError($"[WxNakama] 连接成功回调异常: {e}"); }
        }

        private void HandleWsError(string message)
        {
            InvokeOpenFailed();
            RaiseClosed(string.IsNullOrEmpty(message) ? "WebSocket 错误" : "WebSocket 错误：" + message);
        }

        private void HandleWsClosed(string code)
        {
            _connected = false;
            InvokeOpenFailed();
            RaiseClosed(string.IsNullOrEmpty(code) ? "WebSocket 连接已关闭" : "WebSocket 连接已关闭 code=" + code);
        }

        // ============================== 收包 ==============================

        private void HandleWsMessage(string json)
        {
            WsIncoming incoming = null;
            bool parsed = true;
            try { incoming = JsonUtility.FromJson<WsIncoming>(json); }
            catch { parsed = false; }

            bool handled = false;
            string errorText = null;

            if (parsed && incoming != null)
            {
                if (incoming.error != null && !string.IsNullOrEmpty(incoming.error.message))
                {
                    errorText = $"服务端错误 {incoming.error.code}: {incoming.error.message}";
                }
                else
                {
                    var data = incoming.match_data;
                    if (data != null && !string.IsNullOrEmpty(data.data))
                    {
                        try
                        {
                            byte[] bytes = Convert.FromBase64String(data.data);
                            handled = DispatchMatchData((int)data.op_code, bytes);
                        }
                        catch { }
                    }
                }
            }

            Debug.Log($"[WxNakama][RECV]{(handled ? "[已处理]" : "[未处理]")} {json}");
            if (errorText != null) Debug.LogWarning("[WxNakama] " + errorText);
        }

        private bool DispatchMatchData(int opCode, byte[] bytes)
        {
            switch (opCode)
            {
                case 100: // ROOM_EVENT_STATE
                    EmitPush(MessageIds.RoomStatePush, bytes);
                    return true;
                case 101: // ROOM_EVENT_GAME_START
                    EmitPush(MessageIds.GameStartPush, bytes);
                    return true;
                case 102: // ROOM_EVENT_LOCATION_CONFLICT
                    EmitPush(MessageIds.LocationConflictPush, bytes);
                    return true;
                case 103: // ROOM_EVENT_SNAPSHOT
                    HandleSnapshot(bytes);
                    return true;
                case 200: // GAME_EVENT_STATE
                    EmitPush(MessageIds.GameStatePush, bytes);
                    return true;
                case 201: // GAME_EVENT_RESULT
                    EmitPush(MessageIds.GameResultPush, bytes);
                    return true;
                case 202: // GAME_EVENT_VOICE
                    EmitPush(MessageIds.VoicePush, bytes);
                    return true;
                default:
                    return false;
            }
        }

        private void HandleSnapshot(byte[] bytes)
        {
            RoomSnapshot snapshot;
            try { snapshot = RoomSnapshot.Parser.ParseFrom(bytes); }
            catch (Exception e)
            {
                Debug.LogError($"[WxNakama] 快照解析失败: {e.Message}");
                return;
            }

            if (snapshot.Room != null) EmitPush(MessageIds.RoomStatePush, snapshot.Room.ToByteArray());
            if (snapshot.HasGame && snapshot.Game != null) EmitPush(MessageIds.GameStatePush, snapshot.Game.ToByteArray());
            if (snapshot.HasResult && snapshot.Result != null) EmitPush(MessageIds.GameResultPush, snapshot.Result.ToByteArray());
        }

        private void EmitPush(uint cmd, byte[] body)
        {
            Emit(new Envelope
            {
                Cmd = cmd,
                Seq = 0,
                Code = 0,
                Msg = string.Empty,
                Body = body != null ? ByteString.CopyFrom(body) : ByteString.Empty,
            });
        }

        private void Emit(Envelope envelope)
        {
            var frame = FrameCodec.Pack(envelope.ToByteArray());
            OnData?.Invoke(frame, frame.Length);
        }

        // ============================== 请求处理 ==============================

        private void HandleEnvelope(Envelope request)
        {
            try
            {
                switch (request.Cmd)
                {
                    case MessageIds.LoginReq:
                        HandleLogin(request);
                        break;
                    case MessageIds.LobbyInfoReq:
                        HandleLobbyInfo(request);
                        break;
                    case MessageIds.CreateRoomReq:
                        HandleCreateRoom(request);
                        break;
                    case MessageIds.JoinRoomReq:
                        HandleJoinRoom(request);
                        break;
                    case MessageIds.LeaveRoomReq:
                        HandleLeaveRoom(request);
                        break;
                    case MessageIds.ReadyReq:
                        SendMatchOp(request, 1);
                        break;
                    case MessageIds.PlayCardsReq:
                        SendMatchOp(request, 10);
                        break;
                    case MessageIds.PassReq:
                        SendMatchOp(request, 16);
                        break;
                    case MessageIds.LocationConfirmReq:
                        SendMatchOp(request, 2);
                        break;
                    case MessageIds.DeclareBaoReq:
                        SendMatchOp(request, 19);
                        break;
                    case MessageIds.VoiceReq:
                        SendMatchOp(request, 20);
                        break;
                    case MessageIds.ReconnectReq:
                        HandleReconnect(request);
                        break;
                    // 心跳由 Nakama WebSocket 自身维持，忽略自定义心跳。
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[WxNakama] 处理 cmd={request.Cmd} 失败: {e}");
            }
        }

        private void HandleLogin(Envelope request)
        {
            WechatLoginRequest body = null;
            try { body = WechatLoginRequest.Parser.ParseFrom(request.Body); }
            catch { }

            string desiredId = body != null && !string.IsNullOrEmpty(body.Code)
                ? body.Code
                : ResolveDeviceId();

            if (desiredId != _authId || string.IsNullOrEmpty(_token))
            {
                Authenticate(desiredId, ok =>
                {
                    if (!ok)
                    {
                        Reply(request, MessageIds.LoginResp, null, 1, "登录认证失败");
                        return;
                    }

                    int generation = ++_generation;
                    RestartSocket(generation, restarted =>
                    {
                        if (!restarted)
                        {
                            Reply(request, MessageIds.LoginResp, null, 1, "WebSocket 连接失败");
                            return;
                        }

                        ReplyLoginOk(request);
                    });
                });
                return;
            }

            ReplyLoginOk(request);
        }

        private void ReplyLoginOk(Envelope request)
        {
            Reply(request, MessageIds.LoginResp, new WechatLoginResponse
            {
                UserId = _userId ?? string.Empty,
                Username = _username ?? string.Empty,
                Token = _token ?? string.Empty,
                RefreshToken = _refreshToken ?? string.Empty,
                Created = false,
                NeedProfile = true,
            });
        }

        private void HandleLobbyInfo(Envelope request)
        {
            CallRpc("user_get_profile", Array.Empty<byte>(), result =>
            {
                if (!result.Ok)
                {
                    Reply(request, MessageIds.LobbyInfoResp, null, result.Code, result.Message);
                    return;
                }

                GetProfileResponse profile;
                try { profile = GetProfileResponse.Parser.ParseFrom(result.Payload); }
                catch (Exception e)
                {
                    Reply(request, MessageIds.LobbyInfoResp, null, 2, "资料解析失败");
                    Debug.LogError($"[WxNakama] user_get_profile 解析失败: {e.Message}");
                    return;
                }

                if (!string.IsNullOrEmpty(profile.Username)) _username = profile.Username;
                Reply(request, MessageIds.LobbyInfoResp, profile);
            });
        }

        private void HandleCreateRoom(Envelope request)
        {
            CallRpc("room_create", request.Body.ToByteArray(), result =>
            {
                if (!result.Ok)
                {
                    Reply(request, MessageIds.CreateRoomResp, null, result.Code, result.Message);
                    return;
                }

                CreateRoomResponse response;
                try { response = CreateRoomResponse.Parser.ParseFrom(result.Payload); }
                catch (Exception e)
                {
                    Reply(request, MessageIds.CreateRoomResp, null, 2, "创建房间回包解析失败");
                    Debug.LogError($"[WxNakama] room_create 解析失败: {e.Message}");
                    return;
                }

                _roomId = response.RoomId;
                _matchId = response.MatchId;
                _cachedJoinResponse = new JoinRoomResponse
                {
                    RoomId = response.RoomId,
                    MatchId = response.MatchId,
                    GameMode = response.GameMode,
                    MaxPlayers = response.MaxPlayers,
                    Status = response.Status,
                    Rules = response.Rules,
                    CompetitionId = response.CompetitionId,
                }.ToByteArray();

                if (!string.IsNullOrEmpty(response.MatchId)) JoinMatchWithLocation(response.MatchId);

                Reply(request, MessageIds.CreateRoomResp, response);
            });
        }

        private void HandleJoinRoom(Envelope request)
        {
            JoinRoomRequest join;
            try { join = JoinRoomRequest.Parser.ParseFrom(request.Body); }
            catch (Exception e)
            {
                Reply(request, MessageIds.JoinRoomResp, null, 2, "加入房间请求解析失败");
                Debug.LogError($"[WxNakama] JoinRoomRequest 解析失败: {e.Message}");
                return;
            }

            // 房主创建后牌桌会再同步一次房间，直接复用已有回包，避免重复调用 RPC。
            if (!string.IsNullOrEmpty(_roomId) && join.RoomId == _roomId && _cachedJoinResponse != null)
            {
                Reply(request, MessageIds.JoinRoomResp, JoinRoomResponse.Parser.ParseFrom(_cachedJoinResponse));
                return;
            }

            CallRpc("room_join", request.Body.ToByteArray(), result =>
            {
                if (!result.Ok)
                {
                    Reply(request, MessageIds.JoinRoomResp, null, result.Code, result.Message);
                    return;
                }

                JoinRoomResponse response;
                try { response = JoinRoomResponse.Parser.ParseFrom(result.Payload); }
                catch (Exception e)
                {
                    Reply(request, MessageIds.JoinRoomResp, null, 2, "加入房间回包解析失败");
                    Debug.LogError($"[WxNakama] room_join 解析失败: {e.Message}");
                    return;
                }

                string previousMatch = _matchId;
                _roomId = response.RoomId;
                _matchId = response.MatchId;
                _cachedJoinResponse = response.ToByteArray();

                if (!string.IsNullOrEmpty(previousMatch) && previousMatch != response.MatchId)
                    SendMatchLeave(previousMatch);

                if (!string.IsNullOrEmpty(response.MatchId)) JoinMatchWithLocation(response.MatchId);

                Reply(request, MessageIds.JoinRoomResp, response);
            });
        }

        private void HandleLeaveRoom(Envelope request)
        {
            CallRpc("room_dissolve", request.Body.ToByteArray(), result =>
            {
                if (!result.Ok)
                {
                    Reply(request, MessageIds.LeaveRoomResp, null, result.Code, result.Message);
                    return;
                }

                DissolveRoomResponse response;
                try { response = DissolveRoomResponse.Parser.ParseFrom(result.Payload); }
                catch (Exception e)
                {
                    Reply(request, MessageIds.LeaveRoomResp, null, 2, "解散房间回包解析失败");
                    Debug.LogError($"[WxNakama] room_dissolve 解析失败: {e.Message}");
                    return;
                }

                if (!string.IsNullOrEmpty(_matchId)) SendMatchLeave(_matchId);

                _matchId = null;
                _roomId = null;
                _cachedJoinResponse = null;

                Reply(request, MessageIds.LeaveRoomResp, response);
            });
        }

        private void HandleReconnect(Envelope request)
        {
            Reply(request, MessageIds.ReconnectResp, new ReconnectResp
            {
                Scene = string.IsNullOrEmpty(_roomId) ? "lobby" : "table",
                UserId = _userId ?? string.Empty,
                Nickname = _username ?? string.Empty,
                RoomId = _roomId ?? string.Empty,
                MatchId = _matchId ?? string.Empty,
            });
        }

        private void SendMatchOp(Envelope request, int opCode)
        {
            string matchId = _matchId;
            if (string.IsNullOrEmpty(matchId))
            {
                Debug.LogWarning($"[WxNakama] 尚未加入对局，忽略 op={opCode}");
                return;
            }

            byte[] body = request.Body == null ? Array.Empty<byte>() : request.Body.ToByteArray();
            SendMatchData(matchId, opCode, body);
        }

        private void Reply(Envelope request, uint cmd, IMessage body, int code = 0, string msg = null)
        {
            Emit(new Envelope
            {
                Cmd = cmd,
                Seq = request.Seq,
                Code = code,
                Msg = msg ?? string.Empty,
                Body = body != null ? body.ToByteString() : ByteString.Empty,
            });
        }

        // ============================== WebSocket 发送 ==============================

        /// <summary>进房前取定位并随 match_join.metadata 上报；编辑器不报，避免演示坐标造成误判。</summary>
        private void JoinMatchWithLocation(string matchId)
        {
            if (Application.isEditor)
            {
                SendMatchJoin(matchId, 0d, 0d);
                return;
            }

            ChangPai.Core.LocationService.Get(
                (latitude, longitude) => SendMatchJoin(matchId, latitude, longitude),
                _ => SendMatchJoin(matchId, 0d, 0d));
        }

        private void SendMatchJoin(string matchId, double latitude, double longitude)
        {
            var join = new WsMatchJoin { match_id = matchId };
            if (ChangPai.Core.LocationService.IsValid(latitude, longitude))
            {
                join.metadata = new WsMatchMetadata
                {
                    lat = latitude.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture),
                    lng = longitude.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture),
                };
            }
            else
            {
                Debug.LogWarning("[WxNakama] 未取得有效定位，match_join 不带 metadata");
            }

            string json = JsonUtility.ToJson(new WsMatchJoinEnvelope
            {
                cid = NextCid(),
                match_join = join,
            });
            SendWsJson(json);
        }

        private void SendMatchLeave(string matchId)
        {
            string json = JsonUtility.ToJson(new WsMatchLeaveEnvelope
            {
                cid = NextCid(),
                match_leave = new WsMatchLeave { match_id = matchId },
            });
            SendWsJson(json);
        }

        private void SendMatchData(string matchId, int opCode, byte[] body)
        {
            string json = JsonUtility.ToJson(new WsMatchDataEnvelope
            {
                cid = NextCid(),
                match_data_send = new WsMatchDataSend
                {
                    match_id = matchId,
                    op_code = opCode,
                    data = body != null && body.Length > 0 ? Convert.ToBase64String(body) : string.Empty,
                    reliable = true,
                },
            });
            SendWsJson(json);
        }

        private void SendWsJson(string json)
        {
            if (!_connected) return;

            Debug.Log($"[WxNakama][SEND] {json}");
            try { WxWsBridge.WXWS_Send(json); }
            catch (Exception e) { Debug.LogWarning($"[WxNakama] 发送失败: {e.Message}"); }
        }

        private static int s_cid;

        private static string NextCid()
        {
            return (++s_cid).ToString();
        }

        // ============================== HTTP ==============================

        private struct RpcResult
        {
            public bool Ok;
            public int Code;
            public string Message;
            public byte[] Payload;
        }

        private void CallRpc(string name, byte[] payload, Action<RpcResult> onDone)
        {
            string url = _httpBase + "/v2/rpc/" + name + "?unwrap=true";
            string body = payload != null && payload.Length > 0 ? Convert.ToBase64String(payload) : string.Empty;

            var request = new UnityWebRequest(url, "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "text/plain");
            request.SetRequestHeader("Authorization", "Bearer " + (_token ?? string.Empty));

            Debug.Log($"[WxNakama][RPC][SEND] {name} body={(string.IsNullOrEmpty(body) ? "{}" : body)}");

            HttpPump.Instance.Run(request, _ =>
            {
                RpcResult result;
                try
                {
                    string text = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                    Debug.Log($"[WxNakama][RPC][RECV] {name} status={(int)request.responseCode} body={(string.IsNullOrEmpty(text) ? "{}" : text)}");

                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        result = new RpcResult
                        {
                            Ok = false,
                            Code = (int)request.responseCode,
                            Message = ParseServerError(text),
                        };
                    }
                    else
                    {
                        result = new RpcResult
                        {
                            Ok = true,
                            Code = 0,
                            Message = string.Empty,
                            Payload = DecodePayload(text),
                        };
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[WxNakama] RPC {name} 失败: {e.Message}");
                    result = new RpcResult { Ok = false, Code = -1, Message = "网络请求失败" };
                }
                finally
                {
                    request.Dispose();
                }

                try { onDone?.Invoke(result); }
                catch (Exception e) { Debug.LogError($"[WxNakama] RPC {name} 回调异常: {e}"); }
            });
        }

        private void Authenticate(string deviceId, Action<bool> onDone)
        {
            string nickname = BuildNakamaUsername(deviceId);
            string url = _httpBase + "/v2/account/authenticate/device?create=true&username="
                         + Uri.EscapeDataString(nickname);
            string json = JsonUtility.ToJson(new DeviceAuthRequest { id = deviceId, create = true });

            var request = new UnityWebRequest(url, "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization",
                "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ServerKey + ":")));

            Debug.Log($"[WxNakama][AUTH][SEND] {json}");

            HttpPump.Instance.Run(request, _ =>
            {
                bool ok = false;
                try
                {
                    string text = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogError($"[WxNakama] 设备认证失败 {(int)request.responseCode}: {ParseServerError(text)}");
                    }
                    else
                    {
                        var session = JsonUtility.FromJson<NakamaSession>(text);
                        if (session == null || string.IsNullOrEmpty(session.token))
                        {
                            Debug.LogError("[WxNakama] 设备认证回包缺少 token");
                        }
                        else
                        {
                            _token = session.token;
                            _refreshToken = session.refresh_token;
                            _userId = session.user_id;
                            _username = session.username;
                            _authId = deviceId;

                            // Nakama 的设备认证回包只有 token，user_id / username 在 JWT 载荷里。
                            if (string.IsNullOrEmpty(_userId) || string.IsNullOrEmpty(_username))
                            {
                                var jwt = DecodeJwtPayload(_token);
                                if (jwt != null)
                                {
                                    if (string.IsNullOrEmpty(_userId)) _userId = jwt.uid;
                                    if (string.IsNullOrEmpty(_username)) _username = jwt.usn;
                                }
                            }

                            Debug.Log($"[WxNakama][AUTH][RECV] status={(int)request.responseCode} user={_userId} name={_username}");
                            ok = true;
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[WxNakama] 设备认证异常: {e.Message}");
                }
                finally
                {
                    request.Dispose();
                }

                try { onDone?.Invoke(ok); }
                catch (Exception e) { Debug.LogError($"[WxNakama] 认证回调异常: {e}"); }
            });
        }

        /// <summary>解析 JWT 载荷，取 Nakama 的用户 ID 与用户名。</summary>
        private static JwtPayload DecodeJwtPayload(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;

            var parts = token.Split('.');
            if (parts.Length < 2) return null;

            string payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2: payload += "=="; break;
                case 3: payload += "="; break;
            }

            try
            {
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                return JsonUtility.FromJson<JwtPayload>(json);
            }
            catch
            {
                return null;
            }
        }

        private static byte[] DecodePayload(string text)
        {
            if (string.IsNullOrEmpty(text)) return Array.Empty<byte>();
            try { return Convert.FromBase64String(text); }
            catch { return Encoding.UTF8.GetBytes(text); }
        }

        private static string ParseServerError(string text)
        {
            if (string.IsNullOrEmpty(text)) return "服务器返回错误";
            try
            {
                var error = JsonUtility.FromJson<NakamaError>(text);
                if (error != null && !string.IsNullOrEmpty(error.message)) return error.message;
            }
            catch { }
            return text;
        }

        private void ParseBaseUrl(string url)
        {
            string value = (url ?? string.Empty).Trim();
            string scheme = "http";

            int schemeIndex = value.IndexOf("://", StringComparison.Ordinal);
            if (schemeIndex >= 0)
            {
                scheme = value.Substring(0, schemeIndex).ToLowerInvariant();
                value = value.Substring(schemeIndex + 3);
            }

            bool secure = scheme == "https" || scheme == "wss";
            int slashIndex = value.IndexOf('/');
            string authority = slashIndex >= 0 ? value.Substring(0, slashIndex) : value;

            _httpBase = (secure ? "https" : "http") + "://" + authority;
            _wsBase = (secure ? "wss" : "ws") + "://" + authority + "/ws";
        }

        private string BuildWsUrl(string token)
        {
            return _wsBase + "?token=" + Uri.EscapeDataString(token ?? string.Empty)
                   + "&format=json&status=true";
        }

        /// <summary>与 H5 一致：设备账号使用 web_&lt;设备标识前 12 位&gt; 作为 Nakama 用户名。</summary>
        private static string BuildNakamaUsername(string deviceId)
        {
            var builder = new StringBuilder("web_");
            foreach (char c in deviceId ?? string.Empty)
            {
                if (builder.Length >= 16) break;
                if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
            }
            if (builder.Length <= 4) builder.Append("player");
            return builder.ToString();
        }

        private static string ResolveDeviceId()
        {
            string id = UnityEngine.SystemInfo.deviceUniqueIdentifier;
            if (!string.IsNullOrEmpty(id) && id != "unknown") return id;

            id = PlayerPrefs.GetString(DeviceIdPrefsKey, string.Empty);
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(DeviceIdPrefsKey, id);
                PlayerPrefs.Save();
            }
            return id;
        }

        // ============================== HTTP 轮询 ==============================

        private sealed class HttpJob
        {
            public UnityWebRequest Request;
            public Action<UnityWebRequest> OnDone;
            public float Deadline;
        }

        /// <summary>
        /// WebGL 单线程环境下不能阻塞等待 UnityWebRequest，这里用常驻 MonoBehaviour 每帧轮询。
        /// </summary>
        private sealed class HttpPump : MonoBehaviour
        {
            private static HttpPump s_instance;
            private readonly List<HttpJob> _jobs = new List<HttpJob>();

            public static HttpPump Instance
            {
                get
                {
                    if (s_instance == null)
                    {
                        var go = new GameObject("WxHttpPump");
                        DontDestroyOnLoad(go);
                        s_instance = go.AddComponent<HttpPump>();
                    }
                    return s_instance;
                }
            }

            public void Run(UnityWebRequest request, Action<UnityWebRequest> onDone)
            {
                request.timeout = 15;
                _jobs.Add(new HttpJob
                {
                    Request = request,
                    OnDone = onDone,
                    Deadline = Time.realtimeSinceStartup + 15f,
                });

                try { request.SendWebRequest(); }
                catch (Exception e) { Debug.LogError($"[WxNakama] 发起 HTTP 请求失败: {e.Message}"); }
            }

            private void Update()
            {
                if (_jobs.Count == 0) return;

                for (int i = _jobs.Count - 1; i >= 0; i--)
                {
                    var job = _jobs[i];
                    var request = job.Request;

                    if (!request.isDone)
                    {
                        if (Time.realtimeSinceStartup < job.Deadline) continue;
                        try { request.Abort(); } catch { }
                        if (!request.isDone) continue;
                    }

                    _jobs.RemoveAt(i);
                    try { job.OnDone?.Invoke(request); }
                    catch (Exception e) { Debug.LogError($"[WxNakama] HTTP 回调异常: {e}"); }
                }
            }

            private void OnDestroy()
            {
                if (s_instance == this) s_instance = null;
            }
        }
    }
}
#endif
