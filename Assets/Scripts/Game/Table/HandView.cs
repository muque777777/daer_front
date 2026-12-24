using System;
using System.Collections;
using System.Collections.Generic;
using ChangPai.Proto;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 手牌视图：动态竖牌位（slot），每竖最多 4 张牌竖直叠排。
    ///
    /// 核心规则：
    ///   1. slot 内牌从上到下紧密堆叠，不留空隙，最下面那张的 bottom 贴安全线
    ///   2. 空 slot 自动移除，非空 slot 水平居中（slot 数量 = ceil(总牌数/4)，最多 9）
    ///   3. 支持拖牌跨 slot 移动：拖到目标 slot → 插入到该 slot 顶部
    ///   4. 拖走某张后，原 slot 内剩余牌自动上补，不留空隙
    ///   5. 拖过 playLine 松手 → 出牌
    ///
    /// 坐标系：所有坐标都是 handRoot 的 localPosition（handRoot 的 pivot 在底部中心）
    ///   - AvatarBottomY = 0  ← 头像框顶端，牌的 bottom 不能低于这里
    ///   - y 轴向上为正
    /// </summary>
    public sealed class HandView : MonoBehaviour
    {
        // ================ 序列化字段（Inspector 里可配置） ================

        [Header("References")]
        [SerializeField] private RectTransform handRoot;
        [SerializeField] private CardView cardPrefab;
        [FormerlySerializedAs("playZone")]
        [SerializeField] private RectTransform playLine;
        [SerializeField] private RectTransform deckAnchor;
        [SerializeField] private GameObject playHint;

        [Header("Layout Constants")]
        [Tooltip("单张牌宽度（与 Card.prefab 的 SizeDelta.x 保持一致）")]
        [SerializeField] private float cardWidth = 60f;
        [Tooltip("单张牌高度")]
        [SerializeField] private float cardHeight = 171f;
        [Tooltip("每张叠排的垂直间距（小于牌高才有叠排效果）")]
        [SerializeField] private float stackOffsetY = 50f;
        [Tooltip("每竖最多几张")]
        [SerializeField] private int maxPerSlot = 4;
        [Tooltip("slot 之间的水平间距（= cardWidth 时相邻紧挨、互不遮挡）")]
        [SerializeField] private float slotSpacing = 60f;
        [Tooltip("安全线：最下面那张牌的 bottom 不能低于这个值（handRoot 本地 y）")]
        [SerializeField] private float avatarBottomY = 0f;
        [Tooltip("按 cardWidth:cardHeight 反推牌节点宽高（对方 min 档牌面比例不同，开启后按目标宽高显示、不拉伸）")]
        [SerializeField] private bool fitCardAspect = false;

        [Header("Drag Visuals")]
        [SerializeField] private float dragScale = 1.12f;
        [SerializeField] private float dragLiftY = 30f;

        [Header("Responsive")]
        [Tooltip("手牌左右安全边距（竖排多到超出屏幕时整体等比缩小）")]
        [SerializeField] private float screenSideMargin = 16f;

        [Header("Mode")]
        [Tooltip("只读展示（结算摊牌）：不订阅拖拽、不可交互")]
        [SerializeField] private bool interactive = true;

        [Tooltip("牌面图集档位：自己的手牌用 Mid，别人的手牌用 Min")]
        [SerializeField] private CardView.FaceSize faceSize = CardView.FaceSize.Mid;

        /// <summary>切换本手牌区使用的牌面图集（需在生成牌之前调用）。</summary>
        public void SetFaceSize(CardView.FaceSize size)
        {
            faceSize = size;
        }

        // ================ 运行时状态 ================

        private readonly List<CardView> _views = new List<CardView>();

        // _activeSlots 里每项是一个非空 slot 的牌列表
        // 列表内 index 0 = slot 里最上面那张（y 最大），index 最大 = 最下面那张（y 最小，贴安全线）
        private readonly List<List<CardView>> _activeSlots = new List<List<CardView>>();

        private readonly Dictionary<CardView, int> _cardSlot = new Dictionary<CardView, int>();
        private readonly HashSet<CardView> _dragging = new HashSet<CardView>();

        // ================ 事件 ================

        public event Action<List<CardInfo>> PlayRequested;

        // ================ Lazy 属性 ================

        private RectTransform Root => handRoot != null ? handRoot : (handRoot = transform as RectTransform);

        private void Awake()
        {
            if (handRoot == null) handRoot = transform as RectTransform;
            if (playHint != null) playHint.SetActive(false);
        }

        // ================================================================
        // 坐标公式（Runtime Numeric Proof）
        // ================================================================
        //
        // 给定: 某个 slot 有 count 张牌
        // 约束: 最下面那张的 bottom >= avatarBottomY
        //  即: (最下面那张的 center_y) - cardHeight/2 >= avatarBottomY
        //  所以: 最下面 center_y = avatarBottomY + cardHeight/2
        //
        // 第 i 张牌 (0-indexed, 0=最上面, count-1=最下面):
        //   center_y = avatarBottomY + cardHeight/2 + (count - 1 - i) * stackOffsetY
        //   等价于:
        //   center_y = topY - i * stackOffsetY, 其中 topY = avatarBottomY + cardHeight/2 + (count-1) * stackOffsetY
        //
        // x 坐标: 所有 active slot 水平居中
        //   totalWidth = (_activeSlots.Count - 1) * slotSpacing
        //   slotX(slotIdx) = -totalWidth/2 + slotIdx * slotSpacing
        // ================================================================

        private float TopYForSlot(int cardCount)
        {
            if (cardCount <= 0) return 0f;
            return avatarBottomY + cardHeight * 0.5f + (cardCount - 1) * stackOffsetY;
        }

        private float SlotX(int slotIdx)
        {
            if (_activeSlots.Count <= 1) return 0f;
            float totalWidth = (_activeSlots.Count - 1) * slotSpacing;
            return -totalWidth * 0.5f + slotIdx * slotSpacing;
        }

        // ================================================================
        // Apply / Sort
        // ================================================================

        public void ApplyCards(IList<CardInfo> cards)
        {
            Debug.Log($"[Hand] ApplyCards count={(cards != null ? cards.Count : -1)} root={(Root != null)} prefab={(cardPrefab != null)} views={_views.Count} active={gameObject.activeInHierarchy}");
            if (Root == null || cardPrefab == null) return;
            if (cards == null) cards = Array.Empty<CardInfo>();

            // 牌节点按 Id 复用，重排手牌时先去掉上一局留下的胡牌张红框。
            foreach (var view in _views) if (view != null) view.SetWinFrame(false);

            // 标记要保留的牌
            var incoming = new Dictionary<int, CardInfo>();
            foreach (var info in cards) if (info != null) incoming[info.Id] = info;

            // 移除过期的 CardView
            for (int i = _views.Count - 1; i >= 0; i--)
            {
                var view = _views[i];
                if (view != null && view.Data != null && incoming.ContainsKey(view.Data.Id)) continue;
                _views.RemoveAt(i);
                if (view != null) Destroy(view.gameObject);
            }

            // 创建新的 CardView
            var created = new List<CardView>();
            foreach (var info in cards)
            {
                if (info == null) continue;
                bool exists = false;
                foreach (var v in _views) if (v != null && v.Data != null && v.Data.Id == info.Id) { exists = true; break; }
                if (exists) continue;
                var view = CreateView(info);
                _views.Add(view);
                created.Add(view);
            }

            RebuildSlotsFromScratch();
            LayoutAll(true);
            if (created.Count > 0)
            {
                var probe = created[0];
                Debug.Log($"[Hand] created={created.Count} firstSize={probe.Rect.sizeDelta} baseScale={probe.BaseScale:0.000} pos={probe.Rect.anchoredPosition} rootScale={Root.localScale} rootRect={Root.rect}");
                StartCoroutine(DealRoutine(created));
            }
        }

        /// <summary>高亮服务端推荐的出牌（按点数/花色匹配，传 null 或空集合清除）。</summary>
        public void SetRecommendedCards(IList<CardInfo> cards)
        {
            foreach (var view in _views)
            {
                if (view == null || view.Data == null)
                {
                    view?.SetRecommended(false);
                    continue;
                }

                bool recommended = false;
                if (cards != null)
                {
                    foreach (var card in cards)
                    {
                        if (card == null || card.Rank != view.Data.Rank || card.Suit != view.Data.Suit) continue;
                        recommended = true;
                        break;
                    }
                }
                view.SetRecommended(recommended);
            }
        }

        /// <summary>
        /// 本地理牌：随机选择「按牌型分组」或「按点数排序」重排手牌。
        /// 只改变 UI 展示顺序，不与服务器交互；保证每次点击后顺序都会变化。
        /// </summary>
        public void ArrangeRandomly()
        {
            if (_views.Count < 2) return;

            var current = new List<CardView>(_views);
            bool usePattern = UnityEngine.Random.value < 0.5f;

            var ordered = usePattern ? BuildPatternOrder(current) : BuildRankOrder(current);
            if (SameOrder(current, ordered))
            {
                usePattern = !usePattern;
                ordered = usePattern ? BuildPatternOrder(current) : BuildRankOrder(current);
            }

            // 两种顺序都与当前一致时整体轮转一位，保证界面仍有变化
            if (SameOrder(current, ordered) && ordered.Count > 1)
            {
                var first = ordered[0];
                ordered.RemoveAt(0);
                ordered.Add(first);
            }

            _views.Clear();
            _views.AddRange(ordered);
            RefillSlotsInViewOrder();
            LayoutAll(false);

            Debug.Log($"[Hand] 理牌方式={(usePattern ? "牌型" : "点数")}");
        }

        private static bool SameOrder(List<CardView> a, List<CardView> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        private static List<CardView> BuildRankOrder(List<CardView> views)
        {
            var ordered = new List<CardView>(views);
            ordered.Sort((a, b) =>
            {
                if (a?.Data == null || b?.Data == null) return 0;
                int rankCompare = a.Data.Rank.CompareTo(b.Data.Rank);
                return rankCompare != 0 ? rankCompare : a.Data.Suit.CompareTo(b.Data.Suit);
            });
            return ordered;
        }

        // 合法相连列：1-2-3 到 8-9-10，以及二七十
        private static readonly int[][] RunPatterns =
        {
            new[] { 1, 2, 3 }, new[] { 2, 3, 4 }, new[] { 3, 4, 5 }, new[] { 4, 5, 6 },
            new[] { 5, 6, 7 }, new[] { 6, 7, 8 }, new[] { 7, 8, 9 }, new[] { 8, 9, 10 },
            new[] { 2, 7, 10 },
        };

        /// <summary>按牌型分组：招/垅 → 碰/坎 → 同点吃 → 顺子 → 对子 → 单张。</summary>
        private static List<CardView> BuildPatternOrder(List<CardView> views)
        {
            var bucket = new List<CardView>[2, 11];
            for (int suit = 0; suit < 2; suit++)
                for (int rank = 1; rank <= 10; rank++)
                    bucket[suit, rank] = new List<CardView>();

            foreach (var view in views)
            {
                if (view?.Data == null) continue;
                int suit = view.Data.Suit == (int)ChangPaiCase.Large ? 1 : 0;
                int rank = Mathf.Clamp(view.Data.Rank, 1, 10);
                bucket[suit, rank].Add(view);
            }

            var groups = new List<List<CardView>>();

            Func<int, int, int, List<CardView>> take = (suit, rank, count) =>
            {
                var group = new List<CardView>(count);
                var list = bucket[suit, rank];
                for (int i = 0; i < list.Count && group.Count < count; i++)
                {
                    if (list[i] == null) continue;
                    group.Add(list[i]);
                    list[i] = null;
                }
                return group;
            };

            Func<int, int, int> remain = (suit, rank) =>
            {
                int n = 0;
                foreach (var v in bucket[suit, rank]) if (v != null) n++;
                return n;
            };

            // 招 / 垅：4 张相同
            for (int suit = 0; suit < 2; suit++)
                for (int rank = 1; rank <= 10; rank++)
                    while (remain(suit, rank) >= 4)
                        groups.Add(take(suit, rank, 4));

            // 碰 / 坎：3 张相同
            for (int suit = 0; suit < 2; suit++)
                for (int rank = 1; rank <= 10; rank++)
                    while (remain(suit, rank) >= 3)
                        groups.Add(take(suit, rank, 3));

            // 同点吃：同点数大小写组合（2 小 1 大 / 1 小 2 大）
            for (int rank = 1; rank <= 10; rank++)
            {
                while (remain(0, rank) >= 2 && remain(1, rank) >= 1)
                {
                    var group = take(0, rank, 2);
                    group.AddRange(take(1, rank, 1));
                    groups.Add(group);
                }
                while (remain(0, rank) >= 1 && remain(1, rank) >= 2)
                {
                    var group = take(0, rank, 1);
                    group.AddRange(take(1, rank, 2));
                    groups.Add(group);
                }
            }

            // 吃：同大小写的顺子（含二七十）
            for (int suit = 0; suit < 2; suit++)
            {
                foreach (var pattern in RunPatterns)
                {
                    while (remain(suit, pattern[0]) >= 1 &&
                           remain(suit, pattern[1]) >= 1 &&
                           remain(suit, pattern[2]) >= 1)
                    {
                        var group = take(suit, pattern[0], 1);
                        group.AddRange(take(suit, pattern[1], 1));
                        group.AddRange(take(suit, pattern[2], 1));
                        groups.Add(group);
                    }
                }
            }

            // 对子
            for (int suit = 0; suit < 2; suit++)
                for (int rank = 1; rank <= 10; rank++)
                    while (remain(suit, rank) >= 2)
                        groups.Add(take(suit, rank, 2));

            // 单张
            for (int suit = 0; suit < 2; suit++)
                for (int rank = 1; rank <= 10; rank++)
                    foreach (var view in bucket[suit, rank])
                        if (view != null) groups.Add(new List<CardView> { view });

            var ordered = new List<CardView>(views.Count);
            foreach (var group in groups)
            {
                group.Sort((a, b) =>
                {
                    if (a?.Data == null || b?.Data == null) return 0;
                    int rankCompare = a.Data.Rank.CompareTo(b.Data.Rank);
                    return rankCompare != 0 ? rankCompare : a.Data.Suit.CompareTo(b.Data.Suit);
                });
                ordered.AddRange(group);
            }

            // 兜底：无数据的视图也要保留，避免从 _views 中丢失
            foreach (var view in views)
                if (!ordered.Contains(view)) ordered.Add(view);

            return ordered;
        }

        /// <summary>
        /// 按 _views 当前顺序，把牌重新填入现有 _activeSlots（slot 数量不变）。
        /// 用于理牌：保留用户手动创建的竖排数量和位置，只换竖排里的牌。
        /// </summary>
        private void RefillSlotsInViewOrder()
        {
            // 记录每个 slot 当前的牌数，保持容量
            var slotCounts = new int[_activeSlots.Count];
            for (int i = 0; i < _activeSlots.Count; i++)
                slotCounts[i] = _activeSlots[i].Count;

            // 清空所有 slot
            foreach (var list in _activeSlots) list.Clear();
            _cardSlot.Clear();

            // 按 _views 顺序填入
            int viewIdx = 0;
            for (int s = 0; s < _activeSlots.Count; s++)
            {
                int count = slotCounts[s];
                for (int i = 0; i < count && viewIdx < _views.Count; i++, viewIdx++)
                {
                    var view = _views[viewIdx];
                    if (view == null) { i--; continue; }
                    _activeSlots[s].Add(view);
                    _cardSlot[view] = s;
                }
            }

            // 把剩余的牌（如果有）填到还有空间的 slot
            for (int s = 0; s < _activeSlots.Count && viewIdx < _views.Count; s++)
            {
                while (_activeSlots[s].Count < maxPerSlot && viewIdx < _views.Count)
                {
                    var view = _views[viewIdx++];
                    if (view == null) continue;
                    _activeSlots[s].Add(view);
                    _cardSlot[view] = s;
                }
            }
        }

        // ================================================================
        // slot 分配
        // ================================================================

        /// <summary>
        /// 从头重建 slot：先算需要多少 slot，再从中间往两边填牌。
        /// 只在初始化 / 理牌 / 出牌后调用。
        /// </summary>
        private void RebuildSlotsFromScratch()
        {
            _activeSlots.Clear();
            _cardSlot.Clear();

            if (_views.Count == 0) return;

            // slot 数量：每竖最多 maxPerSlot 张，总数 / maxPerSlot 向上取整
            int needed = Mathf.CeilToInt((float)_views.Count / maxPerSlot);
            needed = Mathf.Clamp(needed, 1, MaxSlots);

            for (int i = 0; i < needed; i++) _activeSlots.Add(new List<CardView>());

            // 从中间往两边填
            int[] fillOrder = BuildCenterOutOrder(needed);
            int fillIdx = 0;

            foreach (var view in _views)
            {
                if (view == null) continue;

                int attempts = 0;
                while (_activeSlots[fillOrder[fillIdx]].Count >= maxPerSlot && attempts < needed)
                {
                    fillIdx = (fillIdx + 1) % needed;
                    attempts++;
                }

                int target = fillOrder[fillIdx];
                _activeSlots[target].Add(view); // Add 到末尾 → 最下面（因为最后画 y 最小）
                _cardSlot[view] = target;

                if (_activeSlots[target].Count >= maxPerSlot)
                    fillIdx = (fillIdx + 1) % needed;
            }

            // 空 slot 移除
            _activeSlots.RemoveAll(s => s.Count == 0);
        }

        /// <summary>
        /// 根据当前 _activeSlots 状态更新 _cardSlot 映射。
        /// 在 CompactSlots（非重建）之后调用。
        /// </summary>
        private void RebuildCardSlotMapping()
        {
            _cardSlot.Clear();
            for (int i = 0; i < _activeSlots.Count; i++)
                foreach (var view in _activeSlots[i])
                    _cardSlot[view] = i;
        }

        /// <summary>
        /// 从中间向外的填充顺序。
        /// </summary>
        private static int[] BuildCenterOutOrder(int n)
        {
            var result = new int[n];
            int idx;
            int left, right;

            if (n % 2 == 1)
            {
                result[0] = n / 2;
                left = n / 2 - 1;
                right = n / 2 + 1;
                idx = 1;
            }
            else
            {
                result[0] = n / 2 - 1;
                result[1] = n / 2;
                left = n / 2 - 2;
                right = n / 2 + 1;
                idx = 2;
            }

            bool takeLeft = true;
            while (left >= 0 || right < n)
            {
                if (takeLeft && left >= 0) { result[idx++] = left--; takeLeft = false; }
                else if (!takeLeft && right < n) { result[idx++] = right++; takeLeft = true; }
                else takeLeft = !takeLeft;
            }
            return result;
        }

        // ================================================================
        // Create
        // ================================================================

        private CardView CreateView(CardInfo info)
        {
            var view = Instantiate(cardPrefab, Root);
            view.name = $"Card_{info.Id}";

            // 牌面比例和预制件不同时，按 cardWidth:cardHeight 改写牌节点高度：
            // 之后按宽度统一缩放，显示出来的尺寸正好是 cardWidth × cardHeight，图片不会被拉伸。
            if (fitCardAspect)
            {
                var size = view.Rect.sizeDelta;
                view.Rect.sizeDelta = new Vector2(size.x, size.x * cardHeight / Mathf.Max(1f, cardWidth));
            }

            view.BaseScale = cardWidth / Mathf.Max(1f, view.Rect.sizeDelta.x);
            view.SetFaceSize(faceSize);
            view.Bind(info);

            if (interactive)
            {
                view.DragStarted += OnDragStarted;
                view.Dragging += OnDragging;
                view.DragEnded += OnDragEnded;
            }
            else
            {
                var group = view.GetComponent<CanvasGroup>();
                if (group != null)
                {
                    group.blocksRaycasts = false;
                    group.interactable = false;
                }
            }
            return view;
        }

        /// <summary>
        /// 只读展示一副手牌（结算摊牌）：按自己的手牌布局立即排好，
        /// 不播发牌动画、不响应拖拽；传空集合即清空。
        /// </summary>
        public void ShowStatic(IList<CardInfo> cards)
        {
            if (Root == null || cardPrefab == null) return;
            if (cards == null) cards = Array.Empty<CardInfo>();

            ClearRevealLabels();
            bool same = cards.Count == _views.Count;
            if (same)
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    var view = _views[i];
                    if (cards[i] == null || view == null || view.Data == null ||
                        view.Data.Id != cards[i].Id)
                    {
                        same = false;
                        break;
                    }
                }
            }
            if (!same)
            {
                for (int i = _views.Count - 1; i >= 0; i--)
                {
                    var view = _views[i];
                    _views.RemoveAt(i);
                    if (view != null) Destroy(view.gameObject);
                }

                foreach (var info in cards)
                {
                    if (info == null) continue;
                    _views.Add(CreateView(info));
                }
            }

            RebuildSlotsFromScratch();
            LayoutAll(true);

            // 牌节点的 pivot 在牌底，而 LayoutAll 的纵向坐标按牌中心计算，
            // 最下面一张会高出容器底边半个牌高；结算摊牌需贴着下边框，这里整体下移补偿。
            float bottomFix = -cardHeight * 0.5f;
            foreach (var view in _views)
            {
                if (view == null) continue;
                view.Rect.anchoredPosition += new Vector2(0f, bottomFix);
            }
        }

        // ================================================================
        // 结算摊牌：按拆好的列展示
        // ================================================================

        /// <summary>列内相邻两张错开的高度（占牌高比例）：保证每张牌的字都露出来。</summary>
        private const float RevealStackRatio = 0.6f;
        /// <summary>列底胡数标签的高度。</summary>
        private const float RevealLabelHeight = 20f;
        /// <summary>胡牌张不在列底时，与下方那张牌之间额外留出的空隙。</summary>
        private const float RevealWinGap = 10f;

        private readonly List<GameObject> _revealLabels = new List<GameObject>();
        private readonly List<int> _revealWinIndex = new List<int>();

        /// <summary>
        /// 结算摊牌：按拆好的列竖排展示，每列底下标出胡数，胡牌张加红框并错开显示。
        /// 传 null 即清空。
        /// </summary>
        public void ShowRevealed(IList<RevealColumn> columns)
        {
            if (Root == null || cardPrefab == null) return;

            ClearRevealLabels();
            for (int i = _views.Count - 1; i >= 0; i--)
            {
                var view = _views[i];
                _views.RemoveAt(i);
                if (view != null) Destroy(view.gameObject);
            }
            _activeSlots.Clear();
            _cardSlot.Clear();
            _dragging.Clear();
            _revealWinIndex.Clear();

            if (columns != null)
            {
                foreach (var column in columns)
                {
                    if (column == null || column.Cards.Count == 0) continue;

                    var slot = new List<CardView>();
                    CardView winView = null;
                    for (int i = 0; i < column.Cards.Count; i++)
                    {
                        var info = column.Cards[i];
                        if (info == null) continue;
                        var view = CreateView(info);
                        _views.Add(view);
                        slot.Add(view);
                        if (i == column.WinIndex) winView = view;
                    }
                    if (slot.Count == 0) continue;

                    _activeSlots.Add(slot);
                    _revealWinIndex.Add(winView != null ? slot.IndexOf(winView) : -1);
                    if (winView != null) winView.SetWinFrame(true);
                    _revealLabels.Add(column.Hu >= 0 ? CreateRevealLabel(column.Hu + "胡", column.Hu > 0) : null);
                }
            }

            LayoutRevealed();
        }

        private void LayoutRevealed()
        {
            if (_activeSlots.Count == 0)
            {
                Root.localScale = Vector3.one;
                return;
            }

            var first = _activeSlots[0][0];
            float cardH = first.Rect.sizeDelta.y * first.BaseScale;
            float step = cardH * RevealStackRatio;

            // 列多到超出容器宽度时整体等比缩小。
            float totalWidth = (_activeSlots.Count - 1) * slotSpacing + cardWidth;
            float avail = Root.rect.width > 0f ? Root.rect.width : totalWidth;
            float scale = totalWidth > avail ? avail / totalWidth : 1f;
            Root.localScale = new Vector3(scale, scale, 1f);

            // 整手牌横向留在牌桌范围内，超出一侧时整体往里挪。
            float shift = RevealHorizontalShift(totalWidth * 0.5f);

            for (int s = 0; s < _activeSlots.Count; s++)
            {
                var list = _activeSlots[s];
                float x = SlotX(s) + shift;
                int win = s < _revealWinIndex.Count ? _revealWinIndex[s] : -1;

                // 从下往上摆：牌节点的 pivot 在牌底，anchoredPosition.y 就是牌的下边缘。
                float y = avatarBottomY + RevealLabelHeight;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var view = list[i];
                    if (view != null) view.SetLayout(new Vector2(x, y), 0f, true);
                    y += step;
                    if (i - 1 == win) y += RevealWinGap;
                }

                var label = s < _revealLabels.Count ? _revealLabels[s] : null;
                if (label != null)
                {
                    var labelRect = label.transform as RectTransform;
                    labelRect.pivot = new Vector2(0.5f, 0f);
                    labelRect.sizeDelta = new Vector2(slotSpacing, RevealLabelHeight);
                    labelRect.anchoredPosition = new Vector2(x, avatarBottomY);
                }
            }

            RecomputeSiblingIndices();

            // 胡牌张画在同一列最上面，不被下方的牌盖住。
            for (int s = 0; s < _activeSlots.Count; s++)
            {
                int win = _revealWinIndex[s];
                if (win >= 0 && win < _activeSlots[s].Count && _activeSlots[s][win] != null)
                    _activeSlots[s][win].transform.SetAsLastSibling();
            }
        }

        /// <summary>
        /// 摊牌列整体需要的横向平移量（根节点本地坐标）。
        /// 牌桌是按 9:16 居中的区域，屏幕比它宽时两侧手牌容易伸到牌桌外，这里把整手牌限制在牌桌内。
        /// </summary>
        private float RevealHorizontalShift(float halfWidth)
        {
            var canvasTransform = Root != null ? Root.GetComponentInParent<Canvas>()?.transform as RectTransform : null;
            if (canvasTransform == null) return 0f;

            Rect canvas = canvasTransform.rect;
            const float margin = 8f;
            float safeWidth = Mathf.Min(canvas.width, canvas.height * 9f / 16f) - margin * 2f;
            float centre = canvas.center.x;
            float left = Root.InverseTransformPoint(canvasTransform.TransformPoint(new Vector3(centre - safeWidth * 0.5f, 0f, 0f))).x;
            float right = Root.InverseTransformPoint(canvasTransform.TransformPoint(new Vector3(centre + safeWidth * 0.5f, 0f, 0f))).x;

            if (left + halfWidth > 0f) return left + halfWidth;
            if (right - halfWidth < 0f) return right - halfWidth;
            return 0f;
        }

        /// <summary>
        /// 自己胡牌时在自己的手牌里标出胡牌张：手牌布局不变，只给同牌面的第一张加红框。
        /// 传 null 即清除。
        /// </summary>
        public void SetWinCard(CardInfo winCard)
        {
            bool marked = false;
            foreach (var view in _views)
            {
                if (view == null) continue;
                bool hit = !marked && winCard != null && view.Data != null
                    && view.Data.Rank == winCard.Rank && view.Data.Suit == winCard.Suit;
                view.SetWinFrame(hit);
                if (hit) marked = true;
            }
        }

        private GameObject CreateRevealLabel(string text, bool scored)
        {
            var go = new GameObject("RevealHu", typeof(RectTransform), typeof(Text));
            go.layer = Root.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(Root, false);
            // 和牌节点一样以容器底边为基准，标签才会贴在每列的正下方。
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            var label = go.GetComponent<Text>();
            label.font = ChangPai.UI.UiFont.Default;
            label.fontSize = 15;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = false;
            label.raycastTarget = false;
            label.text = text;
            label.color = scored ? new Color(1f, 0.84f, 0.3f, 1f) : new Color(0.8f, 0.8f, 0.8f, 1f);
            return go;
        }

        private void ClearRevealLabels()
        {
            foreach (var label in _revealLabels)
                if (label != null) Destroy(label);
            _revealLabels.Clear();
        }

        // ================================================================
        // Layout（所有牌位置的唯一真相来源）
        // ================================================================

        private void LayoutAll(bool instant)
        {
            for (int s = 0; s < _activeSlots.Count; s++)
            {
                var list = _activeSlots[s];
                if (list.Count == 0) continue;

                float x = SlotX(s);
                float topY = TopYForSlot(list.Count);

                for (int i = 0; i < list.Count; i++)
                {
                    var view = list[i];
                    if (view == null || _dragging.Contains(view)) continue;

                    Vector2 pos = new Vector2(x, topY - i * stackOffsetY);
                    view.SetLayout(pos, 0f, instant);
                }
            }

            RecomputeSiblingIndices();
            ApplyResponsiveScale();
        }

        /// <summary>
        /// 竖排多到超出屏幕时，整体等比缩小 handRoot，保证所有牌都在屏幕内且互不遮挡。
        /// 缩放 handRoot 后，所有子牌的位置/尺寸/间距按同一比例缩小；
        /// 屏幕坐标 → handRoot 本地坐标的换算（RectTransformUtility）会自动包含缩放，拖拽精度不受影响。
        /// </summary>
        private void ApplyResponsiveScale()
        {
            if (Root == null) return;

            float totalWidth = Mathf.Max(0, _activeSlots.Count - 1) * slotSpacing + cardWidth;
            float availWidth = GetAvailableWidth();
            float scale = (totalWidth > availWidth && totalWidth > 0f) ? availWidth / totalWidth : 1f;
            Root.localScale = new Vector3(scale, scale, 1f);
        }

        private float GetAvailableWidth()
        {
            var canvas = Root != null ? Root.GetComponentInParent<Canvas>() : null;
            if (canvas != null)
            {
                var canvasRect = canvas.transform as RectTransform;
                if (canvasRect != null && canvasRect.rect.width > 0f)
                    return canvasRect.rect.width - screenSideMargin * 2f;
            }
            return 1080f - screenSideMargin * 2f;
        }

        private void RecomputeSiblingIndices()
        {
            // 先把 slot Container 压到底（如果存在的话）
            int sibling = 0;
            for (int i = 0; i < Root.childCount; i++)
            {
                var child = Root.GetChild(i);
                if (child != null && child.name.StartsWith("Slot_"))
                    child.SetSiblingIndex(sibling++);
            }

            // 给每张 CardView 分配 siblingIndex：slot 内越下面的（y 最小）sibling 越大
            // 注意：Unity UI 里 siblingIndex 越大越后渲染 = 显示在越上层
            // 所以要让"下面的牌盖住上面的牌"，就必须让下面的牌拿到更大的 siblingIndex
            int cardSibling = sibling;
            for (int s = 0; s < _activeSlots.Count; s++)
            {
                var list = _activeSlots[s];
                for (int i = 0; i < list.Count; i++) // i=0 最上面 → i=count-1 最下面
                {
                    var view = list[i];
                    if (view != null) view.transform.SetSiblingIndex(cardSibling++);
                }
            }
        }

        // ================================================================
        // Deal
        // ================================================================

        private IEnumerator DealRoutine(List<CardView> views)
        {
            Vector2 deckLocal = DeckLocalPosition();
            foreach (var view in views)
            {
                if (view == null) continue;
                view.SetLayout(deckLocal, 0f, true);
                view.SetFaceUp(false);
                view.SetScale(0.72f);
            }
            yield return null;

            foreach (var view in views)
            {
                if (view == null || !_cardSlot.TryGetValue(view, out int slotIdx)) continue;
                var list = _activeSlots[slotIdx];
                int stackIdx = list.IndexOf(view);
                if (stackIdx < 0) stackIdx = 0;

                float topY = TopYForSlot(list.Count);
                Vector2 target = new Vector2(SlotX(slotIdx), topY - stackIdx * stackOffsetY);
                StartCoroutine(DealOne(view, target, 0.03f * Array.IndexOf(_views.ToArray(), view)));
            }
        }

        private IEnumerator DealOne(CardView view, Vector2 target, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (view == null) yield break;
            view.SetScale(1f);
            view.MoveTo(target, 0f, 0.25f);
            yield return new WaitForSeconds(0.15f);
            if (view != null) view.SetFaceUp(true);
        }

        // ================================================================
        // Remove / Play
        // ================================================================

        private IEnumerator RemoveView(CardView view)
        {
            if (view == null) yield break;
            view.MoveTo(PlayZoneCenter(), 0f, 0.18f);
            view.SetScale(1.04f);
            yield return new WaitForSeconds(0.4f);
            if (view != null) Destroy(view.gameObject);
        }

        private IEnumerator PlayByDrag(List<CardView> group)
        {
            if (group == null || group.Count == 0) yield break;

            var infos = new List<CardInfo>(group.Count);
            foreach (var card in group)
            {
                if (card == null) continue;
                RemoveCardFromSlots(card);
                _views.Remove(card);
                if (card.Data != null) infos.Add(card.Data);
            }

            // 出牌后：只移除空 slot，保留用户手动创建的竖排结构
            CompactSlots();
            RebuildCardSlotMapping();
            LayoutAll(false);

            Vector2 center = PlayZoneCenter();
            int n = group.Count;
            for (int i = 0; i < n; i++)
            {
                var card = group[i];
                if (card == null) continue;
                float targetY = center.y + (n - 1 - i) * stackOffsetY * 0.5f;
                card.MoveTo(new Vector2(center.x, targetY), 0f, 0.2f);
                card.SetScale(1.06f);
            }

            yield return new WaitForSeconds(0.25f);
            PlayRequested?.Invoke(infos);
            yield return new WaitForSeconds(0.55f);

            foreach (var card in group)
                if (card != null) Destroy(card.gameObject);
        }

        private void RemoveCardFromSlots(CardView card)
        {
            if (_cardSlot.TryGetValue(card, out int slotIdx) && slotIdx < _activeSlots.Count)
                _activeSlots[slotIdx].Remove(card);
            _cardSlot.Remove(card);
        }

        // ================================================================
        // Drag
        // ================================================================

        private void OnDragStarted(CardView card, PointerEventData eventData)
        {
            if (card == null) return;
            _dragging.Clear();
            _dragging.Add(card);
            card.SetDragVisual(true, dragScale, 0f);
            card.transform.SetAsLastSibling();
            ShowPlayHint(true);
        }

        private void OnDragging(CardView card, PointerEventData eventData)
        {
            if (card == null || Root == null) return;
            if (!_dragging.Contains(card)) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    Root, eventData.position, eventData.pressEventCamera, out var cursorLocal))
                return;

            card.Rect.anchoredPosition = cursorLocal + new Vector2(0f, dragLiftY);
            card.Rect.localRotation = Quaternion.identity;

            bool above = IsAbovePlayLine(eventData);
            card.SetAboveLine(above);
            SetPlayLineHighlight(above);
        }

        private void OnDragEnded(CardView card, PointerEventData eventData)
        {
            if (card == null || !_dragging.Contains(card)) return;
            _dragging.Clear();

            var group = new List<CardView> { card };

            if (card != null) { card.SetDragVisual(false); card.SetAboveLine(false); }
            ShowPlayHint(false);
            SetPlayLineHighlight(false);

            // 1. 拖过线 → 出牌
            if (IsAbovePlayLine(eventData))
            {
                StartCoroutine(PlayByDrag(group));
                return;
            }

            // 2. 找到目标位置
            int targetSlot = FindSlotAtPosition(eventData, out float localX);

            if (targetSlot == NEW_SLOT)
            {
                // 2a. 空白处 → 创建新竖（最多 9 竖）
                if (_activeSlots.Count < MaxSlots)
                {
                    CreateNewSlotAt(localX, card);
                    CompactSlots();
                    RebuildCardSlotMapping();
                    LayoutAll(false);
                    return;
                }
            }
            else if (targetSlot >= 0)
            {
                if (CanDropToSlot(group, targetSlot))
                {
                    // 2b. 拖到未满的竖 → 移入
                    MoveCardToSlot(card, targetSlot);
                    CompactSlots();
                    RebuildCardSlotMapping();
                    LayoutAll(false);
                    return;
                }
                else if (_activeSlots.Count < MaxSlots)
                {
                    // 2c. 目标竖已满（4张），但还能建新竖 → 在鼠标位置附近新建一竖
                    CreateNewSlotAt(localX, card);
                    CompactSlots();
                    RebuildCardSlotMapping();
                    LayoutAll(false);
                    return;
                }
            }

            // 3. 回原位
            LayoutAll(false);
        }

        private const int NO_SLOT = -1;
        private const int NEW_SLOT = -2;
        private const int MaxSlots = 9;

        /// <summary>
        /// 找到鼠标当前位置对应的 slot。
        /// 返回值：
        ///   >= 0  → 命中现有 slot 的 index
        ///   NEW_SLOT (-2) → 空白处，且 slot 数 < 9，可以创建新竖
        ///   NO_SLOT (-1)  → 无效位置 / slot 已满 9 竖 → 回原位
        /// </summary>
        private int FindSlotAtPosition(PointerEventData eventData, out float localX)
        {
            localX = 0f;
            if (Root == null) return NO_SLOT;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    Root, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return NO_SLOT;

            localX = local.x;

            // 先找是否命中现有 slot（半张牌宽度内）
            float halfW = cardWidth * 0.5f;
            for (int i = 0; i < _activeSlots.Count; i++)
            {
                if (Mathf.Abs(local.x - SlotX(i)) <= halfW) return i;
            }

            // 没命中现有 slot：如果还能建新竖（< 9），返回新建信号
            if (_activeSlots.Count < MaxSlots) return NEW_SLOT;

            return NO_SLOT;
        }

        private bool CanDropToSlot(List<CardView> group, int slotIdx)
        {
            return _activeSlots[slotIdx].Count + group.Count <= maxPerSlot;
        }

        /// <summary>
        /// 在鼠标 x 位置附近创建一个新竖，并把 card 放进去。
        /// 新竖插入到合适的位置（保持从左到右顺序）。
        /// </summary>
        private void CreateNewSlotAt(float localX, CardView card)
        {
            // 从原 slot 移除
            RemoveCardFromSlots(card);

            // 找到插入位置：localX 比哪个现有 slot 小，就插到它前面
            int insertAt = _activeSlots.Count;
            for (int i = 0; i < _activeSlots.Count; i++)
            {
                if (localX < SlotX(i)) { insertAt = i; break; }
            }

            var newSlot = new List<CardView> { card };
            _activeSlots.Insert(insertAt, newSlot);
        }

        /// <summary>
        /// 将一张卡从原 slot 移到目标 slot 的顶部。
        /// 不移除空 slot、不重映射——留给 CompactSlots 做。
        /// </summary>
        private void MoveCardToSlot(CardView card, int targetSlot)
        {
            // 从原 slot 移除
            if (_cardSlot.TryGetValue(card, out int oldSlot))
            {
                if (oldSlot < _activeSlots.Count)
                    _activeSlots[oldSlot].Remove(card);
            }
            // 插入到目标 slot 顶部（index 0 = y 最大 = 最上面）
            _activeSlots[targetSlot].Insert(0, card);
        }

        /// <summary>
        /// 移除所有空 slot。
        /// 不重新分配牌（保留用户手动拖好的结构）。
        /// </summary>
        private void CompactSlots()
        {
            _activeSlots.RemoveAll(s => s.Count == 0);
        }

        // ================================================================
        // Helpers
        // ================================================================

        private bool IsAbovePlayLine(PointerEventData eventData)
        {
            if (Root == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    Root, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
                return false;

            float thresholdY;
            if (playLine != null)
            {
                Vector2 playLineLocal = Root.InverseTransformPoint(playLine.position);
                thresholdY = playLineLocal.y;
            }
            else
            {
                thresholdY = 200f;
            }

            return localPoint.y > thresholdY;
        }

        private static readonly Color LineNormalColor = new Color(1f, 0.92f, 0.72f, 0.6f);
        private static readonly Color LineHighlightColor = new Color(1f, 0.85f, 0.3f, 1f);

        private Image _playLineImage;
        private Image PlayLineImage
        {
            get
            {
                if (_playLineImage == null && playLine != null)
                {
                    for (int i = 0; i < playLine.childCount; i++)
                    {
                        var img = playLine.GetChild(i).GetComponent<Image>();
                        if (img != null) { _playLineImage = img; break; }
                    }
                    if (_playLineImage == null)
                    {
                        var go = new GameObject("_imgPlayLine", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                        go.transform.SetParent(playLine, false);
                        var rt = (RectTransform)go.transform;
                        rt.anchorMin = new Vector2(0, 0.5f);
                        rt.anchorMax = new Vector2(1, 0.5f);
                        rt.anchoredPosition = Vector2.zero;
                        rt.sizeDelta = new Vector2(0, 3f);
                        _playLineImage = go.GetComponent<Image>();
                        _playLineImage.color = LineNormalColor;
                        _playLineImage.raycastTarget = false;
                    }
                }
                return _playLineImage;
            }
        }

        private void SetPlayLineHighlight(bool highlight)
        {
            var img = PlayLineImage;
            if (img != null) img.color = highlight ? LineHighlightColor : LineNormalColor;
        }

        private void ShowPlayHint(bool show)
        {
            if (playHint != null) playHint.SetActive(show);
        }

        private Vector2 DeckLocalPosition()
        {
            if (deckAnchor == null || Root == null) return new Vector2(0f, 400f);
            return Root.InverseTransformPoint(deckAnchor.position);
        }

        private Vector2 PlayZoneCenter()
        {
            if (playLine == null || Root == null) return new Vector2(0f, 280f);
            Vector3 world = playLine.TransformPoint(playLine.rect.center);
            return Root.InverseTransformPoint(world);
        }
    }
}
