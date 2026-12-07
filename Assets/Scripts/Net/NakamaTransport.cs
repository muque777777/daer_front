using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Daer.Api;
using ChangPai.Core;
using Google.Protobuf;
using UnityEngine;

#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.WebSockets;
#endif

namespace ChangPai.Net
{
    /// <summary>
    /// Nakama 传输层：对上仍然保持 ITransport 的「二进制帧」接口，内部完成
    ///   1. HTTP 设备认证换取 token；
    ///   2. 携带 token 连接 /ws；
    ///   3. 把 Envelope 请求翻译成 Nakama RPC / match_data，把回包再翻译成 Envelope。
    /// 这样 GameNet / LobbyManager / TableManager 等业务层无需改动。
    /// </summary>
    public sealed class NakamaTransport : ITransport
    {
        /// <summary>Nakama 服务器密钥（生产环境请务必更换）。</summary>
        private const string ServerKey = "defaultkey";

        private const string DeviceIdPrefsKey = "daer_device_id";

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        private readonly object _sync = new object();
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        private string _wsBase;
        private string _httpBase;

        private string _token;
        private string _refreshToken;
        private string _userId;
        private string _username;
        private string _authId;
        private volatile string _matchId;
        private string _roomId;
        private byte[] _cachedJoinResponse;

        private volatile bool _connected;
        private int _generation;
        private CancellationTokenSource _cts;

#if !UNITY_WEBGL || UNITY_EDITOR
        private ClientWebSocket _socket;
#endif

        public bool IsConnected => _connected;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        // ============================== ITransport ==============================

        public void Connect(string url)
        {
            ParseBaseUrl(url);
            _connected = false;

            int generation;
            lock (_sync) { generation = ++_generation; }
            _ = ConnectAsync(generation);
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
                Debug.LogError($"[Nakama] 信封解析失败: {e.Message}");
                return;
            }

            _ = Task.Run(() => HandleEnvelopeAsync(envelope));
        }

        public void Close()
        {
            lock (_sync) { _generation++; }
            _connected = false;
            AbortSocket();
        }

        public void Tick()
        {
        }

        // ============================== 建立连接 ==============================

        private async Task ConnectAsync(int generation)
        {
            // 重连时沿用上次登录使用的账号标识，避免切回默认设备账号。
            string authId = string.IsNullOrEmpty(_authId) ? ResolveDeviceId() : _authId;
            if (!await AuthenticateAsync(authId).ConfigureAwait(false))
            {
                if (generation == _generation) RaiseClosed("设备认证失败");
                return;
            }

            if (generation != _generation) return;

            if (!await OpenSocketAsync(BuildWsUrl(_token), generation).ConfigureAwait(false)) return;
            if (generation != _generation) return;

            Debug.Log($"[Nakama] 已连接 {_httpBase}，账号 {_authId}，用户 {_userId}");

            if (!string.IsNullOrEmpty(_matchId))
                JoinMatchWithLocation(_matchId);

            if (generation == _generation) OnConnected?.Invoke();
        }

        /// <summary>登录账号变化时换一个 token 重开 WebSocket（不触发 NetworkManager 的重连流程）。</summary>
        private async Task<bool> RestartSocketAsync()
        {
            int generation;
            lock (_sync) { generation = ++_generation; }
            AbortSocket();

            if (!await OpenSocketAsync(BuildWsUrl(_token), generation).ConfigureAwait(false)) return false;
            if (generation != _generation) return false;

            if (!string.IsNullOrEmpty(_matchId))
                JoinMatchWithLocation(_matchId);

            return true;
        }

        private async Task<bool> OpenSocketAsync(string wsUrl, int generation)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            var socket = new ClientWebSocket();
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            var cts = new CancellationTokenSource();

            lock (_sync)
            {
                if (generation != _generation) { cts.Dispose(); return false; }
                _socket = socket;
                _cts = cts;
            }

            try
            {
                await socket.ConnectAsync(new Uri(wsUrl), cts.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                if (generation == _generation) RaiseClosed("WebSocket 连接失败: " + e.Message);
                return false;
            }

            _connected = true;
            _ = ReceiveLoopAsync(socket, cts, generation);
            return true;
#else
            await Task.CompletedTask;
            RaiseClosed("WebGL/小游戏平台不支持 NakamaTransport");
            return false;
#endif
        }

        private void AbortSocket()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            ClientWebSocket socket;
            CancellationTokenSource cts;
            lock (_sync)
            {
                socket = _socket;
                cts = _cts;
                _socket = null;
                _cts = null;
            }

            _connected = false;
            try { cts?.Cancel(); } catch { }
            try { socket?.Abort(); } catch { }
            try { socket?.Dispose(); } catch { }
            try { cts?.Dispose(); } catch { }
#endif
        }

        private void RaiseClosed(string reason)
        {
            _connected = false;
            OnClosed?.Invoke(string.IsNullOrEmpty(reason) ? "连接已断开" : reason);
        }

        // ============================== 收包 ==============================

#if !UNITY_WEBGL || UNITY_EDITOR
        private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationTokenSource cts, int generation)
        {
            var buffer = new byte[8192];
            var message = new MemoryStream();

            try
            {
                while (socket.State == WebSocketState.Open && generation == _generation)
                {
                    var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        if (generation == _generation) RaiseClosed("服务器关闭了连接");
                        break;
                    }

                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        message.Write(buffer, 0, result.Count);
                        if (result.EndOfMessage)
                        {
                            string json = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                            message.SetLength(0);
                            HandleWsMessage(json);
                        }
                    }
                    else
                    {
                        message.SetLength(0); // 忽略二进制消息
                    }
                }
            }
            catch (Exception e)
            {
                if (generation == _generation) RaiseClosed(e.Message);
            }
        }
#endif

        private void HandleWsMessage(string json)
        {
            WsIncoming incoming = null;
            bool parsed = true;
            try { incoming = JsonUtility.FromJson<WsIncoming>(json); }
            catch { parsed = false; }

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
                            DispatchMatchData((int)data.op_code, bytes);
                        }
                        catch { }
                    }
                }
            }

            if (errorText != null) Debug.LogWarning("[Nakama] " + errorText);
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
                Debug.LogError($"[Nakama] 快照解析失败: {e.Message}");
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

        private async Task HandleEnvelopeAsync(Envelope request)
        {
            try
            {
                switch (request.Cmd)
                {
                    case MessageIds.LoginReq:
                        await HandleLoginAsync(request).ConfigureAwait(false);
                        break;
                    case MessageIds.LobbyInfoReq:
                        await HandleLobbyInfoAsync(request).ConfigureAwait(false);
                        break;
                    case MessageIds.CreateRoomReq:
                        await HandleCreateRoomAsync(request).ConfigureAwait(false);
                        break;
                    case MessageIds.JoinRoomReq:
                        await HandleJoinRoomAsync(request).ConfigureAwait(false);
                        break;
                    case MessageIds.LeaveRoomReq:
                        await HandleLeaveRoomAsync(request).ConfigureAwait(false);
                        break;
                    case MessageIds.ReadyReq:
                        await SendMatchOpAsync(request, 1).ConfigureAwait(false);
                        break;
                    case MessageIds.PlayCardsReq:
                        await SendMatchOpAsync(request, 10).ConfigureAwait(false);
                        break;
                    case MessageIds.PassReq:
                        await SendMatchOpAsync(request, 16).ConfigureAwait(false);
                        break;
                    case MessageIds.LocationConfirmReq:
                        await SendMatchOpAsync(request, 2).ConfigureAwait(false);
                        break;
                    case MessageIds.DeclareBaoReq:
                        await SendMatchOpAsync(request, 19).ConfigureAwait(false);
                        break;
                    case MessageIds.VoiceReq:
                        await SendMatchOpAsync(request, 20).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopWalletReq:
                        await HandleRpcAsync(request, "shop_wallet_get", MessageIds.ShopWalletResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopProductsReq:
                        await HandleRpcAsync(request, "shop_products_list", MessageIds.ShopProductsResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopRechargeCreateReq:
                        await HandleRpcAsync(request, "shop_recharge_create", MessageIds.ShopRechargeCreateResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopRechargeGetReq:
                        await HandleRpcAsync(request, "shop_recharge_get", MessageIds.ShopRechargeGetResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopRechargeListReq:
                        await HandleRpcAsync(request, "shop_recharge_list", MessageIds.ShopRechargeListResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopInventoryReq:
                        await HandleRpcAsync(request, "shop_items_list", MessageIds.ShopInventoryResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ShopItemPurchaseReq:
                        await HandleRpcAsync(request, "shop_item_purchase", MessageIds.ShopItemPurchaseResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionListReq:
                        await HandleRpcAsync(request, "competition_list", MessageIds.CompetitionListResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionCreateReq:
                        await HandleRpcAsync(request, "competition_create", MessageIds.CompetitionCreateResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionDetailReq:
                        await HandleRpcAsync(request, "competition_detail", MessageIds.CompetitionDetailResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionApplyReq:
                        await HandleRpcAsync(request, "competition_apply", MessageIds.CompetitionApplyResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionReviewReq:
                        await HandleRpcAsync(request, "competition_review", MessageIds.CompetitionReviewResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionLeaveReq:
                        await HandleRpcAsync(request, "competition_leave", MessageIds.CompetitionLeaveResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionRemoveMemberReq:
                        await HandleRpcAsync(request, "competition_remove_member", MessageIds.CompetitionRemoveMemberResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionEndReq:
                        await HandleRpcAsync(request, "competition_end", MessageIds.CompetitionEndResp).ConfigureAwait(false);
                        break;
                    case MessageIds.CompetitionLeaderboardReq:
                        await HandleRpcAsync(request, "competition_leaderboard", MessageIds.CompetitionLeaderboardResp).ConfigureAwait(false);
                        break;
                    case MessageIds.HistoryListReq:
                        await HandleRpcAsync(request, "game_history_list", MessageIds.HistoryListResp).ConfigureAwait(false);
                        break;
                    case MessageIds.HistoryGetReq:
                        await HandleRpcAsync(request, "game_history_get", MessageIds.HistoryGetResp).ConfigureAwait(false);
                        break;
                    case MessageIds.ReconnectReq:
                        HandleReconnect(request);
                        break;
                    // 心跳由 Nakama WebSocket 自身维持，忽略自定义心跳。
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Nakama] 处理 cmd={request.Cmd} 失败: {e}");
            }
        }

        private async Task HandleLoginAsync(Envelope request)
        {
            WechatLoginRequest body = null;
            try { body = WechatLoginRequest.Parser.ParseFrom(request.Body); }
            catch { }

            string desiredId = body != null && !string.IsNullOrEmpty(body.Code)
                ? body.Code
                : ResolveDeviceId();

            if (desiredId != _authId || string.IsNullOrEmpty(_token))
            {
                if (!await AuthenticateAsync(desiredId).ConfigureAwait(false))
                {
                    Reply(request, MessageIds.LoginResp, null, 1, "登录认证失败");
                    return;
                }

                if (!await RestartSocketAsync().ConfigureAwait(false))
                {
                    Reply(request, MessageIds.LoginResp, null, 1, "WebSocket 连接失败");
                    return;
                }
            }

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

        private async Task HandleLobbyInfoAsync(Envelope request)
        {
            var result = await CallRpcAsync("user_get_profile", Array.Empty<byte>()).ConfigureAwait(false);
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
                Debug.LogError($"[Nakama] user_get_profile 解析失败: {e.Message}");
                return;
            }

            if (!string.IsNullOrEmpty(profile.Username)) _username = profile.Username;
            Reply(request, MessageIds.LobbyInfoResp, profile);
        }

        private async Task HandleCreateRoomAsync(Envelope request)
        {
            var result = await CallRpcAsync("room_create", request.Body.ToByteArray()).ConfigureAwait(false);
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
                Debug.LogError($"[Nakama] room_create 解析失败: {e.Message}");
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

            if (!string.IsNullOrEmpty(response.MatchId))
                JoinMatchWithLocation(response.MatchId);

            Reply(request, MessageIds.CreateRoomResp, response);
        }

        private async Task HandleJoinRoomAsync(Envelope request)
        {
            JoinRoomRequest join;
            try { join = JoinRoomRequest.Parser.ParseFrom(request.Body); }
            catch (Exception e)
            {
                Reply(request, MessageIds.JoinRoomResp, null, 2, "加入房间请求解析失败");
                Debug.LogError($"[Nakama] JoinRoomRequest 解析失败: {e.Message}");
                return;
            }

            // 房主创建后牌桌会再同步一次房间，直接复用已有回包，避免重复调用 RPC。
            if (!string.IsNullOrEmpty(_roomId) && join.RoomId == _roomId && _cachedJoinResponse != null)
            {
                Reply(request, MessageIds.JoinRoomResp, JoinRoomResponse.Parser.ParseFrom(_cachedJoinResponse));
                return;
            }

            var result = await CallRpcAsync("room_join", request.Body.ToByteArray()).ConfigureAwait(false);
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
                Debug.LogError($"[Nakama] room_join 解析失败: {e.Message}");
                return;
            }

            string previousMatch = _matchId;
            _roomId = response.RoomId;
            _matchId = response.MatchId;
            _cachedJoinResponse = response.ToByteArray();

            if (!string.IsNullOrEmpty(previousMatch) && previousMatch != response.MatchId)
                await SendMatchLeaveAsync(previousMatch).ConfigureAwait(false);

            if (!string.IsNullOrEmpty(response.MatchId))
                JoinMatchWithLocation(response.MatchId);

            Reply(request, MessageIds.JoinRoomResp, response);
        }

        private async Task HandleLeaveRoomAsync(Envelope request)
        {
            var result = await CallRpcAsync("room_dissolve", request.Body.ToByteArray()).ConfigureAwait(false);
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
                Debug.LogError($"[Nakama] room_dissolve 解析失败: {e.Message}");
                return;
            }

            if (!string.IsNullOrEmpty(_matchId))
                await SendMatchLeaveAsync(_matchId).ConfigureAwait(false);

            _matchId = null;
            _roomId = null;
            _cachedJoinResponse = null;

            Reply(request, MessageIds.LeaveRoomResp, response);
        }

        /// <summary>通用 RPC 转发：请求体原样发给 Nakama RPC，响应体原样回给业务层。</summary>
        private async Task HandleRpcAsync(Envelope request, string rpc, uint responseCmd)
        {
            byte[] payload = request.Body != null ? request.Body.ToByteArray() : Array.Empty<byte>();
            var result = await CallRpcAsync(rpc, payload).ConfigureAwait(false);
            if (!result.Ok)
            {
                Reply(request, responseCmd, null, result.Code, result.Message);
                return;
            }

            Emit(new Envelope
            {
                Cmd = responseCmd,
                Seq = request.Seq,
                Code = 0,
                Msg = string.Empty,
                Body = result.Payload != null && result.Payload.Length > 0
                    ? ByteString.CopyFrom(result.Payload)
                    : ByteString.Empty,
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

        private async Task SendMatchOpAsync(Envelope request, int opCode)
        {
            string matchId = _matchId;
            if (string.IsNullOrEmpty(matchId))
            {
                Debug.LogWarning($"[Nakama] 尚未加入对局，忽略 op={opCode}");
                return;
            }

            byte[] body = request.Body == null ? Array.Empty<byte>() : request.Body.ToByteArray();
            await SendMatchDataAsync(matchId, opCode, body).ConfigureAwait(false);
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
                SendMatchJoinAsync(matchId, 0d, 0d);
                return;
            }

            ChangPai.Core.LocationService.Get(
                (latitude, longitude) => { SendMatchJoinAsync(matchId, latitude, longitude); },
                error => { SendMatchJoinAsync(matchId, 0d, 0d); });
        }

        private async Task SendMatchJoinAsync(string matchId, double latitude, double longitude)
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

            string json = JsonUtility.ToJson(new WsMatchJoinEnvelope
            {
                cid = NextCid(),
                match_join = join,
            });
            await SendWsJsonAsync(json).ConfigureAwait(false);
        }

        private async Task SendMatchLeaveAsync(string matchId)
        {
            string json = JsonUtility.ToJson(new WsMatchLeaveEnvelope
            {
                cid = NextCid(),
                match_leave = new WsMatchLeave { match_id = matchId },
            });
            await SendWsJsonAsync(json).ConfigureAwait(false);
        }

        private async Task SendMatchDataAsync(string matchId, int opCode, byte[] body)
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
            await SendWsJsonAsync(json).ConfigureAwait(false);
        }

        private async Task SendWsJsonAsync(string json)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            var socket = _socket;
            var cts = _cts;
            if (socket == null || cts == null || socket.State != WebSocketState.Open) return;

            var bytes = Encoding.UTF8.GetBytes(json);
            await _sendLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Nakama] 发送失败: {e.Message}");
            }
            finally
            {
                _sendLock.Release();
            }
#else
            await Task.CompletedTask;
#endif
        }

        private static int s_cid;

        private static string NextCid()
        {
            return Interlocked.Increment(ref s_cid).ToString();
        }

        // ============================== HTTP ==============================

        private struct RpcResult
        {
            public bool Ok;
            public int Code;
            public string Message;
            public byte[] Payload;
        }

        private async Task<RpcResult> CallRpcAsync(string name, byte[] payload)
        {
            try
            {
                string url = _httpBase + "/v2/rpc/" + name + "?unwrap=true";
                using (var request = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + (_token ?? string.Empty));
                    string body = payload != null && payload.Length > 0
                        ? Convert.ToBase64String(payload)
                        : string.Empty;
                    request.Content = new StringContent(body, Encoding.UTF8, "text/plain");

                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                        {
                            return new RpcResult
                            {
                                Ok = false,
                                Code = (int)response.StatusCode,
                                Message = ParseServerError(text),
                            };
                        }

                        return new RpcResult
                        {
                            Ok = true,
                            Code = 0,
                            Message = string.Empty,
                            Payload = DecodePayload(text),
                        };
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Nakama] RPC {name} 失败: {e.Message}");
                return new RpcResult { Ok = false, Code = -1, Message = "网络请求失败" };
            }
        }

        private async Task<bool> AuthenticateAsync(string deviceId)
        {
            try
            {
                string nickname = BuildNakamaUsername(deviceId);
                string url = _httpBase + "/v2/account/authenticate/device?create=true&username="
                             + Uri.EscapeDataString(nickname);
                using (var request = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    request.Headers.TryAddWithoutValidation("Authorization",
                        "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ServerKey + ":")));
                    string json = JsonUtility.ToJson(new DeviceAuthRequest { id = deviceId, create = true });
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    Debug.Log($"[Nakama][AUTH][SEND] {json}");

                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                        {
                            Debug.LogError($"[Nakama] 设备认证失败 {(int)response.StatusCode}: {ParseServerError(text)}");
                            return false;
                        }

                        var session = JsonUtility.FromJson<NakamaSession>(text);
                        if (session == null || string.IsNullOrEmpty(session.token))
                        {
                            Debug.LogError("[Nakama] 设备认证回包缺少 token");
                            return false;
                        }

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

                        Debug.Log($"[Nakama][AUTH][RECV] status={(int)response.StatusCode} user={_userId} name={_username}");
                        return true;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Nakama] 设备认证异常: {e.Message}");
                return false;
            }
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
            var uri = new Uri(url);
            string scheme = uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == "wss" ? "https" : "http";
            _httpBase = scheme + "://" + uri.Authority;
            _wsBase = url;
        }

        private string BuildWsUrl(string token)
        {
            string separator = _wsBase.IndexOf('?') >= 0 ? "&" : "?";
            return _wsBase + separator + "token=" + Uri.EscapeDataString(token ?? string.Empty)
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
            string id = SystemInfo.deviceUniqueIdentifier;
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

    }
}
