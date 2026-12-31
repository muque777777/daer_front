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

        private static CardInfo ToDomainCard(Daer.Api.Card card)
        {
            if (card == null) return null;
            return new CardInfo { Id = NextCardId(), Rank = card.Rank, Suit = SuitToDomain(card.Suit) };
        }

        /// <summary>规则摘要，供牌桌规则弹窗展示；内容全部来自服务端下发的 GameRuleConfig，与 H5 一致。</summary>
        public static string BuildRulesText(Daer.Api.GameRuleConfig rules)
        {
            if (rules == null) return "默认规则";

            string baseMode = rules.BaseMode == Daer.Api.BaseMode.Plain ? "不加底" : "加底";
            var lines = new System.Collections.Generic.List<string>
            {
                $"底分 {rules.BaseScore}（{baseMode}）",
                $"封顶 {rules.ScoreCap}",
                $"恰乱 {QiaLuanLabel(rules.QiaLuanMode)}",
            };

            if (rules.SelfDrawDouble) lines.Add("自摸翻倍");
            if (rules.DiscardPayAll) lines.Add("放炮包赔");

            if (rules.SpecialPlays != null && rules.SpecialPlays.Count > 0)
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var play in rules.SpecialPlays)
                {
                    string name = SpecialPlayLabel(play);
                    if (!string.IsNullOrEmpty(name)) names.Add(name);
                }
                if (names.Count > 0) lines.Add("特殊：" + string.Join("、", names));
            }

            return string.Join("\n", lines);
        }

        private static string QiaLuanLabel(Daer.Api.QiaLuanMode mode)
        {
            switch (mode)
            {
                case Daer.Api.QiaLuanMode.QiaLuan56: return "恰5/乱6";
                case Daer.Api.QiaLuanMode.QiaLuan88: return "恰8/乱8";
                case Daer.Api.QiaLuanMode.QiaLuan810: return "恰8/乱10";
                default: return "恰2/乱2";
            }
        }

        private static string SpecialPlayLabel(Daer.Api.SpecialPlay play)
        {
            switch (play)
            {
                case Daer.Api.SpecialPlay.SpecialThreeLongFourKan: return "三龙四坎";
                case Daer.Api.SpecialPlay.SpecialGui: return "归";
                case Daer.Api.SpecialPlay.SpecialThreeZhaoWin: return "三招胡";
                case Daer.Api.SpecialPlay.SpecialCircle: return "圈";
                case Daer.Api.SpecialPlay.SpecialAirFly: return "飞天";
                case Daer.Api.SpecialPlay.SpecialBlackOpening: return "黑开";
                case Daer.Api.SpecialPlay.SpecialKunFourFan: return "昆四番";
                case Daer.Api.SpecialPlay.SpecialRedBottom: return "红底";
                case Daer.Api.SpecialPlay.SpecialHallBottomGui: return "堂底归";
                case Daer.Api.SpecialPlay.SpecialQrCode: return "二维码";
                case Daer.Api.SpecialPlay.SpecialBloodBattle: return "血战";
                default: return string.Empty;
            }
        }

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
            info.AvatarUrl = !string.IsNullOrEmpty(profile.AvatarUrl)
                ? profile.AvatarUrl
                : (fallback != null ? fallback.AvatarUrl : string.Empty);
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
            target.OwnerId = src.OwnerId ?? string.Empty;
            target.CompetitionId = src.CompetitionId ?? string.Empty;
            target.BaseScore = src.BaseScore;
            target.RoundIndex = Math.Max(1, src.CurrentRound);
            target.TotalRounds = Math.Max(1, src.Rounds);
            target.State = StatusToState(src.Status);
            if (target.CountdownMs <= 0) target.CountdownMs = 20000;
            if (target.Pot <= 0) target.Pot = (long)src.BaseScore * 5;
            target.RulesText = BuildRulesText(src.Rules);
            target.VoteCooldownUntilMs = src.VoteCooldownUntilMs;
            target.DissolveVote = null;
            target.KickVote = null;
            target.Matchmaking = src.Matchmaking;
            target.Training = src.Training;
            target.WaitDeadlineMs = src.WaitDeadlineMs;
            if (src.DissolveVote != null)
            {
                var vote = new DissolveVoteInfo { InitiatorSeat = src.DissolveVote.InitiatorSeat };
                vote.AgreeSeats.AddRange(src.DissolveVote.AgreeSeats);
                vote.PendingSeats.AddRange(src.DissolveVote.PendingSeats);
                target.DissolveVote = vote;
            }
            if (src.KickVote != null)
            {
                var kick = new KickVoteInfo
                {
                    InitiatorSeat = src.KickVote.InitiatorSeat,
                    TargetSeat = src.KickVote.TargetSeat,
                    TargetUserId = src.KickVote.TargetUserId ?? string.Empty,
                };
                kick.AgreeSeats.AddRange(src.KickVote.AgreeSeats);
                kick.PendingSeats.AddRange(src.KickVote.PendingSeats);
                target.KickVote = kick;
            }

            ApplyPlayers(src.Players, target);
            ApplyLocations(src, target);
            for (int i = 0; i < src.TotalDeltas.Count && i < target.Seats.Count; i++)
            {
                var seat = target.Seats.Find(s => s.Seat == i);
                if (seat != null) seat.Score = src.TotalDeltas[i];
            }
            return target;
        }

        /// <summary>把 Daer.Api.JoinRoomResponse 更新到视图模型。</summary>
        public static RoomState ToDomainRoom(Daer.Api.JoinRoomResponse src, RoomState target)
        {
            target ??= new RoomState();

            target.RoomId = ParseRoomId(src.RoomId);
            target.CompetitionId = src.CompetitionId ?? string.Empty;
            if (src.Rules != null && src.Rules.BaseScore > 0) target.BaseScore = src.Rules.BaseScore;
            target.RoundIndex = Math.Max(1, target.RoundIndex);
            target.TotalRounds = Math.Max(1, target.TotalRounds);
            target.State = StatusToState(src.Status);
            if (target.CountdownMs <= 0) target.CountdownMs = 20000;
            if (target.Pot <= 0) target.Pot = (long)target.BaseScore * 5;
            target.RulesText = BuildRulesText(src.Rules);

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
            target.RulesText = BuildRulesText(src.Rules);

            // 新一局开始：上一局的行牌/牌河/桌面牌/结算状态全部作废，等本局 GameState 快照重新填充。
            target.Phase = string.Empty;
            target.WallRemain = 0;
            target.CurrentSeat = -1;
            target.DealerSeat = -1;
            target.LastDiscardSeat = -1;
            target.LastCardIsDraw = false;
            target.LastDiscard.Clear();
            target.TableCards.Clear();
            target.TableCardFlips.Clear();
            target.MyCards.Clear();
            target.Declaring = false;
            target.SelfCanDeclareBao = false;
            target.SelfCanSpecialWin = false;
            target.DeclareDeadlineMs = 0;
            target.DeadlineAtMs = 0;
            target.DrawAckRequired = false;
            target.ClaimOptions = new ClaimOptionsInfo();
            target.Recommendation = null;
            target.SelfQuadCards.Clear();
            target.ResultSeq = 0;

            ApplyPlayers(src.Players, target);
            // 上一局的手牌数量不能带进新一局，否则新局发牌快照会被误判成每个座位各摸了一张。
            foreach (var seat in target.Seats) seat.CardCount = 0;
            for (int i = 0; i < src.TotalDeltas.Count && i < target.Seats.Count; i++)
            {
                var seat = target.Seats.Find(s => s.Seat == i);
                if (seat != null) seat.Score = src.TotalDeltas[i];
            }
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
                    UserId = player.UserId,
                    Nickname = ResolveNickname(player.Nickname, player.Username),
                    Ready = player.Ready,
                    Online = true,
                    LocationConfirmed = player.LocationConfirmed,
                    Trustee = player.Trustee,
                    Left = player.Left,
                    Gold = ResolveGold(ParseUserId(player.UserId), player.Seat),
                    AvatarUrl = player.AvatarUrl ?? string.Empty,
                };
                // 兼容服务端未下发自己头像的旧数据：回退到本地微信头像。
                if (string.IsNullOrEmpty(seat.AvatarUrl) &&
                    PlayerData.Info != null && PlayerData.Info.PlayerId == seat.PlayerId)
                {
                    seat.AvatarUrl = PlayerData.Info.AvatarUrl;
                }
                if (previous.TryGetValue(player.Seat, out var old))
                {
                    seat.CardCount = old.CardCount;
                    seat.Score = old.Score;
                }
                target.Seats.Add(seat);
            }
        }

        /// <summary>映射位置相近冲突：待确认人数、冲突座位对与冲突者坐标。</summary>
        private static void ApplyLocations(Daer.Api.RoomState src, RoomState target)
        {
            target.LocationConfirmPending = src.LocationConfirmPending;

            target.LocationConflicts.Clear();
            foreach (var pair in src.LocationConflicts)
            {
                target.LocationConflicts.Add(new LocationConflictPair
                {
                    UserIdA = pair.UserIdA,
                    UserIdB = pair.UserIdB,
                });
            }

            target.Locations.Clear();
            foreach (var location in src.Locations)
            {
                var info = new PlayerLocationInfo
                {
                    UserId = location.UserId,
                    Latitude = location.Lat,
                    Longitude = location.Lng,
                };
                target.Locations.Add(info);

                var seat = target.Seats.Find(s => s.UserId == location.UserId);
                if (seat == null) continue;
                seat.Latitude = location.Lat;
                seat.Longitude = location.Lng;
            }

            target.ConflictLocations.Clear();
            foreach (var location in src.ConflictLocations)
            {
                target.ConflictLocations.Add(new PlayerLocationInfo
                {
                    UserId = location.UserId,
                    Latitude = location.Lat,
                    Longitude = location.Lng,
                });

                var seat = target.Seats.Find(s => s.UserId == location.UserId);
                if (seat == null) continue;
                seat.Latitude = location.Lat;
                seat.Longitude = location.Lng;
            }
        }

        /// <summary>把 Daer.Api.GameState 更新到视图模型：手牌、桌面牌、当前座位、剩余张数。</summary>
        public static RoomState ApplyGameState(Daer.Api.GameState src, RoomState target)
        {
            target ??= new RoomState();

            target.RoomId = ParseRoomId(src.RoomId);
            target.CurrentSeat = src.CurrentSeat;
            target.State = src.Phase == "finished" ? 3 : 2;
            target.Phase = src.Phase;
            target.WallRemain = src.WallRemain;
            target.DealerSeat = src.DealerSeat;
            target.LastDiscardSeat = src.LastDiscardSeat;
            target.LastCardIsDraw = src.LastCardIsDraw;
            // declaring=发牌后开局声明；dealer_bao=庄家首舍后补爆确认，两者都是「先决定爆不爆」。
            target.Declaring = src.Phase == "declaring" || src.Phase == "dealer_bao";
            target.SelfCanDeclareBao = src.SelfCanDeclareBao;
            target.SelfCanSpecialWin = src.SelfCanSpecialWin;
            target.DeclareDeadlineMs = src.DeclareDeadlineMs;
            target.DeadlineAtMs = target.Declaring ? src.DeclareDeadlineMs : src.ClaimDeadlineMs;
            target.DrawAckRequired = src.DrawAckRequired;
            target.ResultSeq = src.ResultSeq;
            target.ClaimOptions = ToClaimOptions(src.ClaimOptions);
            target.Recommendation = ToRecommendation(src.Recommendation);
            target.SelfQuadCards.Clear();
            foreach (var card in src.SelfQuadCards)
            {
                var info = ToDomainCard(card);
                if (info != null) target.SelfQuadCards.Add(info);
            }
            target.CountdownMs = target.Declaring && src.DeclareDeadlineMs > 0
                ? Math.Max(0, (int)(src.DeclareDeadlineMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                : src.ClaimDeadlineMs > 0
                    ? Math.Max(0, (int)(src.ClaimDeadlineMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                    : 20000;

            target.LastDiscard.Clear();
            foreach (var card in src.LastDiscard)
            {
                var info = ToDomainCard(card);
                if (info != null) target.LastDiscard.Add(info);
            }

            foreach (var player in src.Players)
            {
                var seat = target.Seats.Find(s => s.Seat == player.Seat);
                if (seat == null)
                {
                    seat = new SeatInfo { Seat = player.Seat, Online = true, Nickname = "玩家" };
                    target.Seats.Add(seat);
                }
                seat.CardCount = player.HandCount;
                seat.IsDealer = player.IsDealer;
                seat.Out = player.Out;
                seat.ZhaoCount = player.ZhaoCount;
                seat.Bao = player.Bao;
                seat.DeclareResponded = player.DeclareResponded;

                // 结束态（phase=finished）服务端下发所有玩家手牌，用于牌桌摊牌公示。
                seat.Hand.Clear();
                if (src.Phase == "finished")
                {
                    foreach (var card in player.Hand)
                    {
                        var cardInfo = ToDomainCard(card);
                        if (cardInfo != null) seat.Hand.Add(cardInfo);
                    }
                }

                // v3：座位手牌/副露/弃牌都在 table.seats 下。
                var tableSeat = FindTableSeat(src.Table, player.Seat);

                seat.Melds.Clear();
                if (tableSeat != null)
                {
                    foreach (var meld in tableSeat.Melds)
                    {
                        var info = new MeldInfo { Kind = (int)meld.Kind, FromSeat = meld.FromSeat };
                        foreach (var card in meld.Cards)
                        {
                            var cardInfo = ToDomainCard(card);
                            if (cardInfo != null) info.Cards.Add(cardInfo);
                        }
                        if (info.Cards.Count > 0) seat.Melds.Add(info);
                    }
                }
            }

            ApplyHand(src.SelfHand, target);
            ApplyTableCards(src, target);
            return target;
        }

        private static ClaimOptionsInfo ToClaimOptions(Daer.Api.ClaimOptions src)
        {
            var result = new ClaimOptionsInfo();
            if (src == null) return result;

            result.CanHu = src.CanHu;
            result.CanPeng = src.CanPeng;
            result.CanZhao = src.CanZhao;
            result.CanChi = src.CanChi;
            result.MustClaim = src.MustClaim;

            foreach (var option in src.ChiOptions)
            {
                var info = new ChiOptionInfo
                {
                    First = ToDomainCard(option.First),
                    Second = ToDomainCard(option.Second),
                };
                foreach (var compare in option.CompareOptions)
                {
                    var cards = new List<CardInfo>();
                    foreach (var card in compare.Cards)
                    {
                        var cardInfo = ToDomainCard(card);
                        if (cardInfo != null) cards.Add(cardInfo);
                    }
                    if (cards.Count > 0) info.CompareOptions.Add(cards);
                }
                if (info.First != null && info.Second != null) result.ChiOptions.Add(info);
            }

            return result;
        }

        private static RecommendationInfo ToRecommendation(Daer.Api.ActionRecommendation src)
        {
            if (src == null || string.IsNullOrEmpty(src.Action)) return null;

            var result = new RecommendationInfo
            {
                Action = src.Action,
                Card = ToDomainCard(src.Card),
                Reason = src.Reason ?? string.Empty,
                Score = src.Score,
            };
            foreach (var card in src.Cards)
            {
                var info = ToDomainCard(card);
                if (info != null) result.Cards.Add(info);
            }
            foreach (var card in src.CompareCards)
            {
                var info = ToDomainCard(card);
                if (info != null) result.CompareCards.Add(info);
            }
            return result;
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

        private static Daer.Api.GameSeatTable FindTableSeat(Daer.Api.GameTable table, int seat)
        {
            if (table == null) return null;
            foreach (var tableSeat in table.Seats)
                if (tableSeat.Seat == seat) return tableSeat;
            return null;
        }

        private static void ApplyTableCards(Daer.Api.GameState src, RoomState target)
        {
            target.TableCards.Clear();
            target.TableCardFlips.Clear();
            var seatMap = target.GetPlayedSeatMap();
            seatMap?.Clear();

            var copies = new Dictionary<int, int>();

            if (src.Table == null) return;

            foreach (var tableSeat in src.Table.Seats)
            {
                for (int i = 0; i < tableSeat.Discards.Count; i++)
                {
                    // 与 H5 一致：discard_tags=flip 表示翻牌被系统自动过入牌河，其余为主动打出。
                    bool isFlip = i < tableSeat.DiscardTags.Count && tableSeat.DiscardTags[i] == "flip";
                    AddTableCard(tableSeat.Discards[i], tableSeat.Seat, target, seatMap, copies, isFlip);
                }
            }
        }

        private static void AddTableCard(Daer.Api.Card card, int seat, RoomState target,
            Dictionary<int, int> seatMap, Dictionary<int, int> copies, bool isFlip)
        {
            int faceKey = ((int)card.Suit * 16) + card.Rank;
            copies.TryGetValue(faceKey, out int copy);
            copies[faceKey] = copy + 1;

            int id = FaceDeckId(card.Rank, SuitToDomain(card.Suit), copy);
            if (id <= 0) return;

            target.TableCards.Add(id);
            if (isFlip) target.TableCardFlips[id] = true;
            if (seatMap != null) seatMap[id] = seat;
        }

        /// <summary>transport.proto 的 ReconnectResp -> 界面视图模型。</summary>
        public static ReconnectResp ToDomainReconnect(Daer.Api.ReconnectResp src)
        {
            var player = new PlayerInfo
            {
                PlayerId = ParseUserId(src.UserId),
                Nickname = string.IsNullOrEmpty(src.Nickname) ? "玩家" : src.Nickname,
                AvatarUrl = src.AvatarUrl ?? string.Empty,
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
                    AvatarUrl = player.AvatarUrl,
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
