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

        private sealed class ScheduledAction
        {
            public float Due;
            public Action Action;
        }

        private const int SelfSeat = 0;
        private const string MockUserId = "23868232";

        private readonly List<PendingFrame> _outbox = new List<PendingFrame>();
        private readonly System.Random _random = new System.Random(20261203);
        private readonly Dictionary<int, List<Api.Card>> _hands = new Dictionary<int, List<Api.Card>>();
        private readonly List<DiscardedCard> _discards = new List<DiscardedCard>();
        private readonly List<ScheduledAction> _scheduled = new List<ScheduledAction>();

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

            // 先执行到期的模拟动作（如机器人出牌），再投递到期的消息帧
            for (int i = _scheduled.Count - 1; i >= 0; i--)
            {
                if (_scheduled[i].Due > now) continue;
                var action = _scheduled[i].Action;
                _scheduled.RemoveAt(i);
                action?.Invoke();
            }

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
                    HandlePass();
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

            var rules = req.Rules ?? new Api.GameRuleConfig();
            if (rules.BaseScore <= 0) rules.BaseScore = req.BaseScore > 0 ? req.BaseScore : 1200;
            if (rules.MaxPlayers <= 0) rules.MaxPlayers = 3;
            if (rules.BaseMode == Api.BaseMode.Unspecified) rules.BaseMode = Api.BaseMode.Add;
            if (rules.ScoreCap <= 0) rules.ScoreCap = 96;
            if (rules.QiaLuanMode == Api.QiaLuanMode.QiaLuanUnspecified) rules.QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault;

            int rounds = req.Rounds > 0 ? req.Rounds : 3;
            string competitionId = req.CompetitionId ?? string.Empty;

            StartRoom("10086", rules, rounds, competitionId);
            Reply(MessageIds.CreateRoomResp, request.Seq, new Api.CreateRoomResponse
            {
                RoomId = _room.RoomId,
                MatchId = "mock-match-10086",
                GameMode = _room.GameMode,
                MaxPlayers = _room.MaxPlayers,
                Status = _room.Status,
                Rules = _room.Rules,
                CompetitionId = competitionId,
            }, 0.1f);

            // 创建后只同步房间状态（等待准备），不自动开局；开局由 ReadyRequest 触发
            PushRoomState(0.3f);
        }

        private void HandleJoinRoom(Api.Envelope request)
        {
            Api.JoinRoomRequest req;
            try { req = Api.JoinRoomRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.JoinRoomRequest(); }

            string roomId = string.IsNullOrEmpty(req.RoomId) ? "10086" : req.RoomId;
            if (_room == null || _room.RoomId != roomId)
            {
                var rules = new Api.GameRuleConfig
                {
                    BaseMode = Api.BaseMode.Add,
                    BaseScore = 1200,
                    ScoreCap = 96,
                    QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault,
                    SelfDrawDouble = true,
                    DiscardPayAll = true,
                    MaxPlayers = 3,
                };
                StartRoom(roomId, rules, 8, string.Empty);
            }

            Reply(MessageIds.JoinRoomResp, request.Seq, new Api.JoinRoomResponse
            {
                RoomId = _room.RoomId,
                MatchId = "mock-match-" + _room.RoomId,
                GameMode = _room.GameMode,
                MaxPlayers = _room.MaxPlayers,
                Status = _room.Status,
                Rules = _room.Rules,
                CompetitionId = _room.CompetitionId,
            }, 0.1f);

            // JoinRoomResponse 只带房间基础信息，玩家列表由随后的 RoomState 全量推送补齐
            PushRoomState(0.2f);
        }

        private void HandleLeaveRoom(Api.Envelope request)
        {
            string roomId = _room?.RoomId ?? string.Empty;
            _room = null;
            _hands.Clear();
            _discards.Clear();
            _scheduled.Clear();
            Reply(MessageIds.LeaveRoomResp, request.Seq, new Api.DissolveRoomResponse
            {
                Dissolved = true,
                RoomId = roomId,
            }, 0.1f);
        }

        private void HandleReady(Api.Envelope request)
        {
            if (_room == null || _room.Status == "playing") return;

            Api.ReadyRequest req;
            try { req = Api.ReadyRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.ReadyRequest(); }

            foreach (var player in _room.Players)
            {
                if (player.Seat == SelfSeat) player.Ready = req.Ready;
            }
            PushRoomState(0.1f);

            // 所有在线玩家准备后稍作延迟，再推 GameStartEvent 开局；延迟期间客户端只显示「已准备」
            if (req.Ready && AllPlayersReady())
                Schedule(0.6f, StartGame);
        }

        private bool AllPlayersReady()
        {
            if (_room == null || _room.Players.Count == 0) return false;
            foreach (var player in _room.Players)
            {
                if (!player.Ready) return false;
            }
            return true;
        }

        private void StartRoom(string roomId, Api.GameRuleConfig rules, int rounds, string competitionId)
        {
            _room = new Api.RoomState
            {
                RoomId = roomId,
                OwnerId = MockUserId,
                GameMode = "classic",
                MaxPlayers = rules.MaxPlayers > 0 ? rules.MaxPlayers : 3,
                BaseScore = rules.BaseScore,
                Rounds = rounds,
                Status = "waiting",
                CurrentRound = 0,
                CompetitionId = competitionId ?? string.Empty,
                Rules = rules,
            };

            // 只加入房主本人，不再自动补机器人；其他座位等待玩家自行加入
            _room.Players.Add(new Api.RoomPlayer
            {
                UserId = MockUserId,
                Username = _nickname,
                Nickname = _nickname,
                Ready = false,
                Seat = SelfSeat,
            });

            _currentSeat = SelfSeat;
            _hands.Clear();
            _discards.Clear();
            _scheduled.Clear();
        }

        /// <summary>所有玩家准备后开始一局：发牌、推 GameStartEvent 与首帧 GameState。</summary>
        private void StartGame()
        {
            if (_room == null || _room.Status == "playing") return;

            bool nextRound = _room.Status == "between_rounds";
            _room.Status = "playing";
            _room.CurrentRound = nextRound ? _room.CurrentRound + 1 : Math.Max(1, _room.CurrentRound);
            _currentSeat = SelfSeat;
            _discards.Clear();
            DealHands();

            // 先推 GameStartEvent，客户端收到后才进入行牌阶段并发牌；随后推首帧 GameState
            PushGameStart(0.1f);
            PushGameState(0.15f);
            // 庄家（自己）先出牌，等待玩家操作后再由 AdvanceTurn 安排机器人行动
        }

        private void DealHands()
        {
            _hands.Clear();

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

            foreach (var player in _room.Players)
            {
                var hand = HandOf(player.Seat);
                for (int i = 0; i < 13 && deck.Count > 0; i++)
                {
                    hand.Add(deck[0]);
                    deck.RemoveAt(0);
                }
            }
        }

        private List<Api.Card> HandOf(int seat)
        {
            if (_hands.TryGetValue(seat, out var hand)) return hand;
            hand = new List<Api.Card>();
            _hands[seat] = hand;
            return hand;
        }

        private void Schedule(float delay, Action action)
        {
            _scheduled.Add(new ScheduledAction { Due = _now + delay, Action = action });
        }

        /// <summary>轮到其他座位时安排一次自动出牌；轮到自己则停下等待玩家操作。</summary>
        private void ScheduleNextTurn(float delay)
        {
            if (_room == null || _currentSeat == SelfSeat) return;

            int seat = _currentSeat;
            int round = _room.CurrentRound;
            Schedule(delay, () =>
            {
                // 捕捉回合/座位，避免玩家抢在定时器前出牌后旧动作重复触发
                if (_room == null || _room.Status != "playing") return;
                if (_room.CurrentRound != round || _currentSeat != seat) return;

                var hand = HandOf(seat);
                if (hand.Count > 0)
                {
                    var card = hand[0];
                    hand.RemoveAt(0);
                    _discards.Add(new DiscardedCard { Seat = seat, Card = card });
                }

                AdvanceTurn();
            });
        }

        private void AdvanceTurn()
        {
            if (_room == null) return;

            if (AllHandsEmpty())
            {
                EndRound();
                return;
            }

            int count = _room.Players.Count;
            if (count <= 0)
            {
                _currentSeat = SelfSeat;
                return;
            }

            _currentSeat = (_currentSeat + 1) % count;
            PushGameState(0.15f);
            ScheduleNextTurn(1.1f);
        }

        private bool AllHandsEmpty()
        {
            if (_hands.Count == 0) return false;
            foreach (var hand in _hands.Values)
            {
                if (hand.Count > 0) return false;
            }
            return true;
        }

        private void EndRound()
        {
            if (_room == null) return;

            _room.Status = "between_rounds";
            foreach (var player in _room.Players)
            {
                if (player.Seat == SelfSeat) player.Ready = false;
            }

            PushRoomState(0.1f);
            PushGameState(0.1f, "finished");
        }

        // ============================== 出牌 / 过牌 ==============================

        private void HandleDiscard(Api.Envelope request)
        {
            if (_room == null || _room.Status != "playing") return;

            // 只有轮到自己时才能出牌；无效出牌回一帧状态，客户端据此恢复手牌显示
            if (_currentSeat != SelfSeat)
            {
                PushGameState(0.1f);
                return;
            }

            Api.DiscardRequest req;
            try { req = Api.DiscardRequest.Parser.ParseFrom(request.Body); }
            catch { req = new Api.DiscardRequest(); }

            if (req.Card != null && RemoveFromHand(SelfSeat, req.Card))
            {
                _discards.Add(new DiscardedCard { Seat = SelfSeat, Card = req.Card });
            }

            AdvanceTurn();
        }

        private void HandlePass()
        {
            if (_room == null || _room.Status != "playing") return;
            if (_currentSeat != SelfSeat) return;

            AdvanceTurn();
        }

        private bool RemoveFromHand(int seat, Api.Card card)
        {
            var hand = HandOf(seat);
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].Rank == card.Rank && hand[i].Suit == card.Suit)
                {
                    hand.RemoveAt(i);
                    return true;
                }
            }
            return false;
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

        private void PushGameState(float delay, string phase = "playing")
        {
            if (_room == null) return;

            var state = new Api.GameState
            {
                RoomId = _room.RoomId,
                Phase = phase,
                CurrentSeat = _currentSeat,
                DealerSeat = SelfSeat,
                SelfSeat = SelfSeat,
                WallRemain = Math.Max(0, 80 - TotalHandCount() - _discards.Count),
                ClaimDeadlineMs = phase == "playing"
                    ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 20000
                    : 0,
                ActionDeadlineAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600,
            };

            foreach (var player in _room.Players)
            {
                var playerState = new Api.GamePlayerState
                {
                    Seat = player.Seat,
                    UserId = player.UserId,
                    HandCount = HandOf(player.Seat).Count,
                    IsDealer = player.Seat == SelfSeat,
                };

                foreach (var discard in _discards)
                {
                    if (discard.Seat != player.Seat) continue;
                    playerState.Discards.Add(discard.Card);
                }

                state.Players.Add(playerState);
            }

            foreach (var card in HandOf(SelfSeat)) state.SelfHand.Add(card);
            Push(MessageIds.GameStatePush, state, delay);
        }

        private int TotalHandCount()
        {
            int total = 0;
            foreach (var hand in _hands.Values) total += hand.Count;
            return total;
        }

        private void HandleReconnect(Api.Envelope request)
        {
            bool inRoom = _room != null;
            bool playing = inRoom && _room.Status == "playing";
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
                if (playing)
                {
                    PushGameStart(0.6f);
                    PushGameState(0.8f);
                }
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
