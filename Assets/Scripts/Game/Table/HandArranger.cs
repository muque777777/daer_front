using System;
using System.Collections.Generic;
using System.Text;
using ChangPai.Proto;

namespace ChangPai.Game
{
    /// <summary>理牌后一列的牌型。</summary>
    public enum ArrangementKind
    {
        /// <summary>四张同面（招/垅）。</summary>
        Quad,
        /// <summary>三张同面（坎）。</summary>
        Kan,
        /// <summary>同大小写相连三张，或二七十。</summary>
        Run,
        /// <summary>同点数、大小写不全相同的三张（同点吃）。</summary>
        MixedChi,
        /// <summary>对子 / 将牌。</summary>
        Pair,
        /// <summary>单张散牌。</summary>
        Single,
        /// <summary>多张散牌合并成一列（仅为压缩列数，展示用）。</summary>
        Loose,
    }

    /// <summary>理牌结果中的一列。</summary>
    public sealed class ArrangementColumn
    {
        public ArrangementKind Kind;
        /// <summary>这一列的胡数；散牌与对子为 0。</summary>
        public int Hu;
        /// <summary>列内牌，按从上到下排列。</summary>
        public readonly List<CardInfo> Cards = new List<CardInfo>();
    }

    /// <summary>一种完整的手牌摆放方案。</summary>
    public sealed class HandArrangement
    {
        public string Title = string.Empty;
        public int Hu;
        public bool Complete;
        public readonly List<ArrangementColumn> Columns = new List<ArrangementColumn>();
    }

    /// <summary>
    /// 按《泸州大贰行牌规则手册》生成多种合法的手牌牌型摆放：
    ///   - 三张同面必须作坎，四张同面按招/垅，均不可拆开；
    ///   - 列只允许：同大小写相连三张（一二三~八九十）、二七十、同点数大小写不全相同；
    ///   - 胡数按手册查表：坎/招按黑小、黑大、红小、红大区分，小一二三 3、大壹贰叁 6、
    ///     小二七十 6、大贰柒拾 9，其余列与同点吃 0 胡；
    ///   - 枚举全部可行拆法，优先输出整手成型的牌型（成型且胡数高在前），
    ///     再输出含坎/列/对子的部分牌型，最后兜底给出按点数、大小写、红黑等顺序的摆法。
    /// 每次调用都会返回多种方案，由 HandView 点击理牌时轮换展示。
    /// </summary>
    public static class HandArranger
    {
        /// <summary>胡牌所需的最小胡数。</summary>
        public const int MinHuToWin = 10;
        /// <summary>HandView 支持的最大竖列数。</summary>
        public const int MaxSlots = 9;
        /// <summary>HandView 每竖最多牌数。</summary>
        public const int MaxPerSlot = 4;

        private const int MaxCompleteCandidates = 64;
        private const int MaxPartialCandidates = 64;
        private const int MaxCompleteOutput = 16;
        private const int MaxPartialOutput = 12;
        private const int MaxSearchLeaves = 120000;
        private const int MaxSinglesInSearch = 6;

        /// <summary>所有合法相连列：一二三到八九十，以及二七十。</summary>
        private static readonly int[][] RunPatterns =
        {
            new[] { 1, 2, 3 }, new[] { 2, 3, 4 }, new[] { 3, 4, 5 }, new[] { 4, 5, 6 },
            new[] { 5, 6, 7 }, new[] { 6, 7, 8 }, new[] { 7, 8, 9 }, new[] { 8, 9, 10 },
            new[] { 2, 7, 10 },
        };

        private struct ColumnDesc
        {
            public ArrangementKind Kind;
            public int Hu;
            public int Suit;
            public int Rank;
            public int[] Suits;
            public int[] Ranks;

            public static ColumnDesc Same(ArrangementKind kind, int suit, int rank, int hu)
            {
                return new ColumnDesc { Kind = kind, Suit = suit, Rank = rank, Hu = hu };
            }

            public static ColumnDesc Chi(ArrangementKind kind, int[] suits, int[] ranks, int hu)
            {
                return new ColumnDesc { Kind = kind, Suits = suits, Ranks = ranks, Hu = hu };
            }
        }

        private sealed class Candidate
        {
            public ColumnDesc[] Columns;
            public long TieBreak;
            public int ColumnCount;
            public int Hu;
            public int MeldCount;
            public int PairCount;
            public int SingleCount;
            public bool Complete;
        }

        private sealed class SearchState
        {
            public readonly int[,] Counts = new int[2, 11];
            public readonly List<ColumnDesc> Forced = new List<ColumnDesc>();
            public readonly List<ColumnDesc> Current = new List<ColumnDesc>();
            public readonly List<Candidate> Complete = new List<Candidate>();
            public readonly List<Candidate> Partial = new List<Candidate>();
            public int SingleCount;
            public int Leaves;
        }

        /// <summary>按当前手牌生成多种摆放方案（第一项为最优牌型，后续可轮换）。</summary>
        public static List<HandArrangement> Build(IList<CardInfo> cards)
        {
            var result = new List<HandArrangement>();
            if (cards == null || cards.Count == 0) return result;

            var valid = new List<CardInfo>(cards.Count);
            var buckets = new Dictionary<int, List<CardInfo>>();
            foreach (var card in cards)
            {
                if (card == null) continue;
                if (card.Rank < 1 || card.Rank > 10 || card.Suit < 0 || card.Suit > 1) continue;
                valid.Add(card);
                int key = card.Suit * 100 + card.Rank;
                if (!buckets.TryGetValue(key, out var list))
                {
                    list = new List<CardInfo>();
                    buckets[key] = list;
                }
                list.Add(card);
            }
            if (valid.Count == 0) return result;
            foreach (var list in buckets.Values) list.Sort((a, b) => a.Id.CompareTo(b.Id));

            var state = new SearchState();
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    int key = s * 100 + r;
                    if (!buckets.TryGetValue(key, out var list) || list.Count == 0) continue;
                    int n = list.Count;
                    // 四张同面必须先按招/垅处理；三张同面必须作坎，均不可拆。
                    if (n >= 4)
                    {
                        state.Forced.Add(ColumnDesc.Same(ArrangementKind.Quad, s, r, QuadHu(s, r)));
                        n -= 4;
                    }
                    if (n >= 3)
                    {
                        state.Forced.Add(ColumnDesc.Same(ArrangementKind.Kan, s, r, KanHu(s, r)));
                        n -= 3;
                    }
                    state.Counts[s, r] = n;
                }
            }

            Search(state);
            state.Complete.Sort(CompareComplete);
            state.Partial.Sort(ComparePartial);

            var seen = new HashSet<string>();
            int completeOutput = 0;
            foreach (var cand in state.Complete)
            {
                if (completeOutput >= MaxCompleteOutput) break;
                var arrangement = Materialize(cand, buckets, CandidateTitle(cand));
                if (AddUnique(result, seen, arrangement)) completeOutput++;
            }

            int partialOutput = 0;
            foreach (var cand in state.Partial)
            {
                if (partialOutput >= MaxPartialOutput) break;
                var arrangement = Materialize(cand, buckets, CandidateTitle(cand));
                if (AddUnique(result, seen, arrangement)) partialOutput++;
            }

            // 兜底：贪心归列，以及按点数/大小写/红黑排序的摆法，保证任何手牌都有多种摆法可轮换。
            AddUnique(result, seen, BuildGreedy(buckets, valid));
            AddUnique(result, seen, BuildSorted(valid, "按点数", CompareRankAsc));
            AddUnique(result, seen, BuildSorted(valid, "按点数倒序", CompareRankDesc));
            AddUnique(result, seen, BuildSorted(valid, "按大小写", CompareSuitThenRank));
            AddUnique(result, seen, BuildSorted(valid, "按红黑", CompareRedFirst));

            return result;
        }

        // ================================================================
        // 枚举拆法
        // ================================================================

        private static void Search(SearchState state)
        {
            if (state.Leaves >= MaxSearchLeaves) return;

            int fs = -1;
            int fr = -1;
            for (int s = 0; s < 2 && fs < 0; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (state.Counts[s, r] > 0)
                    {
                        fs = s;
                        fr = r;
                        break;
                    }
                }
            }

            if (fs < 0)
            {
                state.Leaves++;
                EvaluateLeaf(state);
                return;
            }

            // 1. 相连列（同大小写相连三张 / 二七十）。
            for (int p = 0; p < RunPatterns.Length; p++)
            {
                int[] ranks = RunPatterns[p];
                if (ranks[0] != fr && ranks[1] != fr && ranks[2] != fr) continue;
                if (state.Counts[fs, ranks[0]] <= 0 ||
                    state.Counts[fs, ranks[1]] <= 0 ||
                    state.Counts[fs, ranks[2]] <= 0) continue;

                state.Counts[fs, ranks[0]]--;
                state.Counts[fs, ranks[1]]--;
                state.Counts[fs, ranks[2]]--;
                state.Current.Add(ColumnDesc.Chi(ArrangementKind.Run, new[] { fs, fs, fs }, ranks, RunHu(fs, ranks)));
                Search(state);
                state.Current.RemoveAt(state.Current.Count - 1);
                state.Counts[fs, ranks[0]]++;
                state.Counts[fs, ranks[1]]++;
                state.Counts[fs, ranks[2]]++;
                if (state.Leaves >= MaxSearchLeaves) return;
            }

            // 2. 同点吃：点数相同、大小写不全相同。当前最小牌在小写侧时才可能两边都有牌。
            if (fs == 0)
            {
                if (state.Counts[0, fr] >= 2 && state.Counts[1, fr] >= 1)
                {
                    state.Counts[0, fr] -= 2;
                    state.Counts[1, fr] -= 1;
                    state.Current.Add(ColumnDesc.Chi(
                        ArrangementKind.MixedChi,
                        new[] { 0, 0, 1 },
                        new[] { fr, fr, fr },
                        0));
                    Search(state);
                    state.Current.RemoveAt(state.Current.Count - 1);
                    state.Counts[0, fr] += 2;
                    state.Counts[1, fr] += 1;
                    if (state.Leaves >= MaxSearchLeaves) return;
                }

                if (state.Counts[0, fr] >= 1 && state.Counts[1, fr] >= 2)
                {
                    state.Counts[0, fr] -= 1;
                    state.Counts[1, fr] -= 2;
                    state.Current.Add(ColumnDesc.Chi(
                        ArrangementKind.MixedChi,
                        new[] { 0, 1, 1 },
                        new[] { fr, fr, fr },
                        0));
                    Search(state);
                    state.Current.RemoveAt(state.Current.Count - 1);
                    state.Counts[0, fr] += 1;
                    state.Counts[1, fr] += 2;
                    if (state.Leaves >= MaxSearchLeaves) return;
                }
            }

            // 3. 对子。
            if (state.Counts[fs, fr] == 2)
            {
                state.Counts[fs, fr] -= 2;
                state.Current.Add(ColumnDesc.Same(ArrangementKind.Pair, fs, fr, 0));
                Search(state);
                state.Current.RemoveAt(state.Current.Count - 1);
                state.Counts[fs, fr] += 2;
                if (state.Leaves >= MaxSearchLeaves) return;
            }

            // 4. 单张散牌。限制散牌数量避免组合爆炸；散牌很多的牌型由贪心/排序兜底。
            if (state.SingleCount < MaxSinglesInSearch)
            {
                state.Counts[fs, fr] -= 1;
                state.SingleCount++;
                state.Current.Add(ColumnDesc.Same(ArrangementKind.Single, fs, fr, 0));
                Search(state);
                state.Current.RemoveAt(state.Current.Count - 1);
                state.SingleCount--;
                state.Counts[fs, fr] += 1;
            }
        }

        private static void EvaluateLeaf(SearchState state)
        {
            int hu = 0;
            int meldCount = 0;
            int pairCount = 0;
            int singleCount = 0;
            Accumulate(state.Forced, ref hu, ref meldCount, ref pairCount, ref singleCount);
            Accumulate(state.Current, ref hu, ref meldCount, ref pairCount, ref singleCount);

            bool complete = singleCount == 0 && pairCount <= 1 && meldCount >= 1;
            var list = complete ? state.Complete : state.Partial;
            var compare = complete ? (Comparison<Candidate>)CompareComplete : ComparePartial;
            int cap = complete ? MaxCompleteCandidates : MaxPartialCandidates;

            // 先按胡数/列数等指标快速过滤，大多数叶子不会进入候选池，避免无谓的拆牌与编码。
            var probe = new Candidate
            {
                Hu = hu,
                MeldCount = meldCount,
                PairCount = pairCount,
                SingleCount = singleCount,
                Complete = complete,
                ColumnCount = state.Forced.Count + state.Current.Count,
            };
            int worst = -1;
            if (list.Count >= cap)
            {
                worst = 0;
                for (int i = 1; i < list.Count; i++)
                {
                    if (compare(list[i], list[worst]) > 0) worst = i;
                }
                if (compare(probe, list[worst]) > 0) return;
            }

            var cols = new ColumnDesc[probe.ColumnCount];
            state.Forced.CopyTo(cols, 0);
            state.Current.CopyTo(cols, state.Forced.Count);
            probe.Columns = cols;
            probe.TieBreak = BuildTieBreak(cols);

            if (worst >= 0)
            {
                if (compare(probe, list[worst]) < 0) list[worst] = probe;
            }
            else
            {
                list.Add(probe);
            }
        }

        private static void Accumulate(
            IList<ColumnDesc> columns,
            ref int hu,
            ref int meldCount,
            ref int pairCount,
            ref int singleCount)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                var d = columns[i];
                hu += d.Hu;
                switch (d.Kind)
                {
                    case ArrangementKind.Quad:
                    case ArrangementKind.Kan:
                    case ArrangementKind.Run:
                    case ArrangementKind.MixedChi:
                        meldCount++;
                        break;
                    case ArrangementKind.Pair:
                        pairCount++;
                        break;
                    case ArrangementKind.Single:
                        singleCount++;
                        break;
                }
            }
        }

        /// <summary>与枚举顺序无关的列组合编码，仅用于指标完全相同时的稳定排序。</summary>
        private static long BuildTieBreak(ColumnDesc[] cols)
        {
            var codes = new long[cols.Length];
            for (int i = 0; i < cols.Length; i++) codes[i] = ColumnCode(cols[i]);
            Array.Sort(codes);
            long hash = 17;
            unchecked
            {
                for (int i = 0; i < codes.Length; i++) hash = hash * 1000003L + codes[i];
            }
            return hash;
        }

        private static long ColumnCode(ColumnDesc d)
        {
            switch (d.Kind)
            {
                case ArrangementKind.Quad:
                    return 1000000L + d.Suit * 100 + d.Rank;
                case ArrangementKind.Kan:
                    return 2000000L + d.Suit * 100 + d.Rank;
                case ArrangementKind.Run:
                    return 3000000L + d.Suit * 1000 + d.Ranks[0] * 100 + d.Ranks[1] * 10 + d.Ranks[2];
                case ArrangementKind.MixedChi:
                    int small = 0;
                    for (int i = 0; i < 3; i++) if (d.Suits[i] == 0) small++;
                    return 4000000L + small * 100 + d.Ranks[0];
                case ArrangementKind.Pair:
                    return 5000000L + d.Suit * 100 + d.Rank;
                default:
                    return 6000000L + d.Suit * 100 + d.Rank;
            }
        }

        /// <summary>成型牌型：胡数高优先；同胡数时列数多优先。</summary>
        private static int CompareComplete(Candidate a, Candidate b)
        {
            int c = b.Hu.CompareTo(a.Hu);
            if (c != 0) return c;
            c = b.MeldCount.CompareTo(a.MeldCount);
            if (c != 0) return c;
            c = a.ColumnCount.CompareTo(b.ColumnCount);
            if (c != 0) return c;
            return a.TieBreak.CompareTo(b.TieBreak);
        }

        /// <summary>部分牌型：列数（坎/列/招）多优先，其次胡数、对子数，再其次散牌少优先。</summary>
        private static int ComparePartial(Candidate a, Candidate b)
        {
            int c = b.MeldCount.CompareTo(a.MeldCount);
            if (c != 0) return c;
            c = b.Hu.CompareTo(a.Hu);
            if (c != 0) return c;
            c = b.PairCount.CompareTo(a.PairCount);
            if (c != 0) return c;
            c = a.SingleCount.CompareTo(b.SingleCount);
            if (c != 0) return c;
            c = a.ColumnCount.CompareTo(b.ColumnCount);
            if (c != 0) return c;
            return a.TieBreak.CompareTo(b.TieBreak);
        }

        private static string ColumnSignature(ColumnDesc d)
        {
            switch (d.Kind)
            {
                case ArrangementKind.Quad:
                    return "Q" + d.Suit + ":" + d.Rank.ToString("00");
                case ArrangementKind.Kan:
                    return "K" + d.Suit + ":" + d.Rank.ToString("00");
                case ArrangementKind.Pair:
                    return "P" + d.Suit + ":" + d.Rank.ToString("00");
                case ArrangementKind.Single:
                    return "S" + d.Suit + ":" + d.Rank.ToString("00");
                case ArrangementKind.Run:
                    return "R" + d.Suits[0] + ":" + d.Ranks[0].ToString("00") +
                           d.Ranks[1].ToString("00") + d.Ranks[2].ToString("00");
                case ArrangementKind.MixedChi:
                    return "M" + d.Suits[0] + d.Suits[1] + d.Suits[2] + ":" + d.Ranks[0].ToString("00");
                default:
                    return "?";
            }
        }

        // ================================================================
        // 生成展示方案
        // ================================================================

        private static HandArrangement Materialize(
            Candidate cand,
            Dictionary<int, List<CardInfo>> buckets,
            string title)
        {
            var arrangement = new HandArrangement
            {
                Title = title,
                Hu = cand.Hu,
                Complete = cand.Complete,
            };

            var pool = BuildPool(buckets);
            var sorted = new List<ColumnDesc>(cand.Columns);
            sorted.Sort(CompareDisplayOrder);
            foreach (var desc in sorted)
            {
                var column = MaterializeColumn(desc, pool);
                if (column.Cards.Count > 0) arrangement.Columns.Add(column);
            }

            PackColumns(arrangement.Columns);
            return arrangement;
        }

        private static HandArrangement BuildGreedy(
            Dictionary<int, List<CardInfo>> buckets,
            IList<CardInfo> valid)
        {
            var columns = new List<ColumnDesc>();
            var cnt = new int[2, 11];

            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (!buckets.TryGetValue(s * 100 + r, out var list) || list.Count == 0) continue;
                    int n = list.Count;
                    if (n >= 4)
                    {
                        columns.Add(ColumnDesc.Same(ArrangementKind.Quad, s, r, QuadHu(s, r)));
                        n -= 4;
                    }
                    if (n >= 3)
                    {
                        columns.Add(ColumnDesc.Same(ArrangementKind.Kan, s, r, KanHu(s, r)));
                        n -= 3;
                    }
                    cnt[s, r] = n;
                }
            }

            // 同点吃。
            for (int r = 1; r <= 10; r++)
            {
                while (cnt[0, r] >= 2 && cnt[1, r] >= 1)
                {
                    columns.Add(ColumnDesc.Chi(
                        ArrangementKind.MixedChi,
                        new[] { 0, 0, 1 },
                        new[] { r, r, r },
                        0));
                    cnt[0, r] -= 2;
                    cnt[1, r] -= 1;
                }
                while (cnt[0, r] >= 1 && cnt[1, r] >= 2)
                {
                    columns.Add(ColumnDesc.Chi(
                        ArrangementKind.MixedChi,
                        new[] { 0, 1, 1 },
                        new[] { r, r, r },
                        0));
                    cnt[0, r] -= 1;
                    cnt[1, r] -= 2;
                }
            }

            // 相连列。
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

                        columns.Add(ColumnDesc.Chi(
                            ArrangementKind.Run,
                            new[] { s, s, s },
                            hit,
                            RunHu(s, hit)));
                        cnt[s, hit[0]]--;
                        cnt[s, hit[1]]--;
                        cnt[s, hit[2]]--;
                    }
                }
            }

            // 对子。
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    if (cnt[s, r] != 2) continue;
                    columns.Add(ColumnDesc.Same(ArrangementKind.Pair, s, r, 0));
                    cnt[s, r] = 0;
                }
            }

            // 剩余散牌。
            for (int s = 0; s < 2; s++)
            {
                for (int r = 1; r <= 10; r++)
                {
                    while (cnt[s, r] > 0)
                    {
                        columns.Add(ColumnDesc.Same(ArrangementKind.Single, s, r, 0));
                        cnt[s, r]--;
                    }
                }
            }

            int hu = 0;
            int meldCount = 0;
            int pairCount = 0;
            int singleCount = 0;
            foreach (var d in columns)
            {
                hu += d.Hu;
                switch (d.Kind)
                {
                    case ArrangementKind.Quad:
                    case ArrangementKind.Kan:
                    case ArrangementKind.Run:
                    case ArrangementKind.MixedChi:
                        meldCount++;
                        break;
                    case ArrangementKind.Pair:
                        pairCount++;
                        break;
                    case ArrangementKind.Single:
                        singleCount++;
                        break;
                }
            }

            var cand = new Candidate
            {
                Columns = columns.ToArray(),
                ColumnCount = columns.Count,
                Hu = hu,
                MeldCount = meldCount,
                PairCount = pairCount,
                SingleCount = singleCount,
                Complete = singleCount == 0 && pairCount <= 1 && meldCount >= 1,
            };
            return Materialize(cand, buckets, "牌型整理");
        }

        private static HandArrangement BuildSorted(
            IList<CardInfo> cards,
            string title,
            Comparison<CardInfo> compare)
        {
            var ordered = new List<CardInfo>(cards);
            ordered.Sort(compare);

            var arrangement = new HandArrangement { Title = title, Hu = -1, Complete = false };
            for (int i = 0; i < ordered.Count; i += MaxPerSlot)
            {
                var column = new ArrangementColumn { Kind = ArrangementKind.Loose, Hu = 0 };
                for (int j = i; j < ordered.Count && j < i + MaxPerSlot; j++)
                    column.Cards.Add(ordered[j]);
                arrangement.Columns.Add(column);
            }
            return arrangement;
        }

        private static int CompareRankAsc(CardInfo a, CardInfo b)
        {
            int c = a.Rank.CompareTo(b.Rank);
            if (c != 0) return c;
            c = a.Suit.CompareTo(b.Suit);
            if (c != 0) return c;
            return a.Id.CompareTo(b.Id);
        }

        private static int CompareRankDesc(CardInfo a, CardInfo b)
        {
            return CompareRankAsc(b, a);
        }

        private static int CompareSuitThenRank(CardInfo a, CardInfo b)
        {
            int c = a.Suit.CompareTo(b.Suit);
            if (c != 0) return c;
            c = a.Rank.CompareTo(b.Rank);
            if (c != 0) return c;
            return a.Id.CompareTo(b.Id);
        }

        private static int CompareRedFirst(CardInfo a, CardInfo b)
        {
            int ra = IsRedRank(a.Rank) ? 0 : 1;
            int rb = IsRedRank(b.Rank) ? 0 : 1;
            int c = ra.CompareTo(rb);
            if (c != 0) return c;
            return CompareRankAsc(a, b);
        }

        private static bool AddUnique(List<HandArrangement> result, HashSet<string> seen, HandArrangement arrangement)
        {
            if (arrangement == null || arrangement.Columns.Count == 0) return false;
            string key = LayoutKey(arrangement);
            if (!seen.Add(key)) return false;
            result.Add(arrangement);
            return true;
        }

        private static string LayoutKey(HandArrangement arrangement)
        {
            var sb = new StringBuilder();
            foreach (var column in arrangement.Columns)
            {
                sb.Append('[');
                foreach (var card in column.Cards)
                {
                    if (card == null) continue;
                    sb.Append(card.Suit).Append(':').Append(card.Rank).Append(',');
                }
                sb.Append(']');
            }
            return sb.ToString();
        }

        private static string CandidateTitle(Candidate cand)
        {
            if (cand.Complete) return cand.Hu > 0 ? "牌型 " + cand.Hu + "胡" : "成型牌型";
            if (cand.MeldCount > 0)
                return cand.Hu > 0 ? "牌型 " + cand.MeldCount + "列 " + cand.Hu + "胡" : "牌型 " + cand.MeldCount + "列";
            if (cand.PairCount > 0) return "对子牌型";
            return "散牌牌型";
        }

        private static int CompareDisplayOrder(ColumnDesc a, ColumnDesc b)
        {
            int ga = DisplayGroup(a.Kind);
            int gb = DisplayGroup(b.Kind);
            if (ga != gb) return ga.CompareTo(gb);

            int fa = MinFaceCode(a);
            int fb = MinFaceCode(b);
            if (fa != fb) return fa.CompareTo(fb);

            int ka = KindOrder(a.Kind);
            int kb = KindOrder(b.Kind);
            if (ka != kb) return ka.CompareTo(kb);

            return string.CompareOrdinal(ColumnSignature(a), ColumnSignature(b));
        }

        private static int DisplayGroup(ArrangementKind kind)
        {
            switch (kind)
            {
                case ArrangementKind.Quad:
                case ArrangementKind.Kan:
                case ArrangementKind.Run:
                case ArrangementKind.MixedChi:
                    return 0;
                case ArrangementKind.Pair:
                    return 1;
                case ArrangementKind.Single:
                    return 2;
                default:
                    return 3;
            }
        }

        private static int KindOrder(ArrangementKind kind)
        {
            switch (kind)
            {
                case ArrangementKind.Quad: return 0;
                case ArrangementKind.Kan: return 1;
                case ArrangementKind.Run: return 2;
                case ArrangementKind.MixedChi: return 3;
                case ArrangementKind.Pair: return 4;
                case ArrangementKind.Single: return 5;
                default: return 6;
            }
        }

        private static int MinFaceCode(ColumnDesc d)
        {
            if (d.Kind == ArrangementKind.Run || d.Kind == ArrangementKind.MixedChi)
            {
                int suit = 1;
                int rank = 10;
                for (int i = 0; i < 3; i++)
                {
                    if (d.Suits[i] < suit || (d.Suits[i] == suit && d.Ranks[i] < rank))
                    {
                        suit = d.Suits[i];
                        rank = d.Ranks[i];
                    }
                }
                return suit * 100 + rank;
            }
            return d.Suit * 100 + d.Rank;
        }

        private static Dictionary<int, Queue<CardInfo>> BuildPool(Dictionary<int, List<CardInfo>> buckets)
        {
            var pool = new Dictionary<int, Queue<CardInfo>>(buckets.Count);
            foreach (var pair in buckets) pool[pair.Key] = new Queue<CardInfo>(pair.Value);
            return pool;
        }

        private static ArrangementColumn MaterializeColumn(
            ColumnDesc desc,
            Dictionary<int, Queue<CardInfo>> pool)
        {
            var column = new ArrangementColumn { Kind = desc.Kind, Hu = desc.Hu };
            if (desc.Kind == ArrangementKind.Run || desc.Kind == ArrangementKind.MixedChi)
            {
                for (int i = 0; i < 3; i++)
                {
                    var card = TakeFromPool(pool, desc.Suits[i], desc.Ranks[i]);
                    if (card != null) column.Cards.Add(card);
                }
                return column;
            }

            int count;
            switch (desc.Kind)
            {
                case ArrangementKind.Quad: count = 4; break;
                case ArrangementKind.Kan: count = 3; break;
                case ArrangementKind.Pair: count = 2; break;
                default: count = 1; break;
            }
            for (int i = 0; i < count; i++)
            {
                var card = TakeFromPool(pool, desc.Suit, desc.Rank);
                if (card != null) column.Cards.Add(card);
            }
            return column;
        }

        private static CardInfo TakeFromPool(Dictionary<int, Queue<CardInfo>> pool, int suit, int rank)
        {
            if (pool.TryGetValue(suit * 100 + rank, out var queue) && queue.Count > 0) return queue.Dequeue();
            return null;
        }

        /// <summary>列数超过 HandView 上限时，把散牌/对子等小列合并，尽量不拆散坎/列/招。</summary>
        private static void PackColumns(List<ArrangementColumn> columns)
        {
            while (columns.Count > MaxSlots)
            {
                int bestI = -1;
                int bestJ = -1;
                int bestScore = int.MaxValue;
                for (int i = columns.Count - 1; i >= 0; i--)
                {
                    for (int j = i - 1; j >= 0; j--)
                    {
                        int total = columns[i].Cards.Count + columns[j].Cards.Count;
                        if (total > MaxPerSlot) continue;

                        bool looseI = IsPackable(columns[i].Kind);
                        bool looseJ = IsPackable(columns[j].Kind);
                        if (!looseI && !looseJ) continue;

                        int score = total + (looseI ? 0 : 4) + (looseJ ? 0 : 4);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestI = i;
                            bestJ = j;
                        }
                    }
                }

                if (bestI < 0) break;

                var target = columns[bestJ];
                var moved = columns[bestI];
                target.Cards.AddRange(moved.Cards);
                target.Kind = ArrangementKind.Loose;
                target.Hu = 0;
                columns.RemoveAt(bestI);
            }
        }

        private static bool IsPackable(ArrangementKind kind)
        {
            return kind == ArrangementKind.Single || kind == ArrangementKind.Pair || kind == ArrangementKind.Loose;
        }

        // ================================================================
        // 胡数
        // ================================================================

        /// <summary>
        /// 识别一列牌当前组成的牌型并返回胡数：
        /// 坎/招按牌面查表，相连列只算一二三与二七十，对子、同点混吃、散牌列均为 0 胡。
        /// </summary>
        public static int EvaluateColumnHu(IList<CardInfo> cards)
        {
            if (cards == null || cards.Count == 0) return 0;
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card == null || card.Rank < 1 || card.Rank > 10 || card.Suit < 0 || card.Suit > 1) return 0;
            }

            int n = cards.Count;
            if (n == 3)
            {
                var a = cards[0];
                var b = cards[1];
                var c = cards[2];

                // 三张同面：坎。
                if (a.Suit == b.Suit && a.Suit == c.Suit && a.Rank == b.Rank && a.Rank == c.Rank)
                    return KanHu(a.Suit, a.Rank);

                // 同大小写的相连三张 / 二七十。
                if (a.Suit == b.Suit && a.Suit == c.Suit)
                {
                    int r0 = a.Rank;
                    int r1 = b.Rank;
                    int r2 = c.Rank;
                    if (r0 > r1) { int t = r0; r0 = r1; r1 = t; }
                    if (r1 > r2) { int t = r1; r1 = r2; r2 = t; }
                    if (r0 > r1) { int t = r0; r0 = r1; r1 = t; }
                    for (int p = 0; p < RunPatterns.Length; p++)
                    {
                        var ranks = RunPatterns[p];
                        if (ranks[0] == r0 && ranks[1] == r1 && ranks[2] == r2)
                            return RunHu(a.Suit, ranks);
                    }
                }

                // 同点混吃、对子 + 单张等均为 0 胡。
                return 0;
            }

            if (n == 4)
            {
                var a = cards[0];
                bool same = true;
                for (int i = 1; i < n; i++)
                {
                    if (cards[i].Suit != a.Suit || cards[i].Rank != a.Rank)
                    {
                        same = false;
                        break;
                    }
                }
                return same ? QuadHu(a.Suit, a.Rank) : 0;
            }

            // 单张、对子以及不成牌型的散牌列都记 0 胡。
            return 0;
        }

        private static bool IsRedRank(int rank)
        {
            return rank == 2 || rank == 7 || rank == 10;
        }

        private static int KanHu(int suit, int rank)
        {
            return MeldHu(0, suit, rank);
        }

        private static int QuadHu(int suit, int rank)
        {
            // 手牌中四张同面按招计胡（与结算摊牌 HandRevealLayout 的口径一致）。
            return MeldHu(1, suit, rank);
        }

        /// <summary>坎/招/垅胡数：黑小 6/9/12，黑大 9/12/15，红小 9/12/15，红大 12/15/18。</summary>
        private static int MeldHu(int kindIndex, int suit, int rank)
        {
            bool red = IsRedRank(rank);
            int[] table;
            if (red) table = suit == 1 ? new[] { 12, 15, 18 } : new[] { 9, 12, 15 };
            else table = suit == 1 ? new[] { 9, 12, 15 } : new[] { 6, 9, 12 };
            return table[kindIndex];
        }

        /// <summary>相连列胡数：小一二三 3、大壹贰叁 6、小二七十 6、大贰柒拾 9，其余 0 胡。</summary>
        private static int RunHu(int suit, int[] ranks)
        {
            int r0 = ranks[0];
            int r1 = ranks[1];
            int r2 = ranks[2];
            if (r0 > r1) { int t = r0; r0 = r1; r1 = t; }
            if (r1 > r2) { int t = r1; r1 = r2; r2 = t; }
            if (r0 > r1) { int t = r0; r0 = r1; r1 = t; }

            bool upper = suit == 1;
            if (r0 == 2 && r1 == 7 && r2 == 10) return upper ? 9 : 6;
            if (r0 == 1 && r1 == 2 && r2 == 3) return upper ? 6 : 3;
            return 0;
        }
    }
}
