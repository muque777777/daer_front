using System.Collections.Generic;
using System.Text;
using ChangPai.Proto;
using UnityEngine;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>回放中的一帧：牌桌状态 + 说明文字。</summary>
    public sealed class ReplayFrame
    {
        public RoomState Room;

        /// <summary>牌桌中间的动作说明，例如「12. 打牌 玩家9805 二」。</summary>
        public string Text = string.Empty;

        /// <summary>中间展示牌的标题（摸牌 / 打牌 / 碰…）；空表示沿用牌桌默认的「最后出牌」。</summary>
        public string Note = string.Empty;

        /// <summary>本帧对应的胡牌者座位（-1 表示不是胡牌帧）；用于结算摊牌标出胡牌张。</summary>
        public int WinnerSeat = -1;

        /// <summary>胡牌张（点炮的舍牌 / 自摸摸到的牌）；无法还原时为 null。</summary>
        public CardInfo WinCard;
    }

    /// <summary>回放数据入口：由战绩详情写入，牌桌在回放模式下读取。</summary>
    public static class ReplaySession
    {
        /// <summary>逐帧回放数据；null 表示当前不在回放。</summary>
        public static List<ReplayFrame> Frames { get; private set; }

        /// <summary>牌桌顶部房间条文案。</summary>
        public static string Title { get; private set; } = string.Empty;

        /// <summary>是否处于回放模式：牌桌据此跳过网络初始化与所有操作按钮。</summary>
        public static bool Active => Frames != null && Frames.Count > 0;

        public static void Load(Api.GameHistoryGetResponse response)
        {
            Frames = ReplayTimeline.Build(response);
            Title = ReplayTimeline.BuildTitle(response);
        }

        public static void Clear()
        {
            if (Frames != null)
            {
                // 帧里的 RoomState 会在扩展类的静态表里登记牌归属，退出时一并清理。
                foreach (var frame in Frames)
                    frame.Room?.ClearPlayed();
            }

            Frames = null;
            Title = string.Empty;
        }
    }

    /// <summary>
    /// 把战绩的行牌流水还原成逐帧牌桌状态。
    /// 服务端只记录摸到/打出的牌和副露，起手 20 张没有记录，
    /// 因此回放能还原的是牌河、副露、摸打顺序、当前操作人和胡牌时的整手牌。
    /// </summary>
    public static class ReplayTimeline
    {
        private const int SeatCount = 3;

        private static readonly string[] LowerNames = { "", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
        private static readonly string[] UpperNames = { "", "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖", "拾" };

        public static string BuildTitle(Api.GameHistoryGetResponse response)
        {
            var summary = response?.Summary;
            if (summary == null) return "回放";
            return $"回放 · 房间 {summary.RoomId} · 第 {summary.Round}/{summary.Rounds} 局";
        }

        public static List<ReplayFrame> Build(Api.GameHistoryGetResponse response)
        {
            var frames = new List<ReplayFrame>();
            if (response == null) return frames;

            var builder = new FrameBuilder(response);
            foreach (var action in response.Actions)
                frames.Add(builder.Append(action));

            if (frames.Count == 0)
                frames.Add(new ReplayFrame { Room = builder.Snapshot(), Text = "本局没有记录到行牌" });

            return frames;
        }

        // ============================== 帧状态 ==============================

        /// <summary>回放过程中维护的座位状态（快照时会逐帧克隆）。</summary>
        private sealed class FrameSeat
        {
            public int Seat;
            public long PlayerId;
            public string Nickname = string.Empty;
            public string AvatarUrl = string.Empty;
            public bool Out;
            public readonly List<MeldInfo> Melds = new List<MeldInfo>();
            public readonly List<CardInfo> Hand = new List<CardInfo>();
        }

        /// <summary>按牌面分配唯一 Id：一~十 × 小写/大写 × 4 张，与 ChangPaiCard.CreateDeck 的编号保持一致。</summary>
        private sealed class CardPool
        {
            private readonly Dictionary<int, int> _nextCopy = new Dictionary<int, int>();

            public CardInfo Take(Api.Card card)
            {
                if (card == null) return null;

                int rank = Mathf.Clamp(card.Rank, 1, 10);
                int suit = card.Suit == Api.Suit.Upper ? 1 : 0;
                int face = (rank - 1) * 2 + suit;

                _nextCopy.TryGetValue(face, out int copy);
                _nextCopy[face] = (copy + 1) % ChangPaiCard.CopiesPerFace;

                return new CardInfo
                {
                    Id = face * ChangPaiCard.CopiesPerFace + copy + 1,
                    Rank = rank,
                    Suit = suit,
                    Wild = false,
                };
            }
        }

        private sealed class FrameBuilder
        {
            private readonly long _roomId;
            private readonly int _round;
            private readonly int _rounds;
            private readonly int _dealerSeat;
            private readonly int _mySeat;
            private readonly List<FrameSeat> _seats = new List<FrameSeat>(SeatCount);
            private readonly CardPool _pool = new CardPool();

            private readonly List<int> _tableIds = new List<int>();
            private readonly Dictionary<int, int> _playedSeat = new Dictionary<int, int>();
            private readonly List<CardInfo> _lastCards = new List<CardInfo>();
            private int _lastSeat = -1;
            private bool _lastIsDraw;

            private int _currentSeat;
            private string _phase = "playing";
            private int _frameWinner = -1;
            private CardInfo _frameWinCard;

            public FrameBuilder(Api.GameHistoryGetResponse response)
            {
                var summary = response.Summary;
                long.TryParse(summary != null ? summary.RoomId : string.Empty, out _roomId);
                _round = summary != null ? summary.Round : 0;
                _rounds = summary != null ? summary.Rounds : 0;
                _dealerSeat = response.DealerSeat;

                int mySeat = summary != null ? summary.MySeat : -1;
                _mySeat = mySeat;
                long myPlayerId = PlayerData.PlayerId;
                if (myPlayerId == 0 && PlayerData.Info != null) myPlayerId = PlayerData.Info.PlayerId;

                var players = new Dictionary<int, Api.GameHistoryPlayer>();
                foreach (var player in response.Players)
                    players[player.Seat] = player;

                for (int seat = 0; seat < SeatCount; seat++)
                {
                    players.TryGetValue(seat, out var player);
                    _seats.Add(new FrameSeat
                    {
                        Seat = seat,
                        // 自己那一位写入本机玩家 Id，牌桌据此把自己的座位转到最下方。
                        PlayerId = seat == mySeat ? myPlayerId : -(seat + 1L),
                        Nickname = player != null && !string.IsNullOrEmpty(player.Nickname)
                            ? player.Nickname
                            : "玩家" + (seat + 1),
                        AvatarUrl = player != null ? player.AvatarUrl : string.Empty,
                    });
                }
            }

            public ReplayFrame Append(Api.GameHistoryAction action)
            {
                Apply(action, out string note, out string text);
                return new ReplayFrame
                {
                    Room = Snapshot(),
                    Note = note,
                    Text = text,
                    WinnerSeat = _frameWinner,
                    WinCard = _frameWinCard,
                };
            }

            private void Apply(Api.GameHistoryAction action, out string note, out string text)
            {
                note = string.Empty;
                text = string.Empty;
                if (action == null) return;

                text = Describe(action);
                int seat = action.Seat;
                if (seat >= 0 && seat < SeatCount) _currentSeat = seat;

                switch (action.Type)
                {
                    case "start":
                        _phase = "playing";
                        _lastIsDraw = false;
                        ClearLast();
                        break;

                    case "draw":
                        // 摸出来的牌亮在桌面上等其他人响应，和牌局内一致。
                        ShowLastCards(seat, Convert(action.Cards), "摸牌", out note);
                        _lastIsDraw = true;
                        _phase = "claiming";
                        break;

                    case "discard":
                    {
                        // 牌河和中间展示共用同一张牌，避免同一张牌被分配两个编号。
                        var played = Convert(action.Cards);
                        foreach (var card in played)
                        {
                            _tableIds.Add(card.Id);
                            if (seat >= 0) _playedSeat[card.Id] = seat;
                        }
                        ShowLastCards(seat, played, "打牌", out note);
                        _lastIsDraw = false;
                        _phase = "claiming";
                        break;
                    }

                    case "peng":
                        ShowMeld(seat, action, Api.MeldKind.MeldPeng, "碰", out note);
                        break;

                    case "chi":
                        ShowMeld(seat, action, Api.MeldKind.MeldChi, "吃", out note);
                        break;

                    case "zhao":
                        ShowMeld(seat, action, Api.MeldKind.MeldZhao, "招", out note);
                        break;

                    case "quad":
                        ShowMeld(seat, action, IsLong(action.Detail) ? Api.MeldKind.MeldLong : Api.MeldKind.MeldZhao,
                            IsLong(action.Detail) ? "垅" : "招", out note);
                        break;

                    case "pass":
                        // 翻牌过：桌面中间展示被翻出的那张牌；普通过牌清空中间。
                        if (action.Cards.Count > 0)
                        {
                            ShowLastCards(seat, Convert(action.Cards), "过牌", out note);
                            _lastIsDraw = false;
                        }
                        else { ClearLast(); note = "过牌"; }
                        _phase = "playing";
                        break;

                    case "hu":
                        // 胡牌前桌面上最后那张牌就是胡牌张（点炮的舍牌 / 自摸摸到的牌 / 翻牌），
                        // 与正常结算快照里 last_discard 的含义一致；结算帧保留在 last_discard 里。
                        _frameWinner = seat;
                        _frameWinCard = _lastCards.Count > 0 ? _lastCards[_lastCards.Count - 1] : null;
                        RevealWinnerHand(seat, action.Cards);
                        _phase = "finished";
                        note = "胡牌";
                        break;

                    case "draw_result":
                        _phase = "finished";
                        _lastIsDraw = false;
                        _frameWinner = -1;
                        _frameWinCard = null;
                        ClearLast();
                        note = "黄庄";
                        break;

                    case "special":
                    case "bao":
                    case "dealer_bao":
                        // 特殊胡/爆牌只记文字，不改变牌面。
                        break;
                }
            }

            /// <summary>碰/吃/招/垅：副露进座位，被吃碰的那张牌从出牌者牌河取走。</summary>
            private void ShowMeld(int seat, Api.GameHistoryAction action, Api.MeldKind kind, string label, out string note)
            {
                var meld = new MeldInfo { Kind = (int)kind, FromSeat = action.SourceSeat };
                meld.Cards.AddRange(Convert(action.Cards));
                if (meld.Cards.Count > 0) SeatOf(seat).Melds.Add(meld);

                if (action.SourceSeat >= 0) RemoveFromRiver(action.SourceSeat, meld.Cards);

                // 和牌局内一致：被取走的那张来源牌留在桌面中间（来源出牌位），由副露动画飞走；
                // 拿不到来源牌时桌面中间清空。
                if (action.SourceSeat >= 0 && meld.Cards.Count > 0)
                {
                    _lastCards.Clear();
                    _lastCards.Add(meld.Cards[meld.Cards.Count - 1]);
                    _lastSeat = action.SourceSeat;
                }
                else
                {
                    ClearLast();
                    _lastIsDraw = false;
                }
                _phase = "playing";

                string who = seat >= 0 && seat < _seats.Count ? _seats[seat].Nickname : string.Empty;
                note = string.IsNullOrEmpty(who) ? label : label + " · " + who;
            }

            /// <summary>胡牌时摊开赢家整手牌：流水里是「手牌 + 副露」拼接，这里按副露张数剥掉尾巴。</summary>
            private void RevealWinnerHand(int seat, IList<Api.Card> cards)
            {
                if (seat < 0 || seat >= SeatCount) return;

                var target = SeatOf(seat);
                target.Out = true;
                target.Hand.Clear();

                var all = Convert(cards);
                int meldCards = 0;
                foreach (var meld in target.Melds) meldCards += meld.Cards.Count;

                int handCount = Mathf.Max(0, all.Count - meldCards);
                for (int i = 0; i < handCount; i++) target.Hand.Add(all[i]);
            }

            private void RemoveFromRiver(int seat, List<CardInfo> meldCards)
            {
                for (int i = _tableIds.Count - 1; i >= 0; i--)
                {
                    int id = _tableIds[i];
                    if (!_playedSeat.TryGetValue(id, out int played) || played != seat) continue;

                    var riverCard = ChangPaiCard.GetById(id);
                    if (riverCard == null) continue;

                    foreach (var card in meldCards)
                    {
                        if (card.Rank != riverCard.Rank || card.Suit != riverCard.Suit) continue;
                        _tableIds.RemoveAt(i);
                        _playedSeat.Remove(id);
                        return;
                    }
                }
            }

            private void ShowLastCards(int seat, List<CardInfo> cards, string label, out string note)
            {
                _lastCards.Clear();
                _lastSeat = seat;
                if (cards != null) _lastCards.AddRange(cards);

                string who = seat >= 0 && seat < _seats.Count ? _seats[seat].Nickname : string.Empty;
                note = string.IsNullOrEmpty(who) ? label : label + " · " + who;
            }

            private void ClearLast()
            {
                _lastCards.Clear();
                _lastSeat = -1;
            }

            private List<CardInfo> Convert(IList<Api.Card> cards)
            {
                var result = new List<CardInfo>();
                if (cards == null) return result;

                foreach (var card in cards)
                {
                    var info = _pool.Take(card);
                    if (info != null) result.Add(info);
                }
                return result;
            }

            private FrameSeat SeatOf(int seat)
            {
                if (seat < 0) seat = 0;
                if (seat >= _seats.Count) seat = _seats.Count - 1;
                return _seats[seat];
            }

            public RoomState Snapshot()
            {
                var room = new RoomState
                {
                    RoomId = _roomId,
                    RoundIndex = _round,
                    TotalRounds = _rounds,
                    State = 2,
                    Phase = _phase,
                    DealerSeat = _dealerSeat,
                    CurrentSeat = _currentSeat,
                    LastDiscardSeat = _lastSeat,
                    LastCardIsDraw = _lastIsDraw,
                };

                room.TableCards.AddRange(_tableIds);
                var played = room.GetPlayedSeatMap();
                foreach (var pair in _playedSeat)
                    played[pair.Key] = pair.Value;

                foreach (var seat in _seats)
                {
                    var info = new SeatInfo
                    {
                        Seat = seat.Seat,
                        PlayerId = seat.PlayerId,
                        Nickname = seat.Nickname,
                        AvatarUrl = seat.AvatarUrl,
                        Online = true,
                        Out = seat.Out,
                        IsDealer = seat.Seat == _dealerSeat,
                    };

                    foreach (var meld in seat.Melds)
                    {
                        var clone = new MeldInfo { Kind = meld.Kind, FromSeat = meld.FromSeat };
                        clone.Cards.AddRange(meld.Cards);
                        info.Melds.Add(clone);
                    }

                    info.Hand.AddRange(seat.Hand);
                    room.Seats.Add(info);
                }

                // 自己那一摊牌和牌局内一样放在 MyCards 里（回放只有胡牌帧才有整手牌）。
                if (_mySeat >= 0 && _mySeat < _seats.Count)
                    room.MyCards.AddRange(_seats[_mySeat].Hand);

                room.LastDiscard.AddRange(_lastCards);
                return room;
            }

            private string Describe(Api.GameHistoryAction action)
            {
                var builder = new StringBuilder();
                builder.Append(action.Seq).Append(". ").Append(ActionName(action.Type));
                if (action.Seat >= 0 && action.Seat < _seats.Count)
                    builder.Append("  ").Append(_seats[action.Seat].Nickname);

                string cards = FormatCards(action.Cards);
                if (!string.IsNullOrEmpty(cards)) builder.Append("  ").Append(cards);
                if (!string.IsNullOrEmpty(action.Detail)) builder.Append("  ").Append(action.Detail);
                return builder.ToString();
            }
        }

        // ============================== 文案 ==============================

        private static bool IsLong(string detail)
        {
            return !string.IsNullOrEmpty(detail) && (detail.Contains("垅") || detail.Contains("拢"));
        }

        private static string ActionName(string type)
        {
            switch (type)
            {
                case "start": return "开局";
                case "draw": return "摸牌";
                case "discard": return "打牌";
                case "quad": return "招/垅";
                case "peng": return "碰";
                case "zhao": return "招";
                case "chi": return "吃";
                case "pass": return "过牌";
                case "hu": return "胡牌";
                case "draw_result": return "黄庄";
                default: return string.IsNullOrEmpty(type) ? "-" : type;
            }
        }

        private static string FormatCards(IList<Api.Card> cards)
        {
            if (cards == null || cards.Count == 0) return string.Empty;

            var builder = new StringBuilder();
            for (int i = 0; i < cards.Count; i++)
            {
                if (i > 0) builder.Append(' ');
                builder.Append(CardName(cards[i]));
            }
            return builder.ToString();
        }

        private static string CardName(Api.Card card)
        {
            if (card == null) return string.Empty;
            int rank = Mathf.Clamp(card.Rank, 0, 10);
            return card.Suit == Api.Suit.Upper ? UpperNames[rank] : LowerNames[rank];
        }
    }
}
