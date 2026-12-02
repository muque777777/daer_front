using System;
using System.Collections.Generic;
using ChangPai.Game;
using ChangPai.Proto;
using Google.Protobuf;
using UnityEngine;

namespace ChangPai.Net
{
    /// <summary>
    /// 本地模拟服务端：没有真实后端时也能跑通登录、大厅、房间、发牌、心跳、重连。
    /// 真实后端就绪后把 NetworkManager 的 Use Mock Server 关掉即可。
    /// </summary>
    public sealed class MockServer
    {
        private struct PendingFrame
        {
            public float Due;
            public byte[] Frame;
        }

        private readonly List<PendingFrame> _outbox = new List<PendingFrame>();
        private readonly System.Random _random = new System.Random(20261127);
        private PlayerInfo _player;
        private RoomState _room;
        private float _now;

        public void Receive(byte[] frame, float now)
        {
            _now = now;
            if (frame == null || frame.Length <= FrameCodec.HeaderSize) return;

            int length = (frame[0] << 24) | (frame[1] << 16) | (frame[2] << 8) | frame[3];
            if (length <= 0 || length > frame.Length - FrameCodec.HeaderSize) return;

            var payload = new byte[length];
            Buffer.BlockCopy(frame, FrameCodec.HeaderSize, payload, 0, length);

            Envelope request;
            try { request = Envelope.Parser.ParseFrom(payload); }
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

        private void Handle(Envelope request)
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
                    _room = null;
                    Reply(request.Cmd + 1, request.Seq, new LeaveRoomResp { Result = 0, Message = "已退出房间" });
                    break;
                case MessageIds.ReadyReq:
                    if (_room != null)
                    {
                        foreach (var seat in _room.Seats)
                            if (seat.Seat == 0) seat.Ready = request.Body.Length > 0 && ReadyReq.Parser.ParseFrom(request.Body).Ready;
                        PushRoomState(0.1f);
                    }
                    break;
                case MessageIds.PlayCardsReq:
                    HandlePlayCards(request);
                    break;
                case MessageIds.PassReq:
                    if (_room != null)
                    {
                        _room.CurrentSeat = (_room.CurrentSeat + 1) % 4;
                        PushRoomState(0.2f);
                    }
                    break;
                case MessageIds.ChatReq:
                    if (_room != null)
                        Push(MessageIds.ChatPush, new ChatPush { PlayerId = _player?.PlayerId ?? 0, Nickname = _player?.Nickname ?? "我", Content = ChatReq.Parser.ParseFrom(request.Body).Content }, 0.1f);
                    break;
                case MessageIds.HeartbeatReq:
                    Reply(MessageIds.HeartbeatResp, request.Seq, new HeartbeatResp
                    {
                        ServerTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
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

        private void HandleLogin(Envelope request)
        {
            var req = LoginReq.Parser.ParseFrom(request.Body);
            _player = new PlayerInfo
            {
                PlayerId = 23868232,
                Nickname = string.IsNullOrEmpty(req.Account) ? "游客23868232" : req.Account,
                Level = 1,
                Star = 1,
                Gold = 11100,
                Diamond = 18,
                WinCount = 0,
                LoseCount = 0,
            };
            Reply(MessageIds.LoginResp, request.Seq, new LoginResp
            {
                Token = "mock-token-23868232",
                PlayerId = _player.PlayerId,
                Player = _player,
            }, 0.3f);
        }

        private void HandleLobbyInfo(Envelope request)
        {
            var resp = new LobbyInfoResp
            {
                Player = _player ?? new PlayerInfo { PlayerId = 23868232, Nickname = "游客23868232", Level = 1, Star = 1, Gold = 11100, Diamond = 18 },
                Notice = "长牌小游戏 Demo：本客户端使用本地模拟服务端，接入真实后端请关闭 Use Mock Server。",
                Marquee = "恭喜 玩家*** 在常德跑胡子中级场胡牌 +6000 豆",
                Version = "1.0.0",
            };
            resp.HotRooms.Add(new RoomInfo { RoomId = 10001, Title = "初级场", BaseScore = 200, PlayerCount = 2, MaxPlayer = 4, Status = 0 });
            resp.HotRooms.Add(new RoomInfo { RoomId = 10002, Title = "中级场", BaseScore = 1200, PlayerCount = 3, MaxPlayer = 4, Status = 0 });
            resp.HotRooms.Add(new RoomInfo { RoomId = 10003, Title = "高级场", BaseScore = 5000, PlayerCount = 1, MaxPlayer = 4, Status = 0 });
            Reply(MessageIds.LobbyInfoResp, request.Seq, resp, 0.2f);
        }

        private void HandleCreateRoom(Envelope request)
        {
            var req = CreateRoomReq.Parser.ParseFrom(request.Body);
            _room = BuildRoom(10086, Mathf.Max(200, req.BaseScore), Mathf.Max(1, req.Rounds));
            Reply(MessageIds.CreateRoomResp, request.Seq, new CreateRoomResp { Result = 0, Message = "创建成功", Room = _room }, 0.2f);
            Push(MessageIds.GameStartPush, new GameStartPush { Room = _room }, 1.2f);
        }

        private void HandleJoinRoom(Envelope request)
        {
            var req = JoinRoomReq.Parser.ParseFrom(request.Body);
            _room = BuildRoom(req.RoomId == 0 ? 10086 : req.RoomId, 1200, 8);
            Reply(MessageIds.JoinRoomResp, request.Seq, new JoinRoomResp { Result = 0, Message = "加入成功", Room = _room }, 0.2f);
            Push(MessageIds.GameStartPush, new GameStartPush { Room = _room }, 1.2f);
        }

        private void HandlePlayCards(Envelope request)
        {
            var req = PlayCardsReq.Parser.ParseFrom(request.Body);
            if (req.CardIds.Count == 0)
            {
                Reply(MessageIds.PlayCardsResp, request.Seq,
                    new PlayCardsResp { Result = 1, Message = "请先选择要出的牌", Room = _room }, 0.1f);
                return;
            }

            if (_room != null)
            {
                var played = new HashSet<int>(req.CardIds);
                for (int i = _room.MyCards.Count - 1; i >= 0; i--)
                {
                    if (!played.Contains(_room.MyCards[i].Id)) continue;
                    _room.TableCards.Add(_room.MyCards[i].Id);
                    _room.MyCards.RemoveAt(i);
                }
                _room.CurrentSeat = 1;
            }

            Reply(MessageIds.PlayCardsResp, request.Seq,
                new PlayCardsResp { Result = 0, Message = "出牌成功", Room = _room }, 0.15f);
            PushRoomState(1.5f);
        }

        private void HandleReconnect(Envelope request)
        {
            bool inRoom = _room != null;
            Reply(MessageIds.ReconnectResp, request.Seq, new ReconnectResp
            {
                Result = 0,
                Message = "重连成功",
                Scene = inRoom ? "table" : "lobby",
                Player = _player,
                Room = _room,
            }, 0.1f);
        }

        private RoomState BuildRoom(long roomId, int baseScore, int rounds)
        {
            var room = new RoomState
            {
                RoomId = roomId,
                BaseScore = baseScore,
                RoundIndex = 1,
                TotalRounds = rounds,
                State = 2,
                CurrentSeat = 0,
                CountdownMs = 20000,
                Pot = baseScore * 5,
            };

            var me = new SeatInfo
            {
                Seat = 0,
                PlayerId = _player?.PlayerId ?? 23868232,
                Nickname = _player?.Nickname ?? "游客23868232",
                Gold = _player?.Gold ?? 11100,
                Score = 0,
                Ready = true,
                Online = true,
                CardCount = 13,
            };
            room.Seats.Add(me);

            string[] botNames = { "牌友甲", "牌友乙", "牌友丙" };
            for (int i = 0; i < 3; i++)
            {
                room.Seats.Add(new SeatInfo
                {
                    Seat = i + 1,
                    PlayerId = 900000 + i,
                    Nickname = botNames[i],
                    Gold = 19800 + i * 30000,
                    Score = 0,
                    Ready = true,
                    Online = true,
                    CardCount = 13,
                });
            }

            var deck = ChangPaiCard.CreateDeck();
            ChangPaiCard.Shuffle(deck, _random);
            for (int i = 0; i < 13 && i < deck.Count; i++)
                room.MyCards.Add(deck[i]);
            return room;
        }

        private void PushRoomState(float delay)
        {
            if (_room != null)
                Push(MessageIds.RoomStatePush, new RoomStatePush { Room = _room }, delay);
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
            var envelope = new Envelope { Cmd = cmd, Seq = seq, Code = code, Msg = msg ?? string.Empty };
            if (body != null) envelope.Body = body.ToByteString();
            _outbox.Add(new PendingFrame
            {
                Due = _now + delay,
                Frame = FrameCodec.Pack(envelope.ToByteArray()),
            });
        }
    }
}
