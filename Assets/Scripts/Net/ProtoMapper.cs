using System;
using System.Collections.Generic;
using ChangPai.Proto;

namespace ChangPai.Net
{
    /// <summary>
    /// Daer.Api（最新 proto 生成对象）与界面视图模型（ChangPai.Proto 普通类）之间的转换。
    /// 网络收发只使用 Daer.Api 类型，界面层继续使用原有字段名的视图模型。
    /// </summary>
    public static class ProtoMapper
    {
        private static int s_nextCardId = 100000;

        /// <summary>协议里的 user_id 是字符串；这里稳定地映射成界面使用的 long。</summary>
        public static long ParseUserId(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return 0;
            if (long.TryParse(userId, out var value)) return value;

            // 非数字 ID（如 Nakama UUID）用稳定哈希，保证同一用户每次一致。
            unchecked
            {
                long hash = 1469598103934665603L;
                foreach (char c in userId)
                {
                    hash ^= c;
                    hash *= 1099511628211L;
                }
                return hash & 0x7FFFFFFFFFFFFFFFL;
            }
        }

        public static int ParseRoomId(string roomId)
        {
            return int.TryParse(roomId, out var value) ? value : 0;
        }

        private static int SuitToDomain(Daer.Api.Suit suit)
        {
            return suit == Daer.Api.Suit.Upper ? 1 : 0;
        }

        public static Daer.Api.Suit SuitToProto(int suit)
        {
            return suit == 1 ? Daer.Api.Suit.Upper : Daer.Api.Suit.Lower;
        }

        private static int NextCardId() => ++s_nextCardId;

        /// <summary>把牌面映射成标准 80 张牌里的一个确定性 Id，供牌河按 Id 取牌面。</summary>
        public static int FaceDeckId(int rank, int suit, int copy)
        {
            if (rank < 1 || rank > 10) return 0;
            int c = suit == 1 ? 1 : 0;
            int k = ((copy % 4) + 4) % 4;
            return (rank - 1) * 8 + c * 4 + k + 1;
        }

        private static int StatusToState(string status)
        {
            switch (status)
            {
                case "waiting": return 1;
                case "playing": return 2;
                case "between_rounds": return 3;
                case "dissolved": return 4;
                default: return 1;
            }
        }

        private static long ResolveGold(long playerId, int seat)
        {
            if (PlayerData.Info != null && PlayerData.Info.PlayerId == playerId)
                return PlayerData.Info.Gold;
            return 19800 + seat * 30000;
        }

        private static string ResolveNickname(string nickname, string username)
        {
            if (!string.IsNullOrEmpty(nickname)) return nickname;
            if (!string.IsNullOrEmpty(username)) return username;
            return "玩家";
        }

        public static PlayerInfo ToPlayer(Daer.Api.GetProfileResponse profile, PlayerInfo fallback = null)
        {
            var info = fallback ?? new PlayerInfo();
            info.PlayerId = ParseUserId(profile.UserId);
            info.Nickname = ResolveNickname(profile.Nickname, profile.Username);
            if (info.Gold <= 0) info.Gold = 11100;
            if (info.Diamond <= 0) info.Diamond = 18;
            if (info.Level <= 0) info.Level = 1;
            return info;
        }

        public static PlayerInfo ToPlayer(Daer.Api.WechatLoginResponse login, string nickname, PlayerInfo fallback = null)
        {
            var info = fallback ?? new PlayerInfo();
            info.PlayerId = ParseUserId(login.UserId);
            info.Nickname = string.IsNullOrEmpty(nickname)
                ? ResolveNickname(null, login.Username)
                : nickname;
            if (info.Gold <= 0) info.Gold = 11100;
            if (info.Diamond <= 0) info.Diamond = 18;
            if (info.Level <= 0) info.Level = 1;
            return info;
        }

        /// <summary>把 Daer.Api.RoomState 更新到视图模型（保留手牌/牌河等本端数据）。</summary>
        public static RoomState ToDomainRoom(Daer.Api.RoomState src, RoomState target)
        {
            target ??= new RoomState();

            target.RoomId = ParseRoomId(src.RoomId);
            target.BaseScore = src.BaseScore;
            target.RoundIndex = Math.Max(1, src.CurrentRound);
            target.TotalRounds = Math.Max(1, src.Rounds);
            target.State = StatusToState(src.Status);
            if (target.CountdownMs <= 0) target.CountdownMs = 20000;
            if (target.Pot <= 0) target.Pot = (long)src.BaseScore * 5;

            ApplyPlayers(src.Players, target);
            return target;
        }

        /// <summary>把 Daer.Api.JoinRoomResponse 更新到视图模型（含每个玩家的经纬度）。</summary>
        public static RoomState ToDomainRoom(Daer.Api.JoinRoomResponse src, RoomState target)
        {
            target ??= new RoomState();

            target.RoomId = ParseRoomId(src.RoomId);
            if (src.Rules != null && src.Rules.BaseScore > 0) target.BaseScore = src.Rules.BaseScore;
            target.RoundIndex = Math.Max(1, target.RoundIndex);
            target.TotalRounds = Math.Max(1, target.TotalRounds);
            target.State = StatusToState(src.Status);
            if (target.CountdownMs <= 0) target.CountdownMs = 20000;
            if (target.Pot <= 0) target.Pot = (long)target.BaseScore * 5;

            ApplyPlayers(src.Players, target);
            return target;
        }

        /// <summary>把 Daer.Api.GameStartEvent 更新到视图模型。</summary>
        public static RoomState ToDomainRoom(Daer.Api.GameStartEvent src, RoomState target)
        {
            target ??= new RoomState();

            target.RoomId = ParseRoomId(src.RoomId);
            target.BaseScore = src.BaseScore;
            target.RoundIndex = Math.Max(1, src.CurrentRound);
            target.TotalRounds = Math.Max(1, src.Rounds);
            target.State = 2;
            if (target.CountdownMs <= 0) target.CountdownMs = 20000;
            if (target.Pot <= 0) target.Pot = (long)src.BaseScore * 5;

            ApplyPlayers(src.Players, target);
            return target;
        }

        private static void ApplyPlayers(IEnumerable<Daer.Api.RoomPlayer> players, RoomState target)
        {
            var previous = new Dictionary<int, SeatInfo>();
            foreach (var seat in target.Seats) previous[seat.Seat] = seat;

            target.Seats.Clear();
            foreach (var player in players)
            {
                var seat = new SeatInfo
                {
                    Seat = player.Seat,
                    PlayerId = ParseUserId(player.UserId),
                    Nickname = ResolveNickname(player.Nickname, player.Username),
                    Ready = player.Ready,
                    Online = true,
                    Gold = ResolveGold(ParseUserId(player.UserId), player.Seat),
                    Latitude = player.Latitude,
                    Longitude = player.Longitude,
                };
                if (previous.TryGetValue(player.Seat, out var old))
                {
                    seat.CardCount = old.CardCount;
                    seat.Score = old.Score;
                }
                target.Seats.Add(seat);
            }
        }

        /// <summary>把 Daer.Api.GameState 更新到视图模型：手牌、桌面牌、当前座位、剩余张数。</summary>
        public static RoomState ApplyGameState(Daer.Api.GameState src, RoomState target)
        {
            target ??= new RoomState();

            target.RoomId = ParseRoomId(src.RoomId);
            target.CurrentSeat = src.CurrentSeat;
            target.State = src.Phase == "finished" ? 3 : 2;
            target.CountdownMs = src.ClaimDeadlineMs > 0
                ? Math.Max(0, (int)(src.ClaimDeadlineMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                : 20000;

            foreach (var player in src.Players)
            {
                var seat = target.Seats.Find(s => s.Seat == player.Seat);
                if (seat == null)
                {
                    seat = new SeatInfo { Seat = player.Seat, Online = true, Nickname = "玩家" };
                    target.Seats.Add(seat);
                }
                seat.CardCount = player.HandCount;
            }

            ApplyHand(src.SelfHand, target);
            ApplyTableCards(src, target);
            return target;
        }

        private static void ApplyHand(IEnumerable<Daer.Api.Card> cards, RoomState target)
        {
            var unused = new List<CardInfo>(target.MyCards);
            var result = new List<CardInfo>();

            foreach (var card in cards)
            {
                int rank = card.Rank;
                int suit = SuitToDomain(card.Suit);

                int index = unused.FindIndex(c => c.Rank == rank && c.Suit == suit);
                if (index >= 0)
                {
                    result.Add(unused[index]);
                    unused.RemoveAt(index);
                }
                else
                {
                    result.Add(new CardInfo { Id = NextCardId(), Rank = rank, Suit = suit });
                }
            }

            target.MyCards.Clear();
            target.MyCards.AddRange(result);
        }

        private static void ApplyTableCards(Daer.Api.GameState src, RoomState target)
        {
            target.TableCards.Clear();
            var seatMap = target.GetPlayedSeatMap();
            seatMap?.Clear();

            var copies = new Dictionary<int, int>();
            foreach (var player in src.Players)
            {
                foreach (var card in player.Discards)
                {
                    int faceKey = ((int)card.Suit * 16) + card.Rank;
                    copies.TryGetValue(faceKey, out int copy);
                    copies[faceKey] = copy + 1;

                    int id = FaceDeckId(card.Rank, SuitToDomain(card.Suit), copy);
                    if (id <= 0) continue;

                    target.TableCards.Add(id);
                    if (seatMap != null) seatMap[id] = player.Seat;
                }
            }
        }

        /// <summary>transport.proto 的 ReconnectResp -> 界面视图模型。</summary>
        public static ReconnectResp ToDomainReconnect(Daer.Api.ReconnectResp src)
        {
            var player = new PlayerInfo
            {
                PlayerId = ParseUserId(src.UserId),
                Nickname = string.IsNullOrEmpty(src.Nickname) ? "玩家" : src.Nickname,
                Level = 1,
                Star = 1,
                Gold = src.Gold > 0 ? src.Gold : 11100,
                Diamond = src.Diamond > 0 ? src.Diamond : 18,
            };

            RoomState room = null;
            if (!string.IsNullOrEmpty(src.RoomId))
            {
                room = new RoomState
                {
                    RoomId = ParseRoomId(src.RoomId),
                    BaseScore = 0,
                    RoundIndex = 1,
                    TotalRounds = 1,
                    State = 2,
                    CurrentSeat = 0,
                    CountdownMs = 20000,
                };
                room.Seats.Add(new SeatInfo
                {
                    Seat = 0,
                    PlayerId = player.PlayerId,
                    Nickname = player.Nickname,
                    Gold = player.Gold,
                    Ready = true,
                    Online = true,
                });
            }

            return new ReconnectResp
            {
                Result = 0,
                Message = string.Empty,
                Scene = string.IsNullOrEmpty(src.Scene) ? (room != null ? "table" : "lobby") : src.Scene,
                Player = player,
                Room = room,
            };
        }
    }
}
