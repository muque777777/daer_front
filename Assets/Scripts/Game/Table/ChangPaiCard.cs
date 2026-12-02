using System;
using System.Collections.Generic;
using ChangPai.Proto;

namespace ChangPai.Game
{
    /// <summary>长牌点数：一~十。</summary>
    public enum ChangPaiRank
    {
        Yi = 1,
        Er = 2,
        San = 3,
        Si = 4,
        Wu = 5,
        Liu = 6,
        Qi = 7,
        Ba = 8,
        Jiu = 9,
        Shi = 10,
    }

    /// <summary>长牌写法：小写 / 大写。</summary>
    public enum ChangPaiCase
    {
        Small = 0,
        Large = 1,
    }

    /// <summary>字牌颜色：二、七、十固定红，其余黑。</summary>
    public enum ChangPaiColor
    {
        Black = 0,
        Red = 1,
    }

    /// <summary>
    /// 长牌牌模型：一~十各两种写法、每种 4 张，共 80 张。
    /// 协议 CardInfo 复用字段：Rank=1~10；Suit=0 小写、1 大写。
    /// 二、七、十不分大小写均为红色，其余为黑色。
    /// </summary>
    public readonly struct ChangPaiCard
    {
        public const int CopiesPerFace = 4;
        public const int FaceCount = 20;
        public const int DeckSize = FaceCount * CopiesPerFace;

        private static readonly Dictionary<int, CardInfo> _byId = new Dictionary<int, CardInfo>(DeckSize);

        /// <summary>按 Id 从标准 80 张牌里取 CardInfo；用于牌河渲染等只有 Id 没有 CardInfo 数据的场景。</summary>
        public static CardInfo GetById(int id)
        {
            if (_byId.Count == 0)
            {
                // 懒加载：第一次调用时构造字典
                CreateDeck();
            }
            _byId.TryGetValue(id, out var info);
            return info;
        }

        private static readonly string[] SmallTexts =
        {
            "一", "二", "三", "四", "五", "六", "七", "八", "九", "十",
        };

        private static readonly string[] LargeTexts =
        {
            "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖", "拾",
        };

        public readonly int Id;
        public readonly ChangPaiRank Rank;
        public readonly ChangPaiCase Case;

        public ChangPaiCard(int id, ChangPaiRank rank, ChangPaiCase cardCase)
        {
            Id = id;
            Rank = rank;
            Case = cardCase;
        }

        public bool IsRed => IsRedRank(Rank);

        public ChangPaiColor Color => IsRed ? ChangPaiColor.Red : ChangPaiColor.Black;

        /// <summary>牌面文字：小写“一二三…”，大写“壹贰叁…”。</summary>
        public string Text
        {
            get
            {
                int index = (int)Rank - 1;
                if (index < 0 || index >= SmallTexts.Length) return "?";
                return Case == ChangPaiCase.Small ? SmallTexts[index] : LargeTexts[index];
            }
        }

        public static bool IsRedRank(ChangPaiRank rank)
        {
            return rank == ChangPaiRank.Er || rank == ChangPaiRank.Qi || rank == ChangPaiRank.Shi;
        }

        public static bool TryFrom(CardInfo info, out ChangPaiCard card)
        {
            if (info == null || info.Rank < 1 || info.Rank > 10)
            {
                card = default;
                return false;
            }

            var rank = (ChangPaiRank)info.Rank;
            var cardCase = info.Suit == (int)ChangPaiCase.Large ? ChangPaiCase.Large : ChangPaiCase.Small;
            card = new ChangPaiCard(info.Id, rank, cardCase);
            return true;
        }

        public CardInfo ToCardInfo()
        {
            return new CardInfo
            {
                Id = Id,
                Rank = (int)Rank,
                Suit = (int)Case,
                Wild = false,
            };
        }

        /// <summary>生成一副完整的 80 张长牌，同时填充全局 Id 字典。</summary>
        public static List<CardInfo> CreateDeck()
        {
            var deck = new List<CardInfo>(DeckSize);
            int id = 1;

            for (int rank = 1; rank <= 10; rank++)
            {
                for (int cardCase = 0; cardCase <= 1; cardCase++)
                {
                    for (int copy = 0; copy < CopiesPerFace; copy++)
                    {
                        var info = new CardInfo
                        {
                            Id = id,
                            Rank = rank,
                            Suit = cardCase,
                            Wild = false,
                        };
                        deck.Add(info);
                        _byId[id] = info;
                        id++;
                    }
                }
            }

            return deck;
        }

        public static void Shuffle<T>(IList<T> list, Random random)
        {
            if (list == null || random == null) return;

            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                T temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }

        /// <summary>理牌排序：先按点数，再按小写/大写。</summary>
        public static int Compare(ChangPaiCard a, ChangPaiCard b)
        {
            int rank = ((int)a.Rank).CompareTo((int)b.Rank);
            return rank != 0 ? rank : ((int)a.Case).CompareTo((int)b.Case);
        }
    }
}
