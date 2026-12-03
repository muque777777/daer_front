using System;
using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Game;
using Google.Protobuf;
using UnityEngine;
using Api = Daer.Api;
using LocationService = ChangPai.Core.LocationService;

namespace ChangPai.Net
{
    /// <summary>
    /// 本地模拟服务端：没有真实后端时也能跑通登录、大厅、房间、发牌、心跳、重连。
    /// 所有收发消息体都使用 Assets/Protos 下的最新 proto（命名空间 Daer.Api）。
    /// 真实后端就绪后把 NetworkManager 的 Use Mock Server 关掉即可。
    /// </summary>
    public sealed class MockServer
    {
        private struct PendingFrame
        {
            public float Due;
            public byte[] Frame;
        }

        private sealed class DiscardedCard
        {
            public int Seat;
            public Api.Card Card;
        }

        private const int SelfSeat = 0;
        private const string MockUserId = "23868232";

        private readonly List<PendingFrame> _outbox = new List<PendingFrame>();
        private readonly System.Random _random = new System.Random(20261203);
        private readonly List<Api.Card> _hand = new List<Api.Card>();
        private readonly List<DiscardedCard> _discards = new List<DiscardedCard>();

        private string _nickname = "游客23868232";
        private int _gold = 11100;
        private int _diamond = 18;
        private Api.RoomState _room;
        private int _currentSeat;
        private float _now;

        public void Receive(byte[] frame, float now)
        {
            _now = now;
            if (frame == null || frame.Length <= FrameCodec.HeaderSize) return;

            int length = (frame[0] << 24) | (frame[1] << 16) | (frame[2] << 8) | frame[3];
            if (length <= 0 || length > frame.Length - FrameCodec.HeaderSize) return;

            var payload = new byte[length];
            Buffer.BlockCopy(frame, FrameCodec.HeaderSize, payload, 0, length);

            Api.Envelope request;
            try { request = Api.Envelope.Parser.ParseFrom(payload); }
            catch (Exception e) { Debug.LogWarning($"[MockServer] 解析失败: {e.Message}"); return; }

            Handle(request);
        }

        public void Tick(float now, Action<byte[]> deliver)
        {
            _now = now;
            for (int i = _outbox.Count - 1; i >= 0; i--)
            {
                if (_outbox[i].Due > now) continue;
                var frame = _outbox[i].Frame;
                _outbox.RemoveAt(i);
                deliver?.Invoke(frame);
            }
        }

        private void Handle(Api.Envelope request)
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
                    HandleReady(request);
                    break;
                case MessageIds.PlayCardsReq:
                    HandleDiscard(request);
                    break;
                case MessageIds.PassReq:
                    AdvanceSeat();
                    PushGameState(0.1f);
                    break;
                case MessageIds.HeartbeatReq:
                    Reply(MessageIds.HeartbeatResp, request.Seq, new Api.HeartbeatResp
                    {
                        ServerTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    });
                    break;
                case MessageIds.ReconnectReq:
                    HandleReconnect(request);
                    break;
                default:
                    Debug.Log($"[MockServer] 未处理命令: {request.Cmd}");
                    break;
            }
        }

        // ============================== 登录 / 大厅 ==============================

        private void HandleLogin(Api.Envelope request)
        {
            Api.WechatLoginRequest req;
            try { req = Api.WechatLoginRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.WechatLoginRequest(); }

            if (!string.IsNullOrEmpty(req.Nickname)) _nickname = req.Nickname;

            Reply(MessageIds.LoginResp, request.Seq, new Api.WechatLoginResponse
            {
                UserId = MockUserId,
                Username = _nickname,
                Token = "mock-token-23868232",
                RefreshToken = "mock-refresh-23868232",
                Created = false,
                NeedProfile = false,
            }, 0.3f);
        }

        private void HandleLobbyInfo(Api.Envelope request)
        {
            Reply(MessageIds.LobbyInfoResp, request.Seq, new Api.GetProfileResponse
            {
                UserId = MockUserId,
                Username = _nickname,
                Nickname = _nickname,
                AvatarUrl = string.Empty,
                NeedProfile = false,
            }, 0.2f);
        }

        // ============================== 房间 ==============================

        private void HandleCreateRoom(Api.Envelope request)
        {
            Api.CreateRoomRequest req;
            try { req = Api.CreateRoomRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.CreateRoomRequest(); }

            int baseScore = req.BaseScore;
            if (req.Rules != null && req.Rules.BaseScore > 0) baseScore = req.Rules.BaseScore;
            if (baseScore <= 0) baseScore = 1200;
            int rounds = req.Rounds > 0 ? req.Rounds : 8;

            StartRoom("10086", baseScore, rounds, "mock-match-10086", req.Latitude, req.Longitude);
            Reply(MessageIds.CreateRoomResp, request.Seq, new Api.CreateRoomResponse
            {
                RoomId = _room.RoomId,
                MatchId = "mock-match-10086",
            }, 0.1f);
            PushRoomState(0.4f);
            PushGameStart(0.6f);
            PushGameState(0.8f);
        }

        private void HandleJoinRoom(Api.Envelope request)
        {
            Api.JoinRoomRequest req;
            try { req = Api.JoinRoomRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.JoinRoomRequest(); }

            string roomId = string.IsNullOrEmpty(req.RoomId) ? "10086" : req.RoomId;
            StartRoom(roomId, 1200, 8, "mock-match-" + roomId, req.Latitude, req.Longitude);
            Reply(MessageIds.JoinRoomResp, request.Seq, new Api.JoinRoomResponse
            {
                RoomId = roomId,
                MatchId = "mock-match-" + roomId,
                GameMode = "classic",
                MaxPlayers = 3,
                Status = "playing",
                Rules = _room.Rules,
                Players = { _room.Players },
            }, 0.1f);
            PushRoomState(0.4f);
            PushGameStart(0.6f);
            PushGameState(0.8f);
        }

        private void HandleLeaveRoom(Api.Envelope request)
        {
            string roomId = _room?.RoomId ?? string.Empty;
            _room = null;
            _hand.Clear();
            _discards.Clear();
            Reply(MessageIds.LeaveRoomResp, request.Seq, new Api.DissolveRoomResponse
            {
                Dissolved = true,
                RoomId = roomId,
            }, 0.1f);
        }

        private void HandleReady(Api.Envelope request)
        {
            if (_room == null) return;

            Api.ReadyRequest req;
            try { req = Api.ReadyRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.ReadyRequest(); }

            foreach (var player in _room.Players)
            {
                if (player.Seat == SelfSeat) player.Ready = req.Ready;
            }
            PushRoomState(0.1f);
        }

        private void StartRoom(string roomId, int baseScore, int rounds, string matchId, double latitude = 0d, double longitude = 0d)
        {
            // 玩家未上报定位（0,0）时回落到演示坐标，保证距离弹窗有数据可展示。
            bool hasLocation = Math.Abs(latitude) > 0.000001d && Math.Abs(longitude) > 0.000001d;
            double selfLat = hasLocation ? latitude : LocationService.DemoLatitude;
            double selfLng = hasLocation ? longitude : LocationService.DemoLongitude;

            // 演示数据对齐示意图：牌友甲在北向约 50 公里处，牌友乙紧挨牌友甲（相距约 10 米）。
            double bot1Lat = selfLat + 0.45d;
            double bot1Lng = selfLng;
            double bot2Lat = bot1Lat;
            double bot2Lng = bot1Lng + 0.0001d;

            _room = new Api.RoomState
            {
                RoomId = roomId,
                OwnerId = MockUserId,
                GameMode = "classic",
                MaxPlayers = 3,
                BaseScore = baseScore,
                Rounds = rounds,
                Status = "playing",
                CurrentRound = 1,
                CompetitionId = string.Empty,
                Rules = new Api.GameRuleConfig
                {
                    BaseMode = Api.BaseMode.Add,
                    BaseScore = baseScore,
                    ScoreCap = 96,
                    QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault,
                    SelfDrawDouble = true,
                    DiscardPayAll = true,
                },
            };

            _room.Players.Add(new Api.RoomPlayer
            {
                UserId = MockUserId,
                Username = _nickname,
                Nickname = _nickname,
                Ready = true,
                Seat = SelfSeat,
                Latitude = selfLat,
                Longitude = selfLng,
            });

            string[] botNames = { "牌友甲", "牌友乙" };
            for (int i = 0; i < 2; i++)
            {
                _room.Players.Add(new Api.RoomPlayer
                {
                    UserId = (900000 + i).ToString(),
                    Username = botNames[i],
                    Nickname = botNames[i],
                    Ready = true,
                    Seat = i + 1,
                    Latitude = i == 0 ? bot1Lat : bot2Lat,
                    Longitude = i == 0 ? bot1Lng : bot2Lng,
                });
            }

            _currentSeat = SelfSeat;
            _hand.Clear();
            _discards.Clear();
            DealHand();
        }

        private void DealHand()
        {
            var deck = new List<Api.Card>(80);
            for (int rank = 1; rank <= 10; rank++)
            {
                for (int suit = 0; suit < 2; suit++)
                {
                    for (int copy = 0; copy < 4; copy++)
                    {
                        deck.Add(new Api.Card
                        {
                            Rank = rank,
                            Suit = suit == 1 ? Api.Suit.Upper : Api.Suit.Lower,
                        });
                    }
                }
            }

            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                var temp = deck[i];
                deck[i] = deck[j];
                deck[j] = temp;
            }

            for (int i = 0; i < 13 && i < deck.Count; i++)
                _hand.Add(deck[i]);
        }

        // ============================== 出牌 / 过牌 ==============================

        private void HandleDiscard(Api.Envelope request)
        {
            Api.DiscardRequest req;
            try { req = Api.DiscardRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.DiscardRequest(); }

            if (req.Card != null && RemoveFromHand(req.Card))
            {
                _discards.Add(new DiscardedCard { Seat = SelfSeat, Card = req.Card });
            }

            AdvanceSeat();
            PushGameState(0.15f);
        }

        private bool RemoveFromHand(Api.Card card)
        {
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].Rank == card.Rank && _hand[i].Suit == card.Suit)
                {
                    _hand.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        private void AdvanceSeat()
        {
            int count = _room?.Players.Count ?? 0;
            if (count <= 0)
            {
                _currentSeat = SelfSeat;
                return;
            }
            _currentSeat = (_currentSeat + 1) % count;
        }

        // ============================== 推送 ==============================

        private void PushRoomState(float delay)
        {
            if (_room != null) Push(MessageIds.RoomStatePush, _room, delay);
        }

        private void PushGameStart(float delay)
        {
            if (_room == null) return;

            var start = new Api.GameStartEvent
            {
                RoomId = _room.RoomId,
                GameMode = _room.GameMode,
                BaseScore = _room.BaseScore,
                Rounds = _room.Rounds,
                StartedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                Rules = _room.Rules,
                CurrentRound = _room.CurrentRound,
                RoundId = "mock-round-1",
            };
            start.Players.AddRange(_room.Players);
            for (int i = 0; i < start.Players.Count; i++) start.TotalDeltas.Add(0);
            Push(MessageIds.GameStartPush, start, delay);
        }

        private void PushGameState(float delay)
        {
            if (_room == null) return;

            var state = new Api.GameState
            {
                RoomId = _room.RoomId,
                Phase = "playing",
                CurrentSeat = _currentSeat,
                DealerSeat = SelfSeat,
                SelfSeat = SelfSeat,
                WallRemain = Math.Max(0, 80 - _hand.Count - _discards.Count),
                ClaimDeadlineMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 20000,
                ActionDeadlineAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600,
            };

            foreach (var player in _room.Players)
            {
                var playerState = new Api.GamePlayerState
                {
                    Seat = player.Seat,
                    UserId = player.UserId,
                    HandCount = 13,
                    IsDealer = player.Seat == SelfSeat,
                };

                foreach (var discard in _discards)
                {
                    if (discard.Seat != player.Seat) continue;
                    playerState.Discards.Add(discard.Card);
                    playerState.HandCount = Math.Max(0, playerState.HandCount - 1);
                }

                state.Players.Add(playerState);
            }

            foreach (var card in _hand) state.SelfHand.Add(card);
            Push(MessageIds.GameStatePush, state, delay);
        }

        private void HandleReconnect(Api.Envelope request)
        {
            bool inRoom = _room != null;
            Reply(MessageIds.ReconnectResp, request.Seq, new Api.ReconnectResp
            {
                Scene = inRoom ? "table" : "lobby",
                UserId = MockUserId,
                Nickname = _nickname,
                AvatarUrl = string.Empty,
                Gold = _gold,
                Diamond = _diamond,
                RoomId = _room?.RoomId ?? string.Empty,
                MatchId = inRoom ? "mock-match-" + _room.RoomId : string.Empty,
            }, 0.1f);

            if (inRoom)
            {
                PushRoomState(0.4f);
                PushGameStart(0.6f);
                PushGameState(0.8f);
            }
        }

        private void Push(uint cmd, IMessage body, float delay)
        {
            Enqueue(cmd, 0, body, delay, 0, null);
        }

        private void Reply(uint cmd, uint seq, IMessage body, float delay = 0f, int code = 0, string msg = null)
        {
            Enqueue(cmd, seq, body, delay, code, msg);
        }

        private void Enqueue(uint cmd, uint seq, IMessage body, float delay, int code, string msg)
        {
            var envelope = new Api.Envelope { Cmd = cmd, Seq = seq, Code = code, Msg = msg ?? string.Empty };
            if (body != null) envelope.Body = body.ToByteString();
            _outbox.Add(new PendingFrame
            {
                Due = _now + delay,
                Frame = FrameCodec.Pack(envelope.ToByteArray()),
            });
        }
    }
}
