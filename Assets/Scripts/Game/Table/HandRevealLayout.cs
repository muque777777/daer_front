using System.Collections.Generic;
using System.Linq;
using ChangPai.Proto;

namespace ChangPai.Game
{
    /// <summary>结算摊牌中的一列手牌。</summary>
    public sealed class RevealColumn
    {
        public readonly List<CardInfo> Cards = new List<CardInfo>();
        /// <summary>这一列的胡数；未成列的散牌或不成将的对子为 -1，不显示标签。</summary>
        public int Hu = -1;
        /// <summary>胡牌张在 Cards 里的下标；这一列不含胡牌张时为 -1。</summary>
        public int WinIndex = -1;
    }

    /// <summary>
    /// 结算摊牌的拆牌。服务端只下发各家手牌的牌面，不告知每一列怎么摆，
    /// 这里按《泸州大贰行牌规则》把它们拆成一列列：
    ///   - 三张相同必须作坎，四张相同按招；相连列须同大小写（另有二七十）；
    ///   - 有招/垅时手牌须有且仅有一对作将牌，其余拆成列；
    ///   - 胡牌者取胡数最大的拆法，搜索顺序与服务端拆牌一致，摆出来的就是计胡的那一副。
    /// </summary>
    public static class HandRevealLayout
    {
        /// <summary>胡牌所需的最小胡数。</summary>
        public const int MinHuToWin = 10;

        private const int WinSlots = 7;

        // 与 Proto 的 MELD_KAN / MELD_ZHAO / MELD_LONG / MELD_CHI 取值一致。
        private const int MeldKan = 2;
        private const int MeldZhao = 3;
        private const int MeldLong = 4;
        private const int MeldChi = 5;
        private const int Pair = -1;

        /// <summary>所有合法的相连列：一二三到八九十，以及二七十。</summary>
        private static readonly int[][] RunPatterns =
        {
            new[] { 1, 2, 3 }, new[] { 2, 3, 4 }, new[] { 3, 4, 5 }, new[] { 4, 5, 6 }, new[] { 5, 6, 7 },
            new[] { 6, 7, 8 }, new[] { 7, 8, 9 }, new[] { 8, 9, 10 }, new[] { 2, 7, 10 },
        };

        // 坎/招/垅的胡数：黑小、黑大、红小、红大。
        private static readonly int[] KanHuBlackSmall = { 6, 9, 12 };
        private static readonly int[] KanHuBlackUpper = { 9, 12, 15 };
        private static readonly int[] KanHuRedSmall = { 9, 12, 15 };
        private static readonly int[] KanHuRedUpper = { 12, 15, 18 };

        /// <summary>拆牌回溯栈中的一列：坎/招/将牌对记录重复牌面，列记录三张牌。</summary>
        private struct ColumnDesc
        {
            public int Kind;
            public int Suit;
            public int Rank;
            public int[] Suits;
            public int[] Ranks;
            public int Hu;

            public static ColumnDesc Same(int kind, int suit, int rank, int hu)
            {
                return new ColumnDesc { Kind = kind, Suit = suit, Rank = rank, Hu = hu };
            }

            public static ColumnDesc Chi(int[] suits, int[] ranks, int hu)
            {
                return new ColumnDesc { Kind = MeldChi, Suits = suits, Ranks = ranks, Hu = hu };
            }
        }

        /// <summary>
        /// 把一个座位的公示手牌拆成展示列。
        /// </summary>
        /// <param name="hand">服务端公示的手牌。</param>
        /// <param name="melds">该座位已亮出的组合：它们各占一列，手牌只需拆满剩下的列。</param>
        /// <param name="winCard">胡牌张，只对胡牌者传值；可为 null。</param>
        /// <param name="complete">手牌是否拆满了列（成型）。</param>
        /// <param name="huShu">成型时的总胡数（含已亮出的组合），否则为 -1。</param>
        public static List<RevealColumn> Build(IList<CardInfo> hand, IList<MeldInfo> melds, CardInfo winCard,
            out bool complete, out int huShu)
        {
            complete = false;
            huShu = -1;
            var columns = new List<RevealColumn>();
            if (hand == null || hand.Count == 0) return columns;

            int meldCount = 0;
            bool hasFourCardMeld = false;
            int meldHu = 0;
            if (melds != null)
            {
                foreach (var meld in melds)
                {
                    if (meld == null || meld.Cards.Count == 0) continue;
                    meldCount++;
                    if (meld.Kind == MeldZhao || meld.Kind == MeldLong || (meld.Kind == MeldChi && meld.Cards.Count == 4))
                        hasFourCardMeld = true;
                    meldHu += MeldHu(meld);
                }
            }

            ColumnDesc[] descs;
            CardInfo winHighlight = null;   // 要标成胡牌张的那一张实例
            int winFace = winCard != null ? winCard.Suit * 100 + winCard.Rank : -1;
            bool shaped = TryAnalyzeWin(hand, meldCount, hasFourCardMeld, out descs);
            if (!shaped && winCard != null)
            {
                // 翻牌自摸时胡牌张还摆在桌面、没有并进手牌：并进去再拆一次。
                var withWin = new List<CardInfo>(hand) { winCard };
                if (TryAnalyzeWin(withWin, meldCount, hasFourCardMeld, out descs))
                {
                    shaped = true;
                    hand = withWin;
                    winHighlight = winCard;
                }
            }

            if (!shaped)
            {
                // 手牌成不了列（比如特殊牌型）：按散牌归列，但胡牌张照样要标出来。
                var loose = GroupLoose(hand);
                if (winFace < 0) return loose;

                if (!MarkWinFace(loose, winFace))
                {
                    // 胡牌张不在手牌里（垅补牌等自摸）：单独摆成一列并标出。
                    loose.Add(new RevealColumn { Cards = { winCard }, WinIndex = 0 });
                    loose = SortColumns(loose);
                }
                return loose;
            }

            var pool = Pool(hand);
            foreach (var desc in descs)
            {
                var column = new RevealColumn { Hu = desc.Hu };
                if (desc.Kind == MeldChi)
                {
                    for (int i = 0; i < 3; i++)
                        Take(column, pool, desc.Suits[i], desc.Ranks[i], winHighlight);
                }
                else
                {
                    int n = desc.Kind == Pair ? 2 : desc.Kind == MeldZhao ? 4 : 3;
                    for (int i = 0; i < n; i++)
                        Take(column, pool, desc.Suit, desc.Rank, winHighlight);
                }
                columns.Add(column);
            }

            // 手牌里本来就有胡牌张：在它凑成的那一列里标出来，同一牌面取最下面一张。
            if (winHighlight == null && winFace >= 0) MarkWinFace(columns, winFace);

            columns = SortColumns(columns);
            complete = true;
            huShu = meldHu;
            foreach (var column in columns) huShu += column.Hu;
            return columns;
        }

        /// <summary>在含该牌面的第一列里把最下面一张标成胡牌张；手牌里没有该牌面时返回 false。</summary>
        private static bool MarkWinFace(List<RevealColumn> columns, int winFace)
        {
            foreach (var column in columns)
            {
                for (int i = column.Cards.Count - 1; i >= 0; i--)
                {
                    var card = column.Cards[i];
                    if (card.Suit * 100 + card.Rank != winFace) continue;
                    column.WinIndex = i;
                    return true;
                }
            }
            return false;
        }

        // ================================================================
        // 成型拆牌（与服务端 AnalyzeWin 同一套搜索顺序）
        // ================================================================

        private static bool TryAnalyzeWin(IList<CardInfo> hand, int meldCount, bool hasFourCardMeld, out ColumnDesc[] cols)
        {
            cols = null;

            // 先按每面最多三张拆；拆不成再看是不是胡牌张凑成了第 4 张。
            var cnt = Count(hand, 3);
            if (cnt != null && Analyze(cnt, hand.Count, meldCount, hasFourCardMeld, out cols) >= 0) return true;

            cnt = Count(hand, 4);
            if (cnt == null) return false;
            if (Analyze(cnt, hand.Count, meldCount, hasFourCardMeld, out cols) >= 0) return true;

            // 四张相同按一个招（4 张占 1 列），其余手牌须有一对将牌。
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (cnt[s, r] != 4) continue;
                    cnt[s, r] = 0;
                    ColumnDesc[] rest;
                    int score = Analyze(cnt, hand.Count - 4, meldCount + 1, true, out rest);
                    cnt[s, r] = 4;
                    if (score < 0) continue;
                    cols = Prepend(ColumnDesc.Same(MeldZhao, s, r, MeldHu(MeldZhao, s, r)), rest);
                    return true;
                }
            }
            return false;
        }

        /// <summary>手牌（不含已亮出的组合）能否凑满剩下的列；能时返回胡数，否则返回 -1。</summary>
        private static int Analyze(int[,] cnt, int count, int meldCount, bool hasFourCardMeld, out ColumnDesc[] cols)
        {
            cols = null;
            int needSlots = WinSlots - meldCount;
            int expected = needSlots * 3;
            if (needSlots < 0) return -1;

            bool pairNeeded;
            if (count == expected)
                pairNeeded = false;
            else if (count == expected - 1 && hasFourCardMeld)
                // 招/垅占一个列位但多带一张，手牌只剩 3n+2 张，必须有且仅有一对作将牌。
                pairNeeded = true;
            else
                return -1;

            return pairNeeded
                ? DecomposeWithPair(cnt, needSlots, out cols)
                : RecDecompose(cnt, needSlots, out cols);
        }

        /// <summary>取有且仅有一对作将牌，其余牌拆成 need-1 列；只能取原本就成对的两张，不能拆坎。</summary>
        private static int DecomposeWithPair(int[,] cnt, int need, out ColumnDesc[] cols)
        {
            cols = null;
            int bestScore = -1;
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (cnt[s, r] != 2) continue;

                    cnt[s, r] -= 2;
                    ColumnDesc[] rest;
                    int score = RecDecompose(cnt, need - 1, out rest);
                    cnt[s, r] += 2;
                    if (score < 0 || score <= bestScore) continue;

                    bestScore = score;
                    cols = Prepend(ColumnDesc.Same(Pair, s, r, 0), rest);
                }
            }
            return bestScore;
        }

        /// <summary>从最小牌面开始回溯拆列：返回最大胡数，cols 为对应的列；拆不出 need 列时返回 -1。</summary>
        private static int RecDecompose(int[,] cnt, int need, out ColumnDesc[] cols)
        {
            cols = null;
            if (need == 0)
            {
                if (!IsEmpty(cnt)) return -1;
                cols = new ColumnDesc[0];
                return 0;
            }

            int s, r;
            if (!MinFace(cnt, out s, out r)) return -1;

            // 坎不可拆：当前牌面有三张时只能先取坎。
            if (cnt[s, r] >= 3)
            {
                cnt[s, r] -= 3;
                ColumnDesc[] rest;
                int score = RecDecompose(cnt, need - 1, out rest);
                cnt[s, r] += 3;
                if (score < 0) return -1;
                cols = Prepend(ColumnDesc.Same(MeldKan, s, r, MeldHu(MeldKan, s, r)), rest);
                return cols[0].Hu + score;
            }

            int best = -1;
            int[] sameSuit = { s, s, s };

            // 当前最小牌可能位于相连列的任意点数位置。
            foreach (var ranks in RunPatterns)
            {
                if (r != ranks[0] && r != ranks[1] && r != ranks[2]) continue;
                TryChi(cnt, sameSuit, ranks, need, RunHu(s, ranks), ref best, ref cols);
            }

            // 同点吃：点数相同、大小写不全相同（全相同属碰/坎）。
            TryChi(cnt, new[] { 0, 0, 1 }, new[] { r, r, r }, need, 0, ref best, ref cols);
            TryChi(cnt, new[] { 0, 1, 1 }, new[] { r, r, r }, need, 0, ref best, ref cols);
            return best;
        }

        private static void TryChi(int[,] cnt, int[] suits, int[] ranks, int need, int hu, ref int best, ref ColumnDesc[] cols)
        {
            for (int i = 0; i < 3; i++)
            {
                // 牌面不足，或该牌面仍有三张（坎不可拆）。
                int c = cnt[suits[i], ranks[i]];
                if (c == 0 || c >= 3) return;
            }

            for (int i = 0; i < 3; i++) cnt[suits[i], ranks[i]]--;
            ColumnDesc[] rest;
            int score = RecDecompose(cnt, need - 1, out rest);
            for (int i = 0; i < 3; i++) cnt[suits[i], ranks[i]]++;

            if (score < 0 || hu + score <= best) return;
            best = hu + score;
            cols = Prepend(ColumnDesc.Chi(suits, ranks, hu), rest);
        }

        private static ColumnDesc[] Prepend(ColumnDesc head, ColumnDesc[] rest)
        {
            var cols = new ColumnDesc[rest.Length + 1];
            cols[0] = head;
            for (int i = 0; i < rest.Length; i++) cols[i + 1] = rest[i];
            return cols;
        }

        // ================================================================
        // 未成型的手牌：按牌型贪心归列
        // ================================================================

        /// <summary>没胡牌的玩家手牌不成型：四张按招、三张按坎，再依次归同点吃、相连列、对子，剩下散牌三张一列。</summary>
        private static List<RevealColumn> GroupLoose(IList<CardInfo> hand)
        {
            var columns = new List<RevealColumn>();
            var pool = Pool(hand);
            var cnt = new int[2, 11];
            foreach (var card in hand)
            {
                if (card == null || card.Suit < 0 || card.Suit > 1 || card.Rank < 1 || card.Rank > 10) continue;
                cnt[card.Suit, card.Rank]++;
            }

            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (cnt[s, r] >= 4)
                    {
                        columns.Add(TakeSame(pool, MeldZhao, s, r, 4, MeldHu(MeldZhao, s, r)));
                        cnt[s, r] -= 4;
                    }
                    if (cnt[s, r] >= 3)
                    {
                        columns.Add(TakeSame(pool, MeldKan, s, r, 3, MeldHu(MeldKan, s, r)));
                        cnt[s, r] -= 3;
                    }
                }
            }

            // 同点吃：大小写 2+1 混吃。
            for (int r = 1; r <= 10; r++)
            {
                if (cnt[0, r] >= 2 && cnt[1, r] >= 1)
                {
                    columns.Add(TakeMixed(pool, r, 2, 1));
                    cnt[0, r] -= 2;
                    cnt[1, r] -= 1;
                }
                else if (cnt[0, r] >= 1 && cnt[1, r] >= 2)
                {
                    columns.Add(TakeMixed(pool, r, 1, 2));
                    cnt[0, r] -= 1;
                    cnt[1, r] -= 2;
                }
            }

            // 相连列：从最小牌面起逐张试每一种列型。
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    while (cnt[s, r] > 0)
                    {
                        int[] hit = null;
                        foreach (var ranks in RunPatterns)
                        {
                            if (r != ranks[0] && r != ranks[1] && r != ranks[2]) continue;
                            if (cnt[s, ranks[0]] > 0 && cnt[s, ranks[1]] > 0 && cnt[s, ranks[2]] > 0)
                            {
                                hit = ranks;
                                break;
                            }
                        }
                        if (hit == null) break;

                        var column = new RevealColumn { Hu = RunHu(s, hit) };
                        for (int i = 0; i < 3; i++)
                        {
                            column.Cards.Add(TakeFromPool(pool, s, hit[i]));
                            cnt[s, hit[i]]--;
                        }
                        columns.Add(column);
                    }
                }
            }

            // 对子。
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (cnt[s, r] != 2) continue;
                    columns.Add(TakeSame(pool, Pair, s, r, 2, -1));
                    cnt[s, r] = 0;
                }
            }

            // 剩下的散牌按牌面顺序三张一列。
            var rest = new RevealColumn();
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    while (cnt[s, r] > 0)
                    {
                        rest.Cards.Add(TakeFromPool(pool, s, r));
                        cnt[s, r]--;
                        if (rest.Cards.Count == 3)
                        {
                            columns.Add(rest);
                            rest = new RevealColumn();
                        }
                    }
                }
            }
            if (rest.Cards.Count > 0) columns.Add(rest);

            return SortColumns(columns);
        }

        private static RevealColumn TakeSame(Dictionary<int, Queue<CardInfo>> pool, int kind, int suit, int rank, int n, int hu)
        {
            var column = new RevealColumn { Hu = hu };
            for (int i = 0; i < n; i++) column.Cards.Add(TakeFromPool(pool, suit, rank));
            return column;
        }

        private static RevealColumn TakeMixed(Dictionary<int, Queue<CardInfo>> pool, int rank, int lowerCount, int upperCount)
        {
            var column = new RevealColumn { Hu = 0 };
            for (int i = 0; i < lowerCount; i++) column.Cards.Add(TakeFromPool(pool, 0, rank));
            for (int i = 0; i < upperCount; i++) column.Cards.Add(TakeFromPool(pool, 1, rank));
            return column;
        }

        // ================================================================
        // 工具
        // ================================================================

        /// <summary>按牌面（大小写、点数）顺序把牌分桶，取牌时保持服务端给出的先后。</summary>
        private static Dictionary<int, Queue<CardInfo>> Pool(IList<CardInfo> hand)
        {
            var pool = new Dictionary<int, Queue<CardInfo>>();
            foreach (var card in hand)
            {
                if (card == null || card.Suit < 0 || card.Suit > 1 || card.Rank < 1 || card.Rank > 10) continue;
                Queue<CardInfo> queue;
                int key = card.Suit * 100 + card.Rank;
                if (!pool.TryGetValue(key, out queue))
                {
                    queue = new Queue<CardInfo>();
                    pool[key] = queue;
                }
                queue.Enqueue(card);
            }
            return pool;
        }

        private static void Take(RevealColumn column, Dictionary<int, Queue<CardInfo>> pool, int suit, int rank, CardInfo winCard)
        {
            var card = TakeFromPool(pool, suit, rank);
            column.Cards.Add(card);
            if (winCard != null && ReferenceEquals(card, winCard))
            {
                column.WinIndex = column.Cards.Count - 1;
            }
        }

        private static CardInfo TakeFromPool(Dictionary<int, Queue<CardInfo>> pool, int suit, int rank)
        {
            Queue<CardInfo> queue;
            if (pool.TryGetValue(suit * 100 + rank, out queue) && queue.Count > 0) return queue.Dequeue();
            return new CardInfo { Suit = suit, Rank = rank };
        }

        /// <summary>按各列最小牌面（大小写、点数）稳定排序，和自己的手牌顺序一致。</summary>
        private static List<RevealColumn> SortColumns(List<RevealColumn> columns)
        {
            return columns
                .OrderBy(c => c.Cards.Count == 0 ? int.MaxValue : c.Cards.Min(x => x.Suit * 100 + x.Rank))
                .ToList();
        }

        /// <summary>按 [大小写, 点数] 统计牌面；出现超过 max 张或点数非法时返回 null。</summary>
        private static int[,] Count(IEnumerable<CardInfo> cards, int max)
        {
            var cnt = new int[2, 11];
            foreach (var card in cards)
            {
                if (card == null || card.Suit < 0 || card.Suit > 1 || card.Rank < 1 || card.Rank > 10) return null;
                cnt[card.Suit, card.Rank]++;
                if (cnt[card.Suit, card.Rank] > max) return null;
            }
            return cnt;
        }

        private static bool IsEmpty(int[,] cnt)
        {
            for (int s = 0; s < 2; s++)
                for (int r = 1; r <= 10; r++)
                    if (cnt[s, r] != 0) return false;
            return true;
        }

        private static bool MinFace(int[,] cnt, out int s, out int r)
        {
            for (s = 0; s < 2; s++)
            {
                for (r = 1; r <= 10; r++)
                {
                    if (cnt[s, r] > 0) return true;
                }
            }
            s = -1;
            r = -1;
            return false;
        }

        /// <summary>坎/招/垅的胡数：黑小 6/9/12，黑大 9/12/15，红小 9/12/15，红大 12/15/18。</summary>
        private static int MeldHu(int kind, int suit, int rank)
        {
            bool red = rank == 2 || rank == 7 || rank == 10;   // 二七十为红，不分大小写
            int pos = kind - MeldKan;                          // 0 坎 / 1 招 / 2 垅
            if (pos < 0 || pos > 2) return 0;

            int[] table = red
                ? (suit == 1 ? KanHuRedUpper : KanHuRedSmall)
                : (suit == 1 ? KanHuBlackUpper : KanHuBlackSmall);
            return table[pos];
        }

        /// <summary>已亮出的组合的胡数：碰/坎/招/垅按牌面查表，吃只看前三张（比牌不计胡）。</summary>
        private static int MeldHu(MeldInfo meld)
        {
            var first = meld.Cards[0];
            if (first == null) return 0;
            if (meld.Kind == MeldChi)
                return meld.Cards.Count >= 3 ? RunHu(first.Suit, meld.Cards.Take(3).Select(c => c.Rank).ToArray()) : 0;
            return MeldHu(meld.Kind, first.Suit, first.Rank);
        }

        /// <summary>相连列的胡数：小一二三 3、大壹贰叁 6；小二七十 6、大贰柒拾 9；其余相连列与同点吃 0 胡。</summary>
        private static int RunHu(int suit, int[] ranks)
        {
            int r0 = ranks[0], r1 = ranks[1], r2 = ranks[2];
            if (r0 > r1) { var t = r0; r0 = r1; r1 = t; }
            if (r1 > r2) { var t = r1; r1 = r2; r2 = t; }
            if (r0 > r1) { var t = r0; r0 = r1; r1 = t; }
            bool upper = suit == 1;

            if (r0 == 2 && r1 == 7 && r2 == 10) return upper ? 9 : 6;
            if (r0 == 1 && r1 == 2 && r2 == 3) return upper ? 6 : 3;
            return 0;
        }
    }
}
