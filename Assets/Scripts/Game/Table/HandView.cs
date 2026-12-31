using System;
using System.Collections;
using System.Collections.Generic;
using ChangPai.Proto;
using ChangPai.UI;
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
        // 拖拽出牌后停在出牌线上的牌：桌面出牌位接管时立刻收掉，避免和新牌重叠。
        private readonly List<CardView> _playedDragCards = new List<CardView>();

        // 理牌轮换状态：同一手牌内容只生成一次方案，每次点击切到下一套摆放。
        private List<HandArrangement> _arrangements;
        private int _arrangeIndex = -1;
        private string _arrangementKey = string.Empty;

        // 自己手牌每列底部的胡数标签。
        private const float HandHuLabelHeight = 24f;
        private const int HandHuLabelFontSize = 24;
        // 效果图：每列牌底部一条半透明黑底条，白色粗体显示「0胡 / 6胡 / 10胡」。
        private static readonly Color HandHuLabelStripColor = new Color(0f, 0f, 0f, 0.55f);
        private readonly List<Text> _handHuLabels = new List<Text>();
        private readonly List<RectTransform> _handHuLabelRoots = new List<RectTransform>();
        private bool _huLabelsEnabled = true;

        // ================ 事件 ================

        public event Action<List<CardInfo>> PlayRequested;

        // ================ Lazy 属性 ================

        private RectTransform Root => handRoot != null ? handRoot : (handRoot = transform as RectTransform);

        private void Awake()
        {
            if (handRoot == null) handRoot = transform as RectTransform;
            if (playHint != null) playHint.SetActive(false);
            var lineImg = PlayLineImage;
            if (lineImg != null)
            {
                GameArt.Apply(lineImg, "Deal/PlayLineDashed");
                lineImg.preserveAspect = false;
                lineImg.gameObject.SetActive(false);
            }
            _huLabelsEnabled = interactive;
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

        /// <summary>手牌变化时自动采用的理牌方式。</summary>
        public enum ArrangeMode
        {
            /// <summary>不指定，由 HandView 按“保持当前摆放 / 自动按最优牌型整理”处理。</summary>
            None,
            /// <summary>按最优牌型整理（吃碰杠后使用）。</summary>
            Best,
            /// <summary>从多种牌型摆放中随机选一种（开局发牌后使用）。</summary>
            Random,
        }

        public void ApplyCards(IList<CardInfo> cards, ArrangeMode arrangeMode = ArrangeMode.None)
        {
            Debug.Log($"[Hand] ApplyCards count={(cards != null ? cards.Count : -1)} root={(Root != null)} prefab={(cardPrefab != null)} views={_views.Count} active={gameObject.activeInHierarchy}");
            if (Root == null || cardPrefab == null) return;
            if (cards == null) cards = Array.Empty<CardInfo>();
            _huLabelsEnabled = interactive;

            // 牌节点按 Id 复用，重排手牌时先去掉上一局留下的胡牌张红框。
            foreach (var view in _views) if (view != null) view.SetWinFrame(false);

            // 标记要保留的牌
            var incoming = new Dictionary<int, CardInfo>();
            foreach (var info in cards) if (info != null) incoming[info.Id] = info;

            // 当前视图里没有对应 Id 的新快照牌，可用来改绑同牌面的旧视图。
            var matchedIncomingIds = new HashSet<int>();
            foreach (var view in _views)
            {
                if (view != null && view.Data != null && incoming.ContainsKey(view.Data.Id))
                    matchedIncomingIds.Add(view.Data.Id);
            }
            var unmatchedIncoming = new List<CardInfo>();
            foreach (var info in cards)
            {
                if (info != null && !matchedIncomingIds.Contains(info.Id)) unmatchedIncoming.Add(info);
            }

            // 移除过期的 CardView
            bool removedAny = false;
            for (int i = _views.Count - 1; i >= 0; i--)
            {
                var view = _views[i];
                if (view != null && view.Data != null && incoming.ContainsKey(view.Data.Id)) continue;
                // 出牌后服务端可能把同牌面剩余牌的 Id 复用成刚打出的那张牌：直接改绑现有视图，
                // 避免手里剩下的同牌面牌先消失、再从牌桌/牌堆飞回手上。
                if (view != null && view.Data != null)
                {
                    int match = unmatchedIncoming.FindIndex(c => c.Rank == view.Data.Rank && c.Suit == view.Data.Suit);
                    if (match >= 0)
                    {
                        view.RebindData(unmatchedIncoming[match]);
                        unmatchedIncoming.RemoveAt(match);
                        continue;
                    }
                }
                _views.RemoveAt(i);
                removedAny = true;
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

            bool handChanged = removedAny || created.Count > 0;

            // 显式自动理牌：开局发牌随机选一种牌型摆放；吃碰杠后选最优牌型摆放。
            if (arrangeMode != ArrangeMode.None && cards.Count >= 2 && BuildAndApplyArrangement(arrangeMode == ArrangeMode.Random))
            {
                StartDealIfCreated(created);
                return;
            }

            // 手牌内容没变（例如别家动作触发的状态刷新）时保留当前理牌摆放，避免刚理好的牌被重置。
            if (!handChanged)
            {
                if (_arrangements != null && _arrangeIndex >= 0 && _arrangeIndex < _arrangements.Count)
                {
                    ApplyArrangement(_arrangements[_arrangeIndex], true);
                    return;
                }
                RebuildSlotsFromScratch();
                LayoutAll(true);
                return;
            }

            // 只移除牌（如点「打牌」按钮出牌）：沿用当前牌型摆放，只过滤掉打出的牌，避免整手牌散开。
            if (arrangeMode == ArrangeMode.None && removedAny && created.Count == 0 &&
                _arrangements != null && _arrangeIndex >= 0 && _arrangeIndex < _arrangements.Count)
            {
                ApplyArrangement(_arrangements[_arrangeIndex], true);
                return;
            }

            // 其他手牌变化（补牌等）默认按最优牌型自动整理，避免回落到服务器顺序后乱摆。
            if (cards.Count >= 2 && BuildAndApplyArrangement(false))
            {
                StartDealIfCreated(created);
                return;
            }

            ResetArrangementState();
            RebuildSlotsFromScratch();
            LayoutAll(true);
            StartDealIfCreated(created);
        }

        private void StartDealIfCreated(List<CardView> created)
        {
            if (created == null || created.Count == 0) return;
            StartCoroutine(DealRoutine(created));
        }

        /// <summary>按当前手牌生成方案并立即应用；random=true 随机选一种，否则取最优牌型。</summary>
        private bool BuildAndApplyArrangement(bool random)
        {
            var cards = new List<CardInfo>(_views.Count);
            foreach (var view in _views)
                if (view != null && view.Data != null) cards.Add(view.Data);
            if (cards.Count < 2) return false;

            var arrangements = HandArranger.Build(cards);
            if (arrangements == null || arrangements.Count == 0) return false;

            _arrangements = arrangements;
            _arrangementKey = BuildHandKey(cards);
            _arrangeIndex = random ? UnityEngine.Random.Range(0, arrangements.Count) : 0;
            ApplyArrangement(arrangements[_arrangeIndex], true);
            Debug.Log($"[Hand] 自动理牌 {_arrangeIndex + 1}/{_arrangements.Count}：{arrangements[_arrangeIndex].Title}");
            return true;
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
        /// 点击理牌：按规则在多种牌型摆放之间轮换（同一手牌内容循环切换，不会固定只有一种摆法）。
        /// 只改变 UI 展示，不与服务器交互。返回给 Toast 展示的文案。
        /// </summary>
        public string ArrangeNext()
        {
            if (_views.Count < 2) return "已理牌";

            var cards = new List<CardInfo>(_views.Count);
            foreach (var view in _views)
                if (view != null && view.Data != null) cards.Add(view.Data);
            if (cards.Count < 2) return "已理牌";

            string handKey = BuildHandKey(cards);
            if (handKey != _arrangementKey || _arrangements == null || _arrangements.Count == 0)
            {
                _arrangementKey = handKey;
                _arrangements = HandArranger.Build(cards);
                _arrangeIndex = -1;
            }
            if (_arrangements == null || _arrangements.Count == 0) return "已理牌";

            for (int attempt = 0; attempt < _arrangements.Count; attempt++)
            {
                _arrangeIndex = (_arrangeIndex + 1) % _arrangements.Count;
                var arrangement = _arrangements[_arrangeIndex];
                if (IsCurrentLayout(arrangement)) continue;

                ApplyArrangement(arrangement, false);
                Debug.Log($"[Hand] 理牌 {_arrangeIndex + 1}/{_arrangements.Count}：{arrangement.Title}");
                string title = string.IsNullOrEmpty(arrangement.Title) ? "已理牌" : arrangement.Title;
                return $"已理牌 {_arrangeIndex + 1}/{_arrangements.Count}：{title}";
            }

            // 所有方案都与当前布局一致（例如只剩两张同牌）时保持原样。
            return "已理牌";
        }

        private static string BuildHandKey(List<CardInfo> cards)
        {
            var parts = new List<string>(cards.Count);
            foreach (var card in cards)
                parts.Add(card.Id + ":" + card.Suit + ":" + card.Rank);
            parts.Sort(StringComparer.Ordinal);
            return string.Join("|", parts);
        }

        private void ApplyArrangement(HandArrangement arrangement, bool instant)
        {
            if (arrangement == null || Root == null) return;

            var byId = new Dictionary<int, CardView>();
            foreach (var view in _views)
            {
                if (view != null && view.Data != null) byId[view.Data.Id] = view;
            }

            var newSlots = new List<List<CardView>>();
            var flattened = new List<CardView>();
            var placed = new HashSet<CardView>();

            foreach (var column in arrangement.Columns)
            {
                if (column == null) continue;
                var slot = new List<CardView>();
                foreach (var card in column.Cards)
                {
                    if (card == null) continue;
                    if (!byId.TryGetValue(card.Id, out var view) || view == null) continue;
                    if (!placed.Add(view)) continue;
                    slot.Add(view);
                    flattened.Add(view);
                }
                if (slot.Count > 0) newSlots.Add(slot);
            }

            // 兜底：任何没被方案覆盖的牌都保留，避免丢牌。
            foreach (var view in _views)
            {
                if (view == null || placed.Contains(view)) continue;
                newSlots.Add(new List<CardView> { view });
                flattened.Add(view);
            }

            _views.Clear();
            _views.AddRange(flattened);
            _activeSlots.Clear();
            _activeSlots.AddRange(newSlots);
            RebuildCardSlotMapping();
            LayoutAll(instant);
        }

        private bool IsCurrentLayout(HandArrangement arrangement)
        {
            if (arrangement == null) return true;

            int currentSlots = 0;
            foreach (var slot in _activeSlots)
                if (slot.Count > 0) currentSlots++;
            if (currentSlots != arrangement.Columns.Count) return false;

            int slotIndex = 0;
            for (int c = 0; c < arrangement.Columns.Count; c++)
            {
                while (slotIndex < _activeSlots.Count && _activeSlots[slotIndex].Count == 0) slotIndex++;
                if (slotIndex >= _activeSlots.Count) return false;

                var slot = _activeSlots[slotIndex++];
                var column = arrangement.Columns[c];
                if (column == null || slot.Count != column.Cards.Count) return false;
                for (int i = 0; i < slot.Count; i++)
                {
                    var view = slot[i];
                    var card = column.Cards[i];
                    if (view == null || view.Data == null || card == null) return false;
                    if (view.Data.Rank != card.Rank || view.Data.Suit != card.Suit) return false;
                }
            }
            return true;
        }

        private void ResetArrangementState()
        {
            _arrangements = null;
            _arrangeIndex = -1;
            _arrangementKey = string.Empty;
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

            ResetArrangementState();
            _huLabelsEnabled = false;
            SetDragPlayEnabled(false);
            ClearHandHuLabels();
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
            ResetArrangementState();
            _huLabelsEnabled = false;
            SetDragPlayEnabled(false);
            ClearHandHuLabels();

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

        private Text _revealTemplate;
        private Text _handHuTemplate;
        private bool _templatesChecked;

        private void ResolveLabelTemplates()
        {
            if (_templatesChecked) return;
            _templatesChecked = true;

            // _templates 是牌桌预制件根节点的直接子节点，而 transform.root 可能是外层 Canvas，
            // 这里从手牌根节点逐级向上找 _templates，找不到再整棵树兜底搜索。
            Transform templates = null;
            for (var t = Root != null ? Root.parent : null; t != null; t = t.parent)
            {
                templates = t.Find("_templates");
                if (templates != null) break;
            }
            if (templates == null)
            {
                var root = transform.root;
                if (root != null)
                {
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name != "_templates") continue;
                        templates = t;
                        break;
                    }
                }
            }
            if (templates != null)
            {
                var reveal = templates.Find("RevealHu");
                if (reveal != null) _revealTemplate = reveal.GetComponent<Text>();
                var handHu = templates.Find("HandHu");
                if (handHu != null) _handHuTemplate = handHu.GetComponent<Text>();
            }
            if (_revealTemplate == null || _handHuTemplate == null)
                Debug.LogWarning("[HandView] 牌桌预制件缺少 _templates/RevealHu 或 _templates/HandHu 文本模板");
        }

        private GameObject CreateRevealLabel(string text, bool scored)
        {
            ResolveLabelTemplates();
            if (_revealTemplate == null) return null;

            var label = Instantiate(_revealTemplate, Root, false);
            label.name = "RevealHu";
            label.gameObject.layer = Root.gameObject.layer;
            label.gameObject.SetActive(true);
            // 和牌节点一样以容器底边为基准，标签才会贴在每列的正下方。
            var rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            label.fontSize = 15;
            label.text = text;
            label.color = scored ? new Color(1f, 0.84f, 0.3f, 1f) : new Color(0.8f, 0.8f, 0.8f, 1f);
            return label.gameObject;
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
            UpdateHandHuLabels();
        }

        /// <summary>在自己手牌每一列底部显示该列胡数（坎/招、一二三、二七十按规则计算，其余 0 胡）。</summary>
        private void UpdateHandHuLabels()
        {
            if (!_huLabelsEnabled || !interactive || Root == null)
            {
                ClearHandHuLabels();
                return;
            }

            // 效果图：黑底条压在每列牌的最底部，与牌同宽、底边与牌底齐平。
            // 牌节点 pivot 在底边，LayoutAll 传给最下面一张的 y 就是它的下边缘：
            // TopYForSlot(count) - (count - 1) * stackOffsetY = avatarBottomY + cardHeight / 2。
            float cardBottom = avatarBottomY + cardHeight * 0.5f;
            int labelIndex = 0;
            for (int s = 0; s < _activeSlots.Count; s++)
            {
                var slot = _activeSlots[s];
                if (slot == null || slot.Count == 0) continue;

                var label = EnsureHandHuLabel(labelIndex++);
                if (label == null) break;
                var root = _handHuLabelRoots[labelIndex - 1];
                int hu = EvaluateSlotHu(slot);
                root.gameObject.SetActive(true);
                root.anchoredPosition = new Vector2(SlotX(s), cardBottom);
                root.sizeDelta = new Vector2(cardWidth, HandHuLabelHeight);
                root.SetAsLastSibling();
                label.text = hu + "胡";
            }

            for (int i = labelIndex; i < _handHuLabelRoots.Count; i++)
                if (_handHuLabelRoots[i] != null) _handHuLabelRoots[i].gameObject.SetActive(false);
        }

        private static int EvaluateSlotHu(List<CardView> slot)
        {
            var cards = new List<CardInfo>(slot.Count);
            for (int i = 0; i < slot.Count; i++)
            {
                var view = slot[i];
                if (view != null && view.Data != null) cards.Add(view.Data);
            }
            return HandArranger.EvaluateColumnHu(cards);
        }

        private Text EnsureHandHuLabel(int index)
        {
            if (_handHuLabels.Count <= index) ResolveLabelTemplates();
            while (_handHuLabels.Count <= index)
            {
                if (_handHuTemplate == null) return null;

                // 底板：半透明黑条，贴在手牌列底部。
                var rootGo = new GameObject("HandColumnHu", typeof(RectTransform), typeof(Image));
                rootGo.layer = Root.gameObject.layer;
                var rootRect = (RectTransform)rootGo.transform;
                rootRect.SetParent(Root, false);
                rootRect.anchorMin = new Vector2(0.5f, 0f);
                rootRect.anchorMax = new Vector2(0.5f, 0f);
                rootRect.pivot = new Vector2(0.5f, 0f);
                rootRect.sizeDelta = new Vector2(cardWidth, HandHuLabelHeight);
                var strip = rootGo.GetComponent<Image>();
                strip.sprite = null;
                strip.color = HandHuLabelStripColor;
                strip.raycastTarget = false;

                var label = Instantiate(_handHuTemplate, rootRect, false);
                label.name = "Text";
                label.gameObject.layer = rootGo.layer;
                label.gameObject.SetActive(true);
                var rect = label.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
                label.fontSize = HandHuLabelFontSize;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.color = Color.white;
                label.raycastTarget = false;
                _handHuLabels.Add(label);
                _handHuLabelRoots.Add(rootRect);
            }
            return _handHuLabels[index];
        }

        private void ClearHandHuLabels()
        {
            for (int i = 0; i < _handHuLabelRoots.Count; i++)
                if (_handHuLabelRoots[i] != null) _handHuLabelRoots[i].gameObject.SetActive(false);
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

        /// <summary>桌面出牌位接管了拖出的牌后，立刻收掉拖拽留在出牌线上的那张牌。</summary>
        public void ReleasePlayedDragCards()
        {
            for (int i = 0; i < _playedDragCards.Count; i++)
            {
                var card = _playedDragCards[i];
                if (card != null) Destroy(card.gameObject);
            }
            _playedDragCards.Clear();
        }

        private IEnumerator PlayByDrag(List<CardView> group)
        {
            if (group == null || group.Count == 0) yield break;

            var infos = new List<CardInfo>(group.Count);
            _playedDragCards.Clear();
            foreach (var card in group)
            {
                if (card == null) continue;
                RemoveCardFromSlots(card);
                _views.Remove(card);
                _playedDragCards.Add(card);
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
            ReleasePlayedDragCards();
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
            ShowPlayHint(_dragPlayEnabled);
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

            bool above = _dragPlayEnabled && IsAbovePlayLine(eventData);
            card.SetAboveLine(above);
            if (_dragPlayEnabled) SetPlayLineHighlight(above);
        }

        private void OnDragEnded(CardView card, PointerEventData eventData)
        {
            if (card == null || !_dragging.Contains(card)) return;
            _dragging.Clear();

            var group = new List<CardView> { card };

            if (card != null) { card.SetDragVisual(false); card.SetAboveLine(false); }
            ShowPlayHint(false);
            SetPlayLineHighlight(false);

            // 1. 拖过线 → 出牌（只有轮到自己出牌时允许）
            if (_dragPlayEnabled && IsAbovePlayLine(eventData))
            {
                StartCoroutine(PlayByDrag(group));
                return;
            }

            // 不是自己的出牌回合时，拖到出牌区域松手只回原位，不触发任何操作。
            if (!_dragPlayEnabled && IsAbovePlayLine(eventData))
            {
                LayoutAll(false);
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
        // 只有轮到自己出牌时才允许拖过基准线出牌；其他时候拖动只用于整理手牌。
        private bool _dragPlayEnabled;
        // 推荐出牌面板显示期间，提示常驻显示（视频 29 秒样式），不因拖拽结束而隐藏。
        private bool _playHintPersistent;
        private bool _playHintDragging;

        public void SetDragPlayEnabled(bool enabled)
        {
            _dragPlayEnabled = enabled;
            if (!enabled)
            {
                _playHintPersistent = false;
                _playHintDragging = false;
                ApplyPlayHintVisual();
            }
        }

        /// <summary>推荐出牌期间常驻显示「拖动过线出牌」提示（只在允许拖拽出牌时生效）。</summary>
        public void SetPlayHintPersistent(bool on)
        {
            _playHintPersistent = on;
            ApplyPlayHintVisual();
        }

        /// <summary>
        /// 提示显隐：拖拽时显示完整提示（高亮出牌区 + 虚线 + 文字）；
        /// 推荐出牌期间常驻时只显示文字，不显示出牌区高亮和虚线（与视频一致）。
        /// </summary>
        private void ApplyPlayHintVisual()
        {
            bool dragging = _playHintDragging;
            bool showHint = _dragPlayEnabled && (dragging || _playHintPersistent);
            if (playHint != null)
            {
                if (playHint.activeSelf != showHint) playHint.SetActive(showHint);
                var zone = playHint.transform.Find("_imgPlayZone");
                if (zone != null && zone.gameObject.activeSelf != dragging) zone.gameObject.SetActive(dragging);
            }
            if (dragging)
            {
                var img = PlayLineImage;
                if (img != null)
                {
                    img.color = LineNormalColor;
                    img.gameObject.SetActive(true);
                }
            }
            else if (_playLineImage != null)
            {
                _playLineImage.color = LineNormalColor;
                _playLineImage.gameObject.SetActive(false);
            }
        }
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
                        Debug.LogWarning("[HandView] 预制件缺少 _trPlayLine/_imgPlayLine 节点");
                }
                return _playLineImage;
            }
        }

        private void SetPlayLineHighlight(bool highlight)
        {
            if (_playLineImage == null && !highlight) return;
            var img = PlayLineImage;
            if (img != null) img.color = highlight ? LineHighlightColor : LineNormalColor;
        }

        private void ShowPlayHint(bool show)
        {
            _playHintDragging = show;
            ApplyPlayHintVisual();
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

        /// <summary>出牌线中心的世界坐标：拖拽出牌时牌停在这里，桌面出牌位大牌从这里起飞。</summary>
        public Vector3 PlayLineWorldPoint
        {
            get
            {
                if (playLine == null) return transform.position;
                return playLine.TransformPoint(playLine.rect.center);
            }
        }
    }
}
