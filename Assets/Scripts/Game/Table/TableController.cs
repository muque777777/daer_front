using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;
using LocationService = ChangPai.Core.LocationService;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Game
{
    /// <summary>
    /// 牌桌界面：按 H5 牌桌布局展示房间条、对手卡、中间牌局信息和底部自己的手牌区。
    /// 手牌拖拽/理牌沿用 HandView，所有行牌请求仍由 TableManager 发送。
    /// </summary>
    public class TableController : MonoBehaviour
    {
        [Header("UI")]
        [SerializeField] private UIManager uiManager;
        [SerializeField] private HandView handView;
        [Tooltip("两位对手的结算手牌容器（预制件中已摆放，只读展示）")]
        [SerializeField] private HandView[] opponentHandViews = new HandView[2];
        [SerializeField] private SeatView[] seatViews = new SeatView[3];
        [SerializeField] private RectTransform[] playAreaRoots = new RectTransform[3];
        [SerializeField] private RectTransform[] meldRoots = new RectTransform[3];
        [SerializeField] private RectTransform lastDiscardRoot;
        [SerializeField] private CardView cardPrefab;
        // 结算公示手牌缓存：房间状态推送会重建 Seats 并丢失手牌，这里缓存到新一局开始才清空。
        private readonly Dictionary<int, List<CardInfo>> _revealedHandCache = new Dictionary<int, List<CardInfo>>();
        private long _revealedHandRoomId;
        // 结束态快照里桌面那张牌：胡牌时即胡牌张（点炮的舍牌、自摸的翻牌都留在 last_discard）。
        private CardInfo _revealedTableCard;
        private int _revealedWinnerSeat = -1;
        // 结算推送给出的胡牌者：_resultNoWinner 为黄庄等非胡牌结算；两者都为初始值表示还没收到结算。
        private int _resultWinnerSeat = -1;
        private bool _resultNoWinner;
        // 结算后到下一局开始前保留桌面上的蹚出牌和副露：后续房间快照可能不再携带这些数据。
        private readonly List<MeldInfo>[] _roundEndMeldCache = new List<MeldInfo>[3];
        private bool _roundEnded;

        [Header("按钮")]
        [SerializeField] private Button hintButton;
        [SerializeField] private Button sortButton;
        [SerializeField] private Button distanceButton;
        [SerializeField] private Button exitButton;
        [SerializeField] private Button rulesButton;
        [SerializeField] private Button voiceButton;
        [SerializeField] private Button switchButton;
        [Tooltip("横竖屏按钮下方的投票按钮；预制件中已摆放")]
        [SerializeField] private Button voteButton;
        [Tooltip("按住说话按钮；预制件中已摆放")]
        [SerializeField] private Button holdTalkButton;
        [Tooltip("录音浮层；预制件中已摆放，默认隐藏")]
        [SerializeField] private VoiceRecordHud voiceRecordHud;

        [Header("准备")]
        [Tooltip("可选；预制件未配置时会在运行时自动创建")]
        [SerializeField] private Button readyButton;
        private Text _readyButtonText;

        [Header("邀请")]
        [Tooltip("与准备按钮并排显示；仅房间从未开局时出现")]
        [SerializeField] private Button inviteButton;

        [Header("换桌")]
        [Tooltip("仅匹配房在等待/局间准备阶段显示")]
        [SerializeField] private Button changeTableButton;

        [Header("文本")]
        [SerializeField] private Text roomInfoText;
        [SerializeField] private Text potText;
        [SerializeField] private Text countdownText;
        [SerializeField] private Text myScoreText;
        [SerializeField] private Text myHandCountText;
        [SerializeField] private Text lastDiscardText;

        [Header("操作特效")]
        [Tooltip("三个座位的操作特效：0=自己、1=下家（右）、2=上家（左）")]
        [SerializeField] private Image[] seatEffectImages = new Image[3];
        [Tooltip("特效播放时长（秒）")]
        [SerializeField] private float seatEffectSeconds = 0.9f;
        [Tooltip("特效播完后再等多久把副露牌放上桌（秒）")]
        [SerializeField] private float meldRevealDelaySeconds = 0.75f;
        private readonly int[] _meldShownCount = { 0, 0, 0 };
        private readonly bool[] _meldRevealPending = new bool[3];
        private readonly int[] _meldRevealVersion = new int[3];
        private bool _meldBaselinePending = true;

        [Header("操作栏")]
        [Tooltip("可选；预制件未配置时会在运行时自动创建")]
        [SerializeField] private RectTransform actionBar;

        private bool _gameStarted;
        private long _lastResultSeq = -1;
        private string _lastResultRoundId = string.Empty;
        private int _lastResultRound = -1;
        private long _inviteRoomId;
        private bool _everStarted;

        // 发牌音效去重：同一房间同一局只响一次。
        private long _lastDealRoomId;
        private int _lastDealRound = -1;

        // 自动理牌：开局发牌后随机理一次；吃碰杠后自动按最优牌型整理。
        private long _handArrangeRoomId;
        private int _handArrangeRoundIndex = -1;
        private bool _dealHandArranged;
        private int _selfMeldArrangeBaseline = -1;

        // 音效状态对比：只用于轮到自己提示音；摸牌/出牌/碰吃招的播报由动作队列按步骤播放。
        private bool _audioSnapshotReady;
        private bool _suppressAudioUntilPlaying;
        // 开局发牌的第一份带手牌快照只建立动作基线，不把起手发牌当成「摸牌」播动画。
        private bool _initialDealBaselineDone;
        private bool _pendingTurnSound;
        private long _audioRoomId;
        private int _audioRoundIndex = -1;
        private string _audioPrevPhase = string.Empty;
        private int _audioPrevCurrentSeat = -1;

        // 出牌预演：自己打出的牌先在本地播完「飞到牌河 + 报牌」，之后的服务器快照再应用。
        [Tooltip("报牌停留时间（秒）：先看到牌落到桌面、播完报牌，再看到被碰走")]
        [SerializeField] private float discardPresentSeconds = 1.2f;
        [Tooltip("出牌时牌从手牌飞到桌面/牌河的时间（秒）")]
        [SerializeField] private float discardFlySeconds = 0.13f;
        private readonly List<int> _presentedDiscardIds = new List<int>();
        /// <summary>本地预演中的出牌牌面（最后出牌每次推送都会换 Id，牌河渲染要用牌面而不是 Id）。</summary>
        private readonly List<CardInfo> _presentedDiscardCards = new List<CardInfo>();
        private int _presentedDiscardSeat = -1;

        // 动作消息队列：服务端一次操作推一份 GameState，这里把「谁摸牌 → 谁打了哪张牌 → 谁碰走了哪张牌」
        // 拆成动作步骤逐个播完再应用下一份快照；队列不丢消息，服务器推得再快也按顺序一步步走完。
        private readonly Queue<RoomCommand> _actionQueue = new Queue<RoomCommand>();
        private bool _actionRunning;
        private int _actionEpoch;
        private int _selfDiscardVersion;
        private readonly Dictionary<int, int> _prevMeldCounts = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _prevHandCounts = new Dictionary<int, int>();
        private readonly int[] _prevRiverCounts = new int[3 * 64];
        private readonly int[] _prevRiverFlipCounts = new int[3 * 64];
        private int _prevWallRemain;

        // 摸牌动画：牌从牌堆飞到摸牌者的出牌位；翻出的牌盖「摸」徽标停在桌面，进手的牌随后飞进手牌区。
        [Tooltip("摸/翻出的牌在出牌位停留的时间（秒），停留完才播下一步")]
        [SerializeField] private float drawPresentSeconds = 0.6f;
        private bool _snapshotBaselineReady;
        private long _drawRevealRoomId;
        private int _drawRevealRoundIndex = -1;
        // 上一份已处理快照的「最后出牌」：用于判断新出牌、翻牌自动过、被碰走前是否已展示。
        private bool _prevLastValid;
        private int _prevLastSeat = -1;
        private int _prevLastRank;
        private int _prevLastSuit;
        private bool _prevLastIsDraw;

        // 倒计时读秒：同一截止时间只在最后几秒逐秒响一次。
        private const int TickSoundSeconds = 5;
        private long _tickDeadlineMs;
        private int _tickSecond = -1;

        // 运行时操作栏（胡/碰/招/吃/过/自摸/打牌）
        private RectTransform _actionBar;
        private Button _btnClaimHu;
        private Button _btnClaimPeng;
        private Button _btnClaimZhao;
        private Button _btnClaimChi;
        private Button _btnActionPass;
        private Button _btnSelfWin;
        private Button _btnDiscardAction;
        private Button _btnDeclareBao;
        private Button _quadTemplate;
        private readonly List<Button> _activeActionButtons = new List<Button>();
        private readonly List<Button> _quadButtons = new List<Button>();
        private Button _recommendedActionButton;
        private Image _btnRecommendTag;
        // 吃牌提示面板（效果图样式）：吃牌 + 推荐标签 + 组合牌
        private RectTransform _chiPrompt;
        private Text _chiPromptTitle;
        private Image _chiPromptTitleArt;
        private Image _chiPromptBg;
        private RectTransform _chiPromptCards;
        private GameObject _chiPromptRecommend;
        private Image _btnNotRecommendTag;
        private bool _chiButtonNotRecommended;
        // 吃牌多选：面板里每个吃法占一列（舍牌 + 两张手牌三张小牌），点选后按「吃」直接按选中吃法吃。
        private int _chiOptionIndex = -1;
        private string _chiOptionKey = string.Empty;
        private bool _chiOptionPicked;
        // 吃牌列表默认收起，点「吃」按钮后才展开；展开后点某一列直接吃。
        private bool _chiPromptOpen;
        private RectTransform _chiComparePrompt;
        private Text _chiCompareTitle;
        private Image _chiCompareTitleArt;
        private Image _chiCompareBg;
        private RectTransform _chiCompareCards;
        // 当前正在选择比牌列的吃法下标，-1 表示未选择。
        private int _chiCompareOptionIndex = -1;
        private const float ChiPromptSingleWidth = 164.4f;
        private const float ChiPromptOptionPitch = 58f;
        private const float ChiPromptCenterX = 154.8f;
        private const float ChiPromptExpandShift = 10.3f;
        private const float ChiPromptY = 55.2f;
        private const float ChiPromptHeight = 195.7f;
        private const float PromptCardsHeight = 145.3f;
        private const float PromptTileWidth = 43.5f;
        private const float PromptCardsCenterX = 30f;
        private const float PromptTitleOffsetX = 57.8f;
        private const float PromptTitleOffsetY = -9.1f;
        private const float ComparePromptBaseWidth = 184.3f;
        private const float ComparePromptOptionPitch = 68f;
        private const float ComparePromptCenterOffsetX = 12f;
        private const float ComparePromptGapY = 22f;
        private static readonly Color ActionTextColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        private static readonly Color ActionButtonColor = new Color32(0x1F, 0x6F, 0x5B, 0xFF);
        private static readonly Color ActionAccentColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        private static readonly Color ActionGlyphColor = new Color(0.45f, 0.88f, 0.77f, 1f);
        private static readonly Color PassGlyphColor = new Color(0.86f, 0.87f, 0.86f, 1f);
        private const float ActionButtonSize = 111.3f;
        private const float ActionButtonPitch = 168.3f;
        private const float ActionCenterX = 191.6f;
        private const float ActionCenterY = -140.9f;
        private const float TallDiscardWidth = 93.2f;

        private Text _exitButtonText;

        // 顶部牌堆两侧的胡数小徽章文本（左右两位对手）。
        private Text _txtPotLeft;
        private Text _txtPotRight;

        // 按住说话：按钮与录音浮层均来自预制件，代码只做事件绑定。
        private VoiceRecordHud _voiceHud;
        private bool _holdingTalk;
        private bool _talkStarted;
        private bool _voiceUploading;

        // 断线重放/重复广播时同一条录音可能收到多次，3 秒内只播放一次。
        private string _lastVoiceKey;
        private float _lastVoiceAt;

        // 位置相近确认弹窗（H5：确认后保留等待态，服务端确认后自动关闭；8 秒未生效可重试）。
        private LocationConfirmPanel _locationPanel;
        private bool _locationConfirmSent;
        private float _locationConfirmSentAt;

        // 行牌中的解散投票弹窗（不可手动关闭，收到结果后自动关闭）。
        private DissolveVotePanel _votePanel;
        private float _votePanelGraceUntil;
        // 等待阶段的踢人投票弹窗。
        private KickVotePanel _kickVotePanel;
        private float _kickVoteGraceUntil;
        private bool _leavePending;

        // 场结算：本局结算弹窗还开着时先挂起，等玩家关闭后再展示。
        private Api.SessionResult _pendingSession;

        // 横竖屏使用两套预制件：换界面时旧界面的 OnDestroy 不能清理牌局，否则新界面会丢状态。
        internal static bool PreserveStateOnSwap;

        // 布局参数：横屏预制件在 Inspector 里覆盖这些值，竖屏预制件保持默认。
        [Header("布局参数")]
        [SerializeField] private Vector2 actionBarPosition = new Vector2(28f, -60f);
        [SerializeField] private Vector2 actionBarSize = new Vector2(150f, 720f);
        [SerializeField] private Vector2 lastDiscardTextPosition = new Vector2(0f, -125f);
        [SerializeField] private Vector2 lastDiscardCardPosition = new Vector2(0f, -200f);

        protected virtual void Awake()
        {
            // 按效果图统一给牌桌节点赋美术资源与样式。
            ApplyTableArt();

            // 别人的手牌用 Min 档牌面，自己的手牌保持 Mid 档。
            if (opponentHandViews != null)
            {
                foreach (var view in opponentHandViews)
                {
                    if (view != null) view.SetFaceSize(CardView.FaceSize.Min);
                }
            }

            // 回放是只读界面：不绑定任何操作按钮，也不创建准备按钮/操作栏。
            if (ReplaySession.Active) return;

            if (hintButton != null) hintButton.onClick.AddListener(OnHintClicked);
            if (exitButton != null) exitButton.onClick.AddListener(OnExitClicked);
            if (sortButton != null) sortButton.onClick.AddListener(OnSortClicked);
            if (distanceButton != null) distanceButton.onClick.AddListener(OnDistanceClicked);
            if (rulesButton != null) rulesButton.onClick.AddListener(OnRulesClicked);
            if (voiceButton != null) voiceButton.onClick.AddListener(OnVoiceClicked);
            if (switchButton != null) switchButton.onClick.AddListener(OnSwitchClicked);
            if (voteButton != null) voteButton.onClick.AddListener(OnVoteClicked);

            _exitButtonText = exitButton != null ? exitButton.GetComponentInChildren<Text>() : null;
            if (_exitButtonText != null)
            {
                _exitButtonText.resizeTextForBestFit = true;
                _exitButtonText.resizeTextMinSize = 12;
                _exitButtonText.resizeTextMaxSize = 26;
                _exitButtonText.horizontalOverflow = HorizontalWrapMode.Wrap;
                _exitButtonText.verticalOverflow = VerticalWrapMode.Truncate;
            }

            EnsureReadyButton();
            EnsureActionBar();
            BindHoldTalkButton();
            _voiceHud = voiceRecordHud;
            if (_voiceHud != null) _voiceHud.Hide();
            RenameVoiceButtonToChat();
            BuildSpecialCardDisplay();
            if (readyButton != null) readyButton.onClick.AddListener(OnReadyClicked);
            if (inviteButton != null) inviteButton.onClick.AddListener(OnInviteClicked);
            if (changeTableButton != null) changeTableButton.onClick.AddListener(OnChangeTableClicked);
            WireSidebar();
        }

        /// <summary>按效果图给牌桌节点赋图、调色并隐藏旧的纯色占位块。</summary>
        private void ApplyTableArt()
        {
            var bg = transform.Find("_imgBackground");
            if (bg != null) GameArt.Apply(bg.GetComponent<Image>(), "Deal/Background");

            HideNodeByName("_imgGlow");
            HideNodeByName("_imgTableFelt");
            HideNodeByName("_imgTableInner");
            HideNodeByName("_imgRoomBar");

            // 顶部牌堆与两侧胡数徽章
            ApplyImage("_imgDeck", "Deal/DeckIcon", true);
            ApplyImage("_imgPotLeft", "Deal/PotBadge");
            ApplyImage("_imgPotRight", "Deal/PotBadge");
            var potLeft = transform.Find("_imgPotLeft/_txtPotLeft");
            if (potLeft != null) _txtPotLeft = potLeft.GetComponent<Text>();
            var potRight = transform.Find("_imgPotRight/_txtPotRight");
            if (potRight != null) _txtPotRight = potRight.GetComponent<Text>();
            StyleText(_txtPotLeft, 28, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            StyleText(_txtPotRight, 28, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);

            // 中间信息文字（对齐方式沿用预制件：竖屏居中、横屏靠左）
            if (roomInfoText != null)
            {
                roomInfoText.fontSize = 38;
                roomInfoText.color = new Color32(0x06, 0x36, 0x2D, 0xFF);
                roomInfoText.fontStyle = FontStyle.Normal;
                roomInfoText.rectTransform.sizeDelta = new Vector2(760f, 56f);
                roomInfoText.text = string.Empty;
            }
            var antiGambling = transform.Find("_txtAntiGambling") as RectTransform;
            if (antiGambling != null)
            {
                var antiText = antiGambling.GetComponent<Text>();
                if (antiText != null) antiText.fontSize = 48;
                antiGambling.sizeDelta = new Vector2(720f, 64f);
            }
            // 剩余牌数：按效果图直接叠加显示在顶部牌堆图标正中；预制件里 _txtPot 挂在已隐藏的 _imgRoomBar 下，这里移到根节点避免被连带隐藏。
            if (potText != null)
            {
                var potRect = potText.rectTransform;
                if (potRect.parent != transform) potRect.SetParent(transform, false);
                var deck = transform.Find("_imgDeck") as RectTransform;
                Vector2 deckPos = deck != null ? deck.anchoredPosition : new Vector2(0f, 814f);
                potRect.anchorMin = potRect.anchorMax = new Vector2(0.5f, 0.5f);
                potRect.pivot = new Vector2(0.5f, 0.5f);
                potRect.anchoredPosition = deckPos;
                potRect.sizeDelta = new Vector2(120f, 60f);
                if (deck != null) potRect.SetSiblingIndex(deck.GetSiblingIndex() + 1);
                else potRect.SetAsLastSibling();
                potText.gameObject.SetActive(true);
                StyleText(potText, 36, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            }
            if (lastDiscardText != null) lastDiscardText.color = new Color(0.72f, 0.80f, 0.76f, 1f);

            // 邀请 / 准备 / 换桌
            GameArt.Apply(inviteButton != null ? inviteButton.GetComponent<Image>() : null, "Opening/InviteButton");
            var inviteLabel = inviteButton != null ? inviteButton.GetComponentInChildren<Text>(true) : null;
            StyleText(inviteLabel, 38, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            ApplyImage("_btnInvite/_imgInviteWeChat", "Opening/WeChat", true);

            GameArt.Apply(changeTableButton != null ? changeTableButton.GetComponent<Image>() : null, "Opening/ReadyButton");
            var changeLabel = changeTableButton != null ? changeTableButton.GetComponentInChildren<Text>(true) : null;
            if (changeLabel != null)
            {
                changeLabel.fontSize = 38;
                changeLabel.fontStyle = FontStyle.Bold;
                changeLabel.color = new Color32(0x7A, 0x2E, 0x18, 0xFF);
            }

            // 侧边栏与功能按钮图标
            ApplyImage("_btnSidebar", "Deal/BackTab");
            ApplyImage("_btnRules", "Sidebar/RulesIcon");
            ApplyImage("_btnSettings", "Sidebar/SettingsIcon");
            ApplyImage("_btnSupport", "Sidebar/SupportIcon");
            ApplyImage("_btnRecord", "Sidebar/RecordIcon", true);
            ApplyImage("_btnTable", "Sidebar/TableIcon");
            ApplyImage("_btnHint", "Deal/HintIcon");
            ApplyImage("_btnSort", "Deal/SortIcon");
            ApplyImage("_btnDistance", "Deal/DistanceIcon");
            ApplyImage("_btnVote", "Deal/VoteIcon");
            ApplyImage("_btnSwitch", "Deal/SwitchIcon");
            ApplyImage("_btnHoldTalk", "Deal/VoiceIcon");
            ApplyImage("_btnVoice", "Deal/MessageIcon");

            // 圆形图标按钮不显示文字标签（图标自带文字）
            HideChild("_btnHint", "Label");
            HideChild("_btnSort", "Label");
            HideChild("_btnDistance", "Label");
            HideChild("_btnVote", "Label");
            HideChild("_btnSwitch", "Label");
            HideChild("_btnHoldTalk", "Label");
            HideChild("_btnVoice", "Label");

            // 右侧座位镜像布局：头像在右、信息在左（1 号位在右，2 号位在左）
            if (seatViews != null && seatViews.Length > 1 && seatViews[1] != null)
                seatViews[1].SetMirror(true);
        }

        private void ApplyImage(string path, string artName, bool preserveAspect = false, bool sliced = false)
        {
            var node = FindNode(path);
            if (node == null) return;
            GameArt.Apply(node.GetComponent<Image>(), artName, preserveAspect, sliced);
        }

        private void HideChild(string path, string childName)
        {
            var node = FindNode(path + "/" + childName);
            if (node != null) node.gameObject.SetActive(false);
        }

        /// <summary>按路径查找节点；节点被移入侧边栏等容器后仍可按名字兜底找到。</summary>
        private Transform FindNode(string path)
        {
            var node = transform.Find(path);
            if (node != null) return node;

            string leaf = path;
            int slash = path.LastIndexOf('/');
            if (slash >= 0) leaf = path.Substring(slash + 1);
            foreach (var t in transform.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == leaf) return t;
            }
            return null;
        }

        private static void StyleText(Text text, int fontSize, Color color, FontStyle style, TextAnchor alignment)
        {
            if (text == null) return;
            text.fontSize = fontSize;
            text.color = color;
            text.fontStyle = style;
            text.alignment = alignment;
        }

        /// <summary>绑定左侧侧边栏：返回标签切换展开/收起，设置/客服/牌桌三个入口。</summary>
        private void WireSidebar()
        {
            var toggle = transform.Find("_btnSidebar");
            if (toggle != null)
            {
                var btn = toggle.GetComponent<Button>();
                if (btn != null) btn.onClick.AddListener(ToggleSidebar);
            }

            var sidebar = transform.Find("_trSidebar");
            if (sidebar != null) sidebar.gameObject.SetActive(false);

            BindSidebarButton("_btnSettings", OnSettingsClicked);
            BindSidebarButton("_btnSupport", OnSupportClicked);
            BindSidebarButton("_btnRecord", OnRecordClicked);
            BindSidebarButton("_btnTable", OnChangeFaceClicked);

            // 记录侧边栏按钮的原始槽位（从上到下），「牌桌」隐藏时后面的按钮依次上移补齐。
            _sidebarButtons.Clear();
            _sidebarButtonYs.Clear();
            _sidebarTableButton = null;
            foreach (var nodeName in new[] { "_btnRules", "_btnSettings", "_btnSupport", "_btnRecord", "_btnTable" })
            {
                var node = transform.Find("_trSidebar/" + nodeName) as RectTransform;
                if (node == null) continue;
                _sidebarButtons.Add(node);
                _sidebarButtonYs.Add(node.anchoredPosition.y);
                if (nodeName == "_btnTable") _sidebarTableButton = node;
            }

            // 侧边栏打开时点屏幕任意位置都能关闭：全屏透明点击层放在遮罩和按钮下面，跟随侧边栏一起显隐。
            if (sidebar != null)
            {
                var go = new GameObject("_sidebarCatcher", typeof(RectTransform), typeof(Image), typeof(Button));
                var rect = (RectTransform)go.transform;
                rect.SetParent(sidebar, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                var img = go.GetComponent<Image>();
                img.color = new Color(0f, 0f, 0f, 0f);
                img.raycastTarget = true;
                var catcher = go.GetComponent<Button>();
                catcher.transition = Selectable.Transition.None;
                catcher.onClick.AddListener(CloseSidebar);
            }
        }

        private readonly List<RectTransform> _sidebarButtons = new List<RectTransform>();
        private readonly List<float> _sidebarButtonYs = new List<float>();
        private RectTransform _sidebarTableButton;

        /// <summary>「牌桌」入口只在牌局未开始时显示；开局后隐藏，后面的按钮自动上移补齐位置。</summary>
        private void RefreshSidebarButtons(RoomState room)
        {
            if (_sidebarButtons.Count == 0) return;
            bool showTable = room != null && room.State == 1 && !_gameStarted;
            int slot = 0;
            for (int i = 0; i < _sidebarButtons.Count; i++)
            {
                var btn = _sidebarButtons[i];
                if (btn == null) continue;
                bool visible = btn != _sidebarTableButton || showTable;
                if (btn.gameObject.activeSelf != visible) btn.gameObject.SetActive(visible);
                if (!visible) continue;
                if (slot < _sidebarButtonYs.Count)
                {
                    var pos = btn.anchoredPosition;
                    float y = _sidebarButtonYs[slot];
                    if (!Mathf.Approximately(pos.y, y)) btn.anchoredPosition = new Vector2(pos.x, y);
                }
                slot++;
            }
        }

        private void BindSidebarButton(string nodeName, UnityEngine.Events.UnityAction action)
        {
            var node = transform.Find("_trSidebar/" + nodeName);
            if (node == null) return;
            var btn = node.GetComponent<Button>();
            if (btn != null) btn.onClick.AddListener(action);
        }

        private void ToggleSidebar()
        {
            var sidebar = transform.Find("_trSidebar");
            if (sidebar != null) sidebar.gameObject.SetActive(!sidebar.gameObject.activeSelf);
        }

        private void CloseSidebar()
        {
            var sidebar = transform.Find("_trSidebar");
            if (sidebar != null) sidebar.gameObject.SetActive(false);
        }

        private void OnSettingsClicked()
        {
            CloseSidebar();
            if (uiManager == null) return;
            var panel = uiManager.Show<SettingsPanel>();
            if (panel == null) return;
            panel.LeaveRoom = OnExitClicked;
            panel.ViewRules = OnRulesClicked;
        }

        private void OnSupportClicked()
        {
            CloseSidebar();
            if (uiManager == null) return;
            uiManager.Show<ContactSupportPanel>();
        }

        private void OnRecordClicked()
        {
            CloseSidebar();
            if (uiManager == null) return;
            uiManager.Show<RecentHistoryPanel>();
        }

        private void OnChangeFaceClicked()
        {
            CloseSidebar();
            if (uiManager == null) return;
            uiManager.Show<ChangeFacePanel>();
        }

        protected virtual void Start()
        {
            if (ReplaySession.Active)
            {
                StartReplay();
                return;
            }

            TableManager.Init();
            TableManager.RoomUpdated += RenderRoom;
            TableManager.GameStarted += OnGameStarted;
            TableManager.ActionFailed += OnActionFailed;
            TableManager.LeftRoom += BackToLobby;
            TableManager.LocationConflict += OnLocationConflict;
            TableManager.VoiceReceived += OnVoiceReceived;
            TableManager.GameResultReceived += OnGameResultReceived;
            TableManager.VoteResultReceived += OnVoteResult;
            TableManager.KickVoteResultReceived += OnKickVoteResult;
            TableManager.VoiceRevokedReceived += OnVoiceRevoked;
            TableManager.SessionResultReceived += OnSessionResultReceived;
            if (uiManager != null) uiManager.PanelClosed += OnPanelClosed;

            if (handView != null) handView.PlayRequested += OnCardDraggedToPlay;

            // 横竖屏换预制件时沿用“本局是否已开局”，否则切换后状态文案会退回「等待开局」。
            _gameStarted = TableManager.IsGameStarted;

            var room = TableManager.Room ?? PlayerData.PendingRoom;
            if (room != null)
            {
                if (TableManager.Room == null)
                {
                    // 首次进桌：先写入房间数据并同步一次，随后由服务端推送刷新。
                    TableManager.SetRoom(room);
                    RequestRoomSync(room);
                }
                else
                {
                    // 换预制件：牌局状态仍在，直接按当前房间重绘。
                    RenderRoom(room);
                }
            }
            // 没有房间数据时保持空牌桌，等待服务端推送
            RefreshVoteButton(TableManager.Room);
        }

        protected virtual void OnDestroy()
        {
            // 回放没有注册网络事件，也不需要清理牌局。
            if (ReplaySession.Active) return;

            if (handView != null) handView.PlayRequested -= OnCardDraggedToPlay;

            TableManager.RoomUpdated -= RenderRoom;
            TableManager.GameStarted -= OnGameStarted;
            TableManager.ActionFailed -= OnActionFailed;
            TableManager.LeftRoom -= BackToLobby;
            TableManager.LocationConflict -= OnLocationConflict;
            TableManager.VoiceReceived -= OnVoiceReceived;
            TableManager.GameResultReceived -= OnGameResultReceived;
            TableManager.VoteResultReceived -= OnVoteResult;
            TableManager.KickVoteResultReceived -= OnKickVoteResult;
            TableManager.VoiceRevokedReceived -= OnVoiceRevoked;
            TableManager.SessionResultReceived -= OnSessionResultReceived;
            if (uiManager != null) uiManager.PanelClosed -= OnPanelClosed;
            VoiceRecorder.Cancel();

            // 横竖屏换预制件时保留牌局，交给新界面继续显示；正常离开牌桌才清理。
            if (PreserveStateOnSwap) PreserveStateOnSwap = false;
            else TableManager.Dispose();
        }

        protected virtual void Update()
        {
            if (ReplaySession.Active)
            {
                TickReplay();
                return;
            }

            if (_huHintPanel != null && _huHintPanel.gameObject.activeSelf && Time.unscaledTime >= _huHintHideAt)
                HideHuHintPanel();

            UpdateRecommendFx();
            UpdateVoiceHud();
            RefreshCountdown();
            RefreshVoteCooldown();
            TickVotePanelGrace();
            TickKickVotePanelGrace();
            TickLocationConfirm();
        }

        /// <summary>用服务端下发的绝对截止时间刷新牌桌倒计时（mm:ss）。</summary>
        private void RefreshCountdown()
        {
            if (countdownText == null) return;

            var room = TableManager.Room;
            if (room == null)
            {
                ClearCountdown();
                return;
            }

            if (room.State == 2 && room.DeadlineAtMs > 0)
            {
                long remainMs = room.DeadlineAtMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                countdownText.text = FormatCountdown(remainMs);
                PlayTickIfNeeded(room.DeadlineAtMs, Mathf.Max(0, Mathf.CeilToInt(remainMs / 1000f)));
                return;
            }

            // 匹配场结算后等待开局：到点服务端解散房间，这里显示剩余等待时间。
            if (room.WaitDeadlineMs > 0)
            {
                _tickDeadlineMs = 0;
                _tickSecond = -1;
                long waitMs = room.WaitDeadlineMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                countdownText.text = waitMs > 0 ? FormatCountdown(waitMs) : string.Empty;
                return;
            }

            ClearCountdown();
        }

        private void ClearCountdown()
        {
            _tickDeadlineMs = 0;
            _tickSecond = -1;
            if (countdownText.text.Length > 0) countdownText.text = string.Empty;
            PlaceCountdown(-1);
        }

        /// <summary>最后几秒逐秒播放倒计时音效；同一截止时间内不重复。</summary>
        private void PlayTickIfNeeded(long deadlineMs, int remainSeconds)
        {
            if (deadlineMs != _tickDeadlineMs)
            {
                _tickDeadlineMs = deadlineMs;
                _tickSecond = -1;
            }

            if (remainSeconds <= 0 || remainSeconds > TickSoundSeconds) return;
            if (remainSeconds == _tickSecond) return;

            _tickSecond = remainSeconds;
            GameAudio.PlayTick();
        }

        private static string FormatCountdown(long remainMs)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(remainMs / 1000f));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        // ============================== 渲染 ==============================

        /// <summary>断线重连后由 AppBootstrap 调用，刷新牌局数据。</summary>
        public void ApplyRoom(RoomState room)
        {
            TableManager.SetRoom(room);
        }

        private void RenderRoom(RoomState room)
        {
            if (room == null) return;

            // 服务端每次推送都会原地改写同一个 RoomState，这里先做一份快照：
            // 动作队列里的每一步、每一段动画都必须看到「那一刻」的牌局，否则会被后续推送改掉。
            room = SnapshotRoom(room);

            // 换房间/换局：作废正在播的动作与队列，重建识别基线（避免旧局状态写回新局）。
            if (room.RoomId != _drawRevealRoomId || room.RoundIndex != _drawRevealRoundIndex)
            {
                bool roomChanged = room.RoomId != _drawRevealRoomId;
                _drawRevealRoomId = room.RoomId;
                _drawRevealRoundIndex = room.RoundIndex;
                _actionEpoch++;
                _selfDiscardVersion++;
                _actionQueue.Clear();
                // 局间等待新一局时保留上一局蹚出牌/副露，真正进入新一局（GameStart 或行牌快照）再清空全部显示。
                if (roomChanged || room.State == 2 || !_everStarted) ClearAllRoundDisplay();
                _presentedDiscardIds.Clear();
                _presentedDiscardCards.Clear();
                _presentedDiscardSeat = -1;
                ResetMeldRevealState();
                _initialDealBaselineDone = false;
                CaptureActionBaseline(room);
            }

            // 出牌权限按服务器最新状态立即同步：状态文字/吃碰动画可能先于队列渲染完成，
            // 若等 RenderRoomInternal 才更新，轮到自己出牌时拖牌会被上一状态的开关挡住。
            if (handView != null) handView.SetDragPlayEnabled(CanSelfDiscard(room));

            // 每份快照都按到达顺序进队列，由唯一的执行协程播完当前动作再处理下一份（不丢消息、不跳步）。
            EnqueueCommand(new SnapshotCommand { Room = room });
        }

        // ============================== 动作消息队列 ==============================

        private enum StepKind
        {
            Discard,
            Meld,
            Draw,
        }

        /// <summary>一个动作步骤：谁出了哪张牌 / 谁碰走哪张牌 / 谁摸了牌。</summary>
        private sealed class ActionStep
        {
            public StepKind Kind;
            public RoomState Room;
            public int Seat;
            public CardInfo Card;
            public bool IsFlip;
            /// <summary>落点在牌河（翻牌自动过 / 出牌即被取走）；false 表示落在中央待响应区。</summary>
            public bool ToRiver;
            /// <summary>起点在中央待响应区（翻牌自动过：牌从中央飞入牌河）。</summary>
            public bool FromCenter;
            /// <summary>出牌后马上被碰/吃走：牌先留在落位，由紧接着的副露步骤飞向副露区。</summary>
            public bool TakenAway;
            /// <summary>这张摸/翻牌的大牌在本快照里已经进入牌河（翻牌自动过等），铺牌河时隐藏对应河牌避免重复/闪动。</summary>
            public bool InRiver;
            /// <summary>本动作对应的牌河牌 Id（按精确 Id 隐藏，避免同牌面旧河牌被误删）。</summary>
            public int RiverCardId;
            public CardInfo Face;
            public MeldInfo Meld;
            public int MeldColumn = -1;
            public int MeldTotal;
        }

        private abstract class RoomCommand
        {
        }

        private sealed class SnapshotCommand : RoomCommand
        {
            public RoomState Room;
        }

        /// <summary>本局结算也进入动作队列，等前面的飞牌/吃碰音效播完后再弹结算界面。</summary>
        private sealed class GameResultCommand : RoomCommand
        {
            public Api.GameResult Result;
            public RoomState Room;
        }

        private sealed class SelfDiscardCommand : RoomCommand
        {
            public RoomState Room;
            /// <summary>打出的牌（一次打出多张时按出牌顺序排列）。</summary>
            public readonly List<CardInfo> Cards = new List<CardInfo>();
            public bool HandAlreadyRemoved;

            public bool Contains(int cardId)
            {
                for (int i = 0; i < Cards.Count; i++)
                {
                    if (Cards[i] != null && Cards[i].Id == cardId) return true;
                }
                return false;
            }
        }

        private sealed class PopInRequest
        {
            public int View;
            public int FromColumn;
            public int Total;
        }

        private void EnqueueCommand(RoomCommand command)
        {
            if (command == null) return;
            _actionQueue.Enqueue(command);
            if (!_actionRunning) StartCoroutine(RunActionQueue());
        }

        /// <summary>
        /// 唯一动作执行器：一次只播一个步骤，每一步都等动画/播报播完再继续，
        /// 队列里积压再多也按到达顺序逐步走完，不会被后来的快照覆盖。
        /// </summary>
        private IEnumerator RunActionQueue()
        {
            _actionRunning = true;
            while (_actionQueue.Count > 0)
            {
                int epoch = _actionEpoch;
                var command = _actionQueue.Dequeue();
                if (command == null) continue;

                if (command is SelfDiscardCommand selfDiscard)
                {
                    yield return StartCoroutine(RunSelfDiscard(selfDiscard));
                    if (_actionEpoch != epoch) ClearTableCard();
                    continue;
                }

                if (command is GameResultCommand gameResult)
                {
                    if (_actionEpoch == epoch) PresentGameResult(gameResult.Result, gameResult.Room);
                    continue;
                }

                var snapshot = command as SnapshotCommand;
                if (snapshot == null || snapshot.Room == null) continue;

                var room = snapshot.Room;
                var steps = BuildActionSteps(room);
                var popIns = new List<PopInRequest>();
                CollectPendingRiverHides(room, steps);

                for (int i = 0; i < steps.Count; i++)
                {
                    if (_actionEpoch != epoch) break;
                    var step = steps[i];
                    if (step == null) continue;
                    ReleasePendingRiverHide(room, step);

                    // 同一座位连续吃两个及以上（如吃牌带比牌整列）：合成一次动画同时播放。
                    if (IsChiMeldStep(step))
                    {
                        int groupEnd = i;
                        while (groupEnd + 1 < steps.Count && IsChiGroupMember(step, steps[groupEnd + 1]))
                        {
                            groupEnd++;
                            ReleasePendingRiverHide(room, steps[groupEnd]);
                        }
                        if (groupEnd > i)
                        {
                            yield return StartCoroutine(RunMeldGroupStep(steps.GetRange(i, groupEnd - i + 1), popIns));
                            i = groupEnd;
                            continue;
                        }
                    }

                    switch (step.Kind)
                    {
                        case StepKind.Discard:
                            yield return StartCoroutine(RunDiscardStep(step));
                            break;
                        case StepKind.Meld:
                            yield return StartCoroutine(RunMeldStep(step, popIns));
                            break;
                        case StepKind.Draw:
                            yield return StartCoroutine(RunDrawStep(step));
                            break;
                    }
                }
                _pendingRiverHideRefs.Clear();

                if (_actionEpoch != epoch)
                {
                    ClearTableCard();
                    continue;
                }

                // 新副露的列数在整份快照渲染前一次性放行。
                for (int i = 0; i < popIns.Count; i++)
                {
                    int view = popIns[i].View;
                    if (view >= 0 && view < _meldShownCount.Length)
                        _meldShownCount[view] = popIns[i].Total;
                }

                ApplyRoomRender(room);
            }
            _actionRunning = false;
            TryFlushPendingSession();
        }

        /// <summary>
        /// 对比上一份快照，把这份快照里的变化拆成按发生顺序排列的动作步骤：
        /// 出牌（含被碰走的那张）/ 副露 / 摸牌。
        /// </summary>
        private struct RiverAddition
        {
            public int Id;
            public int Seat;
            public int Rank;
            public int Suit;
            public bool IsFlip;
        }

        /// <summary>当前快照里还没轮到展示的大牌对应的牌河牌 Id：轮到它之前先从牌河隐藏，避免牌河先出现再变出牌再回牌河。</summary>
        private readonly Dictionary<int, int> _pendingRiverHideRefs = new Dictionary<int, int>();

        private List<ActionStep> BuildActionSteps(RoomState room)
        {
            var steps = new List<ActionStep>();
            if (room == null)
            {
                CaptureActionBaseline(null);
                return steps;
            }

            bool inGame = room.State == 2 && _gameStarted && room.Phase != "finished";
            if (!inGame || !_snapshotBaselineReady)
            {
                CaptureActionBaseline(room);
                return steps;
            }

            // 开局发牌：第一份带手牌的行牌快照只建立基线，不把起手发牌当成「摸牌」播动画。
            if (!_initialDealBaselineDone)
            {
                bool hasDealtHand = false;
                foreach (var seat in room.Seats)
                {
                    if (seat.CardCount > 0)
                    {
                        hasDealtHand = true;
                        break;
                    }
                }
                if (!hasDealtHand)
                {
                    CaptureActionBaseline(room);
                    return steps;
                }
                _initialDealBaselineDone = true;
                _suppressAudioUntilPlaying = false;
                _pendingTurnSound = true;
                CaptureActionBaseline(room);
                return steps;
            }

            // 开局后的第一份行牌快照只建立基线：起手发牌不算「摸牌」。
            if (_suppressAudioUntilPlaying)
            {
                _suppressAudioUntilPlaying = false;
                _pendingTurnSound = true;
                CaptureActionBaseline(room);
                return steps;
            }

            bool canPresent = cardPrefab != null;
            bool canDiscardPresent = canPresent && playAreaRoots != null && playAreaRoots.Length > 0;

            var lastCard = LastDiscardCard(room);
            int lastSeat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
            bool newLast = lastCard != null && IsNewLastDiscard(lastCard, lastSeat, room.LastCardIsDraw);
            // 牌墙减少说明这次动作里发生过摸牌：自动碰/招的「先摸牌再碰」靠它识别。
            bool drewInAction = room.WallRemain < _prevWallRemain;

            // ---------- 1) 新副露（碰/吃/招/垅/比） ----------
            var newMelds = new List<(SeatInfo seat, MeldInfo meld, int column, int total)>();
            foreach (var seat in room.Seats)
            {
                int prev = _prevMeldCounts.TryGetValue(seat.Seat, out int c) ? c : 0;
                if (seat.Melds.Count <= prev) continue;

                int column = 0;
                int total = 0;
                foreach (var m in seat.Melds)
                    if (m != null && m.Cards != null && m.Cards.Count > 0) total++;

                for (int i = 0; i < seat.Melds.Count; i++)
                {
                    var m = seat.Melds[i];
                    if (m == null || m.Cards == null || m.Cards.Count == 0) continue;
                    if (i >= prev) newMelds.Add((seat, m, column, total));
                    column++;
                }
            }

            // ---------- 2) 出牌步骤 ----------
            var shownDiscardKeys = new HashSet<int>();
            List<RiverAddition> riverAdds = null;
            if (canDiscardPresent)
            {
                riverAdds = CollectRiverAdditions(room);
                // 翻牌自动过入牌河时 last_discard 同时指向这张牌：交给 2c 按「翻牌过」播，不按普通出牌处理。
                var riverFlipKeys = new HashSet<int>();
                for (int i = 0; i < riverAdds.Count; i++)
                {
                    var add = riverAdds[i];
                    if (add.IsFlip) riverFlipKeys.Add(RiverKey(add.Seat, add.Rank, add.Suit));
                }

                // 2a) 副露取走了他家舍牌/翻牌，且这张牌还没播过（服务端「有碰必碰」自动执行，
                //     同一份快照里舍牌已被取走）：先补一步「摸牌翻出」或「出牌落桌」，再播副露。
                foreach (var item in newMelds)
                {
                    var meld = item.meld;
                    if (meld.FromSeat < 0) continue;

                    var source = meld.Cards[meld.Cards.Count - 1];
                    if (IsLocallyPresented(source)) continue;

                    // 翻牌人自己碰/招自己的翻牌：FromSeat == 自己，先播「翻牌」再播副露。
                    if (meld.FromSeat == item.seat.Seat)
                    {
                        if (!WasLastDiscardShown(meld.FromSeat, source) && HandTargetOf(room, meld.FromSeat) != null)
                        {
                            steps.Add(new ActionStep
                            {
                                Kind = StepKind.Draw,
                                Room = room,
                                Seat = meld.FromSeat,
                                Face = source,
                                IsFlip = true,
                                TakenAway = true,
                            });
                        }
                        continue;
                    }

                    // 已经展示过的牌（上一次快照停在中央待响应区/牌河）由副露步骤直接飞走，不重播。
                    if (WasLastDiscardShown(meld.FromSeat, source)) continue;

                    if (drewInAction)
                    {
                        // 本次动作里先摸牌翻出，再被碰/招走：先看到翻牌，再看到被取走。
                        if (HandTargetOf(room, meld.FromSeat) != null)
                        {
                            steps.Add(new ActionStep
                            {
                                Kind = StepKind.Draw,
                                Room = room,
                                Seat = meld.FromSeat,
                                Face = source,
                                IsFlip = true,
                                TakenAway = true,
                            });
                        }
                    }
                    else
                    {
                        int sourceId = FindRiverAddId(riverAdds, meld.FromSeat, source);
                        steps.Add(new ActionStep
                        {
                            Kind = StepKind.Discard,
                            Room = room,
                            Seat = meld.FromSeat,
                            Card = source,
                            IsFlip = false,
                            ToRiver = true,
                            TakenAway = true,
                            InRiver = sourceId > 0,
                            RiverCardId = sourceId,
                        });
                        shownDiscardKeys.Add(RiverKey(meld.FromSeat, source.Rank, source.Suit));
                    }
                }

                // 2b) 最后出牌指向一张新打出的牌（非翻牌、且不在牌河自动过里）：玩家主动打出，停在待响应区。
                if (newLast && !room.LastCardIsDraw && lastCard != null && !IsLocallyPresented(lastCard) &&
                    !WasLastDiscardShown(lastSeat, lastCard) &&
                    !riverFlipKeys.Contains(RiverKey(lastSeat, lastCard.Rank, lastCard.Suit)))
                {
                    int lastDiscardRiverId = FindRiverAddId(riverAdds, lastSeat, lastCard);
                    steps.Add(new ActionStep
                    {
                        Kind = StepKind.Discard,
                        Room = room,
                        Seat = lastSeat,
                        Card = lastCard,
                        IsFlip = false,
                        ToRiver = false,
                        InRiver = lastDiscardRiverId > 0,
                        RiverCardId = lastDiscardRiverId,
                    });
                    shownDiscardKeys.Add(RiverKey(lastSeat, lastCard.Rank, lastCard.Suit));
                }

                // 2c) 牌河新增（翻牌自动过入牌河、出牌后下家接着摸牌等）：2a/2b 没覆盖到的才单独播。
                // last_discard 指向的翻牌自动过是这份快照里最后发生的动作，放到其余牌河新增之后再播，避免先播后手动作。
                var deferredLastFlipSteps = new List<ActionStep>();
                for (int i = 0; i < riverAdds.Count; i++)
                {
                    var add = riverAdds[i];
                    int key = RiverKey(add.Seat, add.Rank, add.Suit);
                    if (shownDiscardKeys.Contains(key)) continue;

                    var card = new CardInfo
                    {
                        Id = add.Id > 0 ? add.Id : ProtoMapper.FaceDeckId(add.Rank, add.Suit, 0),
                        Rank = add.Rank,
                        Suit = add.Suit,
                    };
                    if (IsLocallyPresented(card)) continue;

                    bool shownAtCenter = add.IsFlip && WasLastDiscardShown(add.Seat, add.Rank, add.Suit);
                    int riverCardId = add.Id > 0 ? add.Id : FindLastRiverCardId(room, add.Seat, add.Rank, add.Suit);
                    bool isLastFlip = add.IsFlip && lastCard != null && add.Seat == lastSeat &&
                        add.Rank == lastCard.Rank && add.Suit == (lastCard.Suit == 1 ? 1 : 0);
                    var target = isLastFlip ? deferredLastFlipSteps : steps;
                    if (add.IsFlip && !shownAtCenter)
                    {
                        // 翻牌直接自动过入牌河：先看到「翻牌」，再看到「翻牌过」。
                        target.Add(new ActionStep
                        {
                            Kind = StepKind.Draw,
                            Room = room,
                            Seat = add.Seat,
                            Face = card,
                            IsFlip = true,
                            TakenAway = true,
                            InRiver = riverCardId > 0,
                            RiverCardId = riverCardId,
                        });
                    }

                    target.Add(new ActionStep
                    {
                        Kind = StepKind.Discard,
                        Room = room,
                        Seat = add.Seat,
                        Card = card,
                        IsFlip = add.IsFlip,
                        ToRiver = true,
                        FromCenter = add.IsFlip,
                        InRiver = riverCardId > 0,
                        RiverCardId = riverCardId,
                    });
                }
                if (deferredLastFlipSteps.Count > 0) steps.AddRange(deferredLastFlipSteps);
            }

            // ---------- 3) 副露步骤：谁碰/吃/招走了谁的哪张牌 ----------
            foreach (var item in newMelds)
            {
                steps.Add(new ActionStep
                {
                    Kind = StepKind.Meld,
                    Room = room,
                    Seat = item.seat.Seat,
                    Meld = item.meld,
                    MeldColumn = item.column,
                    MeldTotal = item.total,
                });
            }

            // ---------- 4) 摸牌步骤：谁摸牌 / 翻牌 ----------
            if (canPresent)
            {
                // 4a) 翻牌：last_discard 是刚摸出的那张牌（优先于手牌数变化，能看清牌面）。
                var drewSeats = new HashSet<int>();
                if (newLast && room.LastCardIsDraw && lastCard != null && lastCard.Id != 0 &&
                    !IsLocallyPresented(lastCard) && HandTargetOf(room, lastSeat) != null)
                {
                    steps.Add(new ActionStep { Kind = StepKind.Draw, Room = room, Seat = lastSeat, Face = lastCard, IsFlip = true });
                    drewSeats.Add(lastSeat);
                }

                // 4b) 手牌数增加（补牌 / 庄家首摸进手）：没有翻牌步骤时才补「摸牌」。
                foreach (var seat in room.Seats)
                {
                    if (drewSeats.Contains(seat.Seat)) continue;
                    int prevHand = _prevHandCounts.TryGetValue(seat.Seat, out int h) ? h : 0;
                    if (seat.CardCount <= prevHand) continue;
                    if (HandTargetOf(room, seat.Seat) == null) continue;
                    steps.Add(new ActionStep { Kind = StepKind.Draw, Room = room, Seat = seat.Seat, Face = null });
                }
            }

            CaptureActionBaseline(room);
            return steps;
        }

        private void CaptureActionBaseline(RoomState room)
        {
            _prevMeldCounts.Clear();
            _prevHandCounts.Clear();
            _prevLastValid = false;
            _prevLastSeat = -1;
            _prevLastRank = 0;
            _prevLastSuit = 0;
            _prevLastIsDraw = false;
            _prevWallRemain = 0;
            _snapshotBaselineReady = room != null;
            if (room == null)
            {
                Array.Clear(_prevRiverCounts, 0, _prevRiverCounts.Length);
                Array.Clear(_prevRiverFlipCounts, 0, _prevRiverFlipCounts.Length);
                return;
            }

            _prevWallRemain = room.WallRemain;
            foreach (var seat in room.Seats)
            {
                _prevMeldCounts[seat.Seat] = seat.Melds != null ? seat.Melds.Count : 0;
                _prevHandCounts[seat.Seat] = seat.CardCount;
            }

            var card = LastDiscardCard(room);
            if (card != null)
            {
                _prevLastValid = true;
                _prevLastSeat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
                _prevLastRank = card.Rank;
                _prevLastSuit = card.Suit;
                _prevLastIsDraw = room.LastCardIsDraw;
            }

            CollectRiver(room, _prevRiverCounts, _prevRiverFlipCounts);
        }

        private bool IsNewLastDiscard(CardInfo card, int seat, bool isDraw)
        {
            if (card == null) return false;
            if (!_prevLastValid) return true;
            return _prevLastSeat != seat || _prevLastRank != card.Rank || _prevLastSuit != card.Suit ||
                   _prevLastIsDraw != isDraw;
        }

        private bool WasLastDiscardShown(int seat, CardInfo card)
        {
            return card != null && WasLastDiscardShown(seat, card.Rank, card.Suit);
        }

        private bool WasLastDiscardShown(int seat, int rank, int suit)
        {
            return _prevLastValid && _prevLastSeat == seat && _prevLastRank == rank && _prevLastSuit == suit;
        }

        private bool IsLocallyPresented(CardInfo card)
        {
            if (card == null) return false;
            for (int i = 0; i < _presentedDiscardCards.Count; i++)
            {
                var c = _presentedDiscardCards[i];
                if (c != null && c.Rank == card.Rank && c.Suit == card.Suit) return true;
            }
            return false;
        }

        private static int RiverKey(int seat, int rank, int suit)
        {
            return seat * 256 + rank * 16 + suit;
        }

        private static void CollectRiver(RoomState room, int[] total, int[] flips)
        {
            if (total != null) Array.Clear(total, 0, total.Length);
            if (flips != null) Array.Clear(flips, 0, flips.Length);
            if (room == null || total == null) return;

            var map = room.GetPlayedSeatMap();
            if (map == null) return;
            foreach (var id in room.TableCards)
            {
                if (id <= 0) continue;
                if (!map.TryGetValue(id, out int seat) || seat < 0 || seat >= 3) continue;
                var info = ChangPaiCard.GetById(id);
                if (info == null || info.Rank < 1 || info.Rank > 10) continue;
                int suit = info.Suit == 1 ? 1 : 0;
                int index = seat * 64 + info.Rank * 4 + suit;
                if (index < 0 || index >= total.Length) continue;
                total[index]++;
                if (flips != null && index < flips.Length && room.TableCardFlips != null &&
                    room.TableCardFlips.TryGetValue(id, out bool isFlip) && isFlip)
                    flips[index]++;
            }
        }

        private static bool ContainsRiverAdd(List<RiverAddition> additions, int seat, CardInfo card)
        {
            if (additions == null || card == null) return false;
            int suit = card.Suit == 1 ? 1 : 0;
            for (int i = 0; i < additions.Count; i++)
            {
                var add = additions[i];
                if (add.Seat == seat && add.Rank == card.Rank && add.Suit == suit) return true;
            }
            return false;
        }

        private static bool ContainsRiverAdd(List<RiverAddition> additions, int seat, int rank, int suit)
        {
            if (additions == null) return false;
            suit = suit == 1 ? 1 : 0;
            for (int i = 0; i < additions.Count; i++)
            {
                var add = additions[i];
                if (add.Seat == seat && add.Rank == rank && add.Suit == suit) return true;
            }
            return false;
        }

        private static int CountRiverFace(RoomState room, int seat, CardInfo card)
        {
            if (room == null || room.TableCards == null || card == null) return 0;
            var map = room.GetPlayedSeatMap();
            if (map == null) return 0;
            int suit = card.Suit == 1 ? 1 : 0;
            int count = 0;
            foreach (var id in room.TableCards)
            {
                if (id <= 0 || !map.TryGetValue(id, out int s) || s != seat) continue;
                var info = ChangPaiCard.GetById(id);
                if (info == null) continue;
                if (info.Rank == card.Rank && (info.Suit == 1 ? 1 : 0) == suit) count++;
            }
            return count;
        }

        private static int FindLastRiverCardId(RoomState room, int seat, CardInfo card)
        {
            if (room == null || room.TableCards == null || card == null) return 0;
            return FindLastRiverCardId(room, seat, card.Rank, card.Suit);
        }

        private static int FindLastRiverCardId(RoomState room, int seat, int rank, int suit)
        {
            if (room == null || room.TableCards == null) return 0;
            var map = room.GetPlayedSeatMap();
            if (map == null) return 0;
            suit = suit == 1 ? 1 : 0;
            int found = 0;
            foreach (var id in room.TableCards)
            {
                if (id <= 0 || !map.TryGetValue(id, out int s) || s != seat) continue;
                var info = ChangPaiCard.GetById(id);
                if (info == null) continue;
                if (info.Rank == rank && (info.Suit == 1 ? 1 : 0) == suit) found = id;
            }
            return found;
        }

        private List<RiverAddition> CollectRiverAdditions(RoomState room)
        {
            var result = new List<RiverAddition>();
            if (room == null || room.TableCards == null) return result;

            var map = room.GetPlayedSeatMap();
            if (map == null) return result;

            // 按牌河顺序逐张识别新增牌，保留精确牌 Id，避免同面多张牌时隐藏错牌或步骤顺序错乱。
            var seen = new int[_prevRiverCounts.Length];
            foreach (var id in room.TableCards)
            {
                if (id <= 0 || !map.TryGetValue(id, out int seat) || seat < 0 || seat >= 3) continue;
                var info = ChangPaiCard.GetById(id);
                if (info == null || info.Rank < 1 || info.Rank > 10) continue;
                int suit = info.Suit == 1 ? 1 : 0;
                int index = seat * 64 + info.Rank * 4 + suit;
                if (index < 0 || index >= seen.Length) continue;
                seen[index]++;
                if (seen[index] <= _prevRiverCounts[index]) continue;
                bool isFlip = room.TableCardFlips != null &&
                              room.TableCardFlips.TryGetValue(id, out bool flip) && flip;
                result.Add(new RiverAddition
                {
                    Id = id,
                    Seat = seat,
                    Rank = info.Rank,
                    Suit = suit,
                    IsFlip = isFlip,
                });
            }
            return result;
        }

        private static int FindRiverAddId(List<RiverAddition> additions, int seat, CardInfo card)
        {
            if (additions == null || card == null) return 0;
            int suit = card.Suit == 1 ? 1 : 0;
            int id = 0;
            for (int i = 0; i < additions.Count; i++)
            {
                var add = additions[i];
                if (add.Seat == seat && add.Rank == card.Rank && add.Suit == suit && add.Id > 0) id = add.Id;
            }
            return id;
        }

        private void CollectPendingRiverHides(RoomState room, List<ActionStep> steps)
        {
            _pendingRiverHideRefs.Clear();
            if (room == null || steps == null) return;
            for (int i = 0; i < steps.Count; i++)
            {
                int id = ResolveStepRiverCardId(room, steps[i]);
                if (id <= 0) continue;
                _pendingRiverHideRefs.TryGetValue(id, out int count);
                _pendingRiverHideRefs[id] = count + 1;
            }
        }

        private void ReleasePendingRiverHide(RoomState room, ActionStep step)
        {
            int id = ResolveStepRiverCardId(room, step);
            if (id <= 0 || !_pendingRiverHideRefs.TryGetValue(id, out int count)) return;
            if (count <= 1) _pendingRiverHideRefs.Remove(id);
            else _pendingRiverHideRefs[id] = count - 1;
        }

        private static int ResolveStepRiverCardId(RoomState room, ActionStep step)
        {
            if (step == null) return 0;
            CardInfo card = null;
            if (step.Kind == StepKind.Discard) card = step.Card;
            else if (step.Kind == StepKind.Draw) card = step.Face;
            if (card == null) return 0;
            if (step.RiverCardId > 0) return step.RiverCardId;
            if (!step.InRiver) return 0;
            return FindLastRiverCardId(room, step.Seat, card);
        }

        private CardView SpawnFlyCard(CardInfo card)
        {
            if (cardPrefab == null || card == null) return null;

            var fly = Instantiate(cardPrefab, transform);
            fly.name = "_discardFlightTemp";
            var rect = fly.Rect;
            PlaceBeforeHudLayer(rect);
            float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);
            rect.sizeDelta = new Vector2(prefabWidth, prefabWidth * MinCardAspect);
            fly.SetFaceSize(CardView.FaceSize.Mid);
            fly.Bind(card);
            DisableInteraction(fly);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            return fly;
        }

        private IEnumerator MoveFlyCard(CardView fly, Vector3 from, Vector3 to, float duration,
            float startScale, float endScale, int epoch)
        {
            if (fly == null) yield break;

            var rect = fly.Rect;
            float d = Mathf.Max(0.01f, duration);
            float t = 0f;
            while (t < d)
            {
                if (fly == null || _actionEpoch != epoch) yield break;
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / d);
                float ease = 1f - (1f - k) * (1f - k);
                var pos = Vector3.LerpUnclamped(from, to, ease);
                pos.y += Mathf.Sin(k * Mathf.PI) * 16f;
                rect.position = pos;
                float scale = Mathf.Lerp(startScale, endScale, ease);
                rect.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }

            if (fly != null)
            {
                rect.position = to;
                rect.localScale = new Vector3(endScale, endScale, 1f);
            }
        }

        private IEnumerator WaitHold(float seconds, int epoch, int selfVersion = -1)
        {
            float t = 0f;
            while (t < seconds)
            {
                if (_actionEpoch != epoch) yield break;
                if (selfVersion >= 0 && selfVersion != _selfDiscardVersion) yield break;
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // ============================== 桌面牌（出牌位上的那张牌） ==============================
        // 实时牌桌不再铺常驻牌河：同一时刻桌面只留「当前这张牌」，立在它主人的出牌位——
        // 摸/翻出来的牌盖「摸」徽标并带金色光环，打出的牌盖「打」徽标并带蓝色描边；
        // 被碰/吃/招走时，这张牌和对方打出的手牌在碰牌人的出牌位叠成一竖列，再整列飞进副露区。

        /// <summary>桌面牌宽（画布像素）：Mid 档牌面按这个宽度显示。</summary>
        private const float TableCardWidth = 112f;
        /// <summary>竖长桌面大牌（摸/打单张）宽（画布像素）：Max 档竖长双牌面，按效果图 95.7 宽显示。</summary>
        private const float TableMaxCardWidth = 93.2f;
        private const float TableMaxCardAspect = 330f / 114f;
        /// <summary>桌面牌徽标尺寸（画布像素）：竖长单张牌按效果图放大到 62，多张叠列保持 48。</summary>
        private const float TallBadgeSize = 62f;
        private const float NormalBadgeSize = 48f;
        /// <summary>一列里有多张牌时，每张牌露出高度的占比（牌面的大字在牌上部，至少露出七成才能看全）。</summary>
        private const float TableColumnVisible = 0.70f;
        private const float TableCardFlySeconds = 0.25f;
        private const float MeldFlySeconds = 0.12f;
        /// <summary>碰/吃/招图标弹出后停留多久再让整列飞进副露区（视频里图标停留期间整列已经飞走）。</summary>
        private const float MeldEffectPopBeforeFly = 0.30f;
        private const float MeldEffectHoldSeconds = 0.35f;

        private static readonly Color DrawBadgeColor = new Color32(0xE8, 0x3C, 0x2E, 0xFF);
        private static readonly Color DiscardBadgeColor = new Color32(0x2E, 0x8C, 0xFF, 0xFF);
        private static readonly Color TableGoldColor = new Color32(0xFF, 0xD2, 0x4A, 0xFF);

        /// <summary>一次飞行动作里的一张牌：从 From 飞到 To，同时从 FromScale 缩放到 ToScale。</summary>
        private sealed class Flight
        {
            public RectTransform Rect;
            public Vector3 From;
            public Vector3 To;
            public float FromScale;
            public float ToScale;
        }

        /// <summary>一个出牌位的桌面牌：三个座位各一个，各自保留最近一次「摸/打」的牌。</summary>
        private sealed class TableSlot
        {
            public RectTransform Root;
            public Image Glow;
            public Image Outline;
            public Image BadgeRing;
            public Text Badge;
            // 打/摸徽标用美术图（DiscardBadge / DrawBadge），找不到图时退回 BadgeRing + Badge 文字。
            public Image BadgeImage;
            public RectTransform Mirror;
            public CardView MirrorView;
            public Coroutine GlowRoutine;
            public readonly List<RectTransform> Column = new List<RectTransform>();
            public readonly List<CardInfo> Faces = new List<CardInfo>();
            public int Seat = -1;
            public int View = -1;
            /// <summary>true 表示桌面上的牌是摸/翻出来的（徽标「摸」），false 表示打出的牌（徽标「打」）。</summary>
            public bool IsDraw;
            /// <summary>这张大牌同时也在牌河里（待响应的打出牌/翻牌自动过），铺牌河时按精确 Id 跳过对应河牌。</summary>
            public bool HideInRiver;
            /// <summary>要跳过的牌河牌精确 Id；0 表示并根据牌河数量变化再解析。</summary>
            public int HideRiverCardId;
            /// <summary>自己本地出牌时记录出牌前的同面河牌数量，服务器确认后数量增加才隐藏新牌。</summary>
            public int RiverBaseCount = -1;
            /// <summary>单张竖长牌用 Max 档双牌面图（效果图里的摸/打大牌）。</summary>
            public bool MaxFace;
            public bool Shown => Root != null && Root.gameObject.activeSelf;
        }

        private readonly TableSlot[] _tableSlots = new TableSlot[3];
        private bool _tableSlotsReady;
        /// <summary>飞行中的临时牌（副露列、进手前的那张牌背），作废时统一销毁。</summary>
        private readonly List<GameObject> _tempCards = new List<GameObject>();
        private Vector2 _countdownHome;
        private bool _countdownHomeSet;

        private static Sprite _glowSprite;
        private static Sprite _ringSprite;
        private static Sprite _outlineSprite;

        private float TableCardScale =>
            TableCardWidth / Mathf.Max(1f, cardPrefab != null ? cardPrefab.Rect.sizeDelta.x : TableCardWidth);

        private float TableCardHeight => TableCardWidth *
            (cardPrefab != null
                ? cardPrefab.Rect.sizeDelta.y / Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x)
                : 1.53125f);

        /// <summary>某个座位在自家出牌位的世界坐标。</summary>
        private Vector3 PlayPosition(int view)
        {
            if (playAreaRoots == null || view < 0 || view >= playAreaRoots.Length || playAreaRoots[view] == null)
                return transform.position;
            return playAreaRoots[view].position;
        }

        /// <summary>收走所有出牌位的桌面牌和飞行中的临时牌，倒计时回到预制件位置。</summary>
        private void ClearTableCard()
        {
            for (int i = 0; i < _tableSlots.Length; i++) ClearTableSlot(_tableSlots[i]);
        }

        /// <summary>收走除指定座位以外的出牌位旧牌（该座位刚操作完，没被吃/碰走的蹚出牌在下一家操作时消失）。</summary>
        private void ClearTableSlotsExceptSeat(int keepSeat)
        {
            for (int i = 0; i < _tableSlots.Length; i++)
            {
                var slot = _tableSlots[i];
                if (slot == null || !slot.Shown) continue;
                if (keepSeat >= 0 && slot.Seat == keepSeat) continue;
                ClearTableSlot(slot);
            }
        }

        private bool AnyTableSlotShown()
        {
            for (int i = 0; i < _tableSlots.Length; i++)
            {
                if (_tableSlots[i] != null && _tableSlots[i].Shown) return true;
            }
            return false;
        }

        /// <summary>结算后、下一局开始前：保留桌面蹚出牌和副露的最后状态。</summary>
        private bool HoldRoundEndVisuals(RoomState room)
        {
            return _roundEnded || (room != null && room.State != 2 && _everStarted);
        }

        /// <summary>下一局开始/换房时清掉结算后保留的桌面牌与副露缓存。</summary>
        private void ClearRoundEndVisualCache()
        {
            _roundEnded = false;
            for (int i = 0; i < _roundEndMeldCache.Length; i++) _roundEndMeldCache[i] = null;
            ClearTableCard();
        }

        private void ClearRiverCards()
        {
            if (_riverRoot == null) return;
            for (int i = _riverRoot.childCount - 1; i >= 0; i--)
                Destroy(_riverRoot.GetChild(i).gameObject);
        }

        /// <summary>新一局开始：清掉上一局所有桌面显示（手牌、摊牌、蹚出牌、牌河、副露、特效、推荐）。</summary>
        private void ClearAllRoundDisplay()
        {
            ClearRevealedHands();
            ClearRoundEndVisualCache();
            ClearRiverCards();
            if (meldRoots != null) ClearCards(meldRoots);
            DestroyTempCards();
            ResetMeldRevealState();

            if (lastDiscardText != null) lastDiscardText.text = string.Empty;
            if (handView != null)
            {
                handView.SetDragPlayEnabled(false);
                handView.SetRecommendedCards(null);
                handView.SetWinCard(null);
                handView.ApplyCards(new List<CardInfo>());
            }

            _dismissedRecommendation = null;
            if (_recommendPanel != null) _recommendPanel.gameObject.SetActive(false);
            if (_recommendCursor != null) _recommendCursor.anchoredPosition = _recommendCursorHome;
            if (_recommendBeam != null) _recommendBeam.gameObject.SetActive(false);
            if (_recommendSpark != null) _recommendSpark.gameObject.SetActive(false);

            _presentedDiscardIds.Clear();
            _presentedDiscardCards.Clear();
            _presentedDiscardSeat = -1;
        }

        /// <summary>缓存当前局各显示位的副露，避免结束后的空快照把吃/碰/招/垅清掉。</summary>
        private void CacheRoundMelds(RoomState room)
        {
            if (room == null || room.Seats == null || meldRoots == null) return;
            int viewCount = Mathf.Min(meldRoots.Length, _roundEndMeldCache.Length);
            var cached = new List<MeldInfo>[viewCount];
            bool any = false;
            int selfSeat = FindSelfSeat(room);
            foreach (var seat in room.Seats)
            {
                if (seat == null || seat.Melds == null || seat.Melds.Count == 0) continue;
                int view = SeatToViewIndex(seat.Seat, selfSeat, viewCount);
                if (view < 0 || view >= viewCount) continue;
                foreach (var meld in seat.Melds)
                {
                    if (meld == null || meld.Cards == null || meld.Cards.Count == 0) continue;
                    if (cached[view] == null) cached[view] = new List<MeldInfo>();
                    cached[view].Add(meld);
                    any = true;
                }
            }
            // 没有副露的快照不覆盖上一份，防止结束态/局间快照丢失副露数据。
            if (!any) return;
            for (int view = 0; view < _roundEndMeldCache.Length; view++)
                _roundEndMeldCache[view] = view < viewCount && cached[view] != null ? cached[view] : new List<MeldInfo>();
        }

        private float ComputeCachedMeldFitAll()
        {
            float fit = 1f;
            if (meldRoots == null) return fit;
            for (int view = 0; view < meldRoots.Length && view < _roundEndMeldCache.Length; view++)
            {
                var root = meldRoots[view];
                var columns = _roundEndMeldCache[view];
                if (root == null || columns == null || columns.Count == 0) continue;
                int maxRows = 0;
                foreach (var meld in columns)
                {
                    if (meld != null && meld.Cards != null && meld.Cards.Count > maxRows) maxRows = meld.Cards.Count;
                }
                if (maxRows == 0) continue;
                fit = Mathf.Min(fit, ComputeMeldFit(root, MeldFromRight(root), columns.Count, maxRows));
            }
            return fit;
        }

        /// <summary>收走某一个出牌位的牌。</summary>
        private void ClearTableSlot(TableSlot slot)
        {
            if (slot == null) return;
            slot.Seat = -1;
            slot.IsDraw = false;
            slot.MaxFace = false;
            slot.HideInRiver = false;
            slot.HideRiverCardId = 0;
            slot.RiverBaseCount = -1;
            slot.Column.Clear();
            slot.Faces.Clear();
            if (slot.GlowRoutine != null)
            {
                StopCoroutine(slot.GlowRoutine);
                slot.GlowRoutine = null;
            }
            if (slot.Root != null)
            {
                slot.Root.gameObject.SetActive(false);
                for (int i = slot.Root.childCount - 1; i >= 0; i--)
                {
                    var child = slot.Root.GetChild(i);
                    if (child.name == "_tableMirror") continue;
                    if (child.GetComponentInChildren<CardView>() != null) Destroy(child.gameObject);
                }
            }
            if (slot.Mirror != null) slot.Mirror.gameObject.SetActive(false);
            DestroyTempCards();
            PlaceCountdown(-1);
        }

        private void DestroyTempCards()
        {
            for (int i = 0; i < _tempCards.Count; i++)
            {
                if (_tempCards[i] != null) Destroy(_tempCards[i]);
            }
            _tempCards.Clear();
        }

        /// <summary>
        /// 把牌桌节点插到 UI 弹窗层之前（牌压在牌桌之上、结算等弹窗之下）。
        /// Unity 的 SetSiblingIndex 传 UI 自己的索引会把节点排到 UI 后面，所以要取 UI 索引的前一位。
        /// </summary>
        private void PlaceBeforeUiLayer(RectTransform rect)
        {
            if (rect == null) return;
            var uiRoot = transform.Find("UI");
            if (uiRoot == null) return;
            int index = uiRoot.GetSiblingIndex();
            rect.SetSiblingIndex(index > 0 ? index - 1 : 0);
        }

        /// <summary>
        /// 把牌桌内容（出牌位大牌、飞牌临时牌、牌河等）插到侧边栏之前（侧边栏遮罩之下、其他 HUD 之下），
        /// 避免展开侧边栏时这些牌还亮在遮罩上面；没有侧边栏节点时退回 UI 弹窗层之前。
        /// </summary>
        private void PlaceBeforeHudLayer(RectTransform rect)
        {
            if (rect == null) return;
            var sidebar = transform.Find("_trSidebar");
            if (sidebar != null)
            {
                int target = sidebar.GetSiblingIndex();
                // Unity 的 SetSiblingIndex 会先把节点从原位置移除再插入：
                // 节点原本排在侧边栏前面时索引要减一，否则移除后侧边栏前移，节点反而插到了侧边栏后面（压到遮罩上面）。
                if (rect.GetSiblingIndex() < target) target -= 1;
                rect.SetSiblingIndex(target < 0 ? 0 : target);
                return;
            }
            PlaceBeforeUiLayer(rect);
        }

        /// <summary>按预制件里的 _tableCard 模板给三个出牌位各建一张桌面牌（第一张用原节点，另两张克隆）。</summary>
        private void EnsureTableSlots()
        {
            if (_tableSlotsReady) return;
            _tableSlotsReady = true;

            var template = transform.Find("_tableCard") as RectTransform;
            if (template == null)
            {
                Debug.LogError("[Table] 牌桌预制件缺少 _tableCard 节点");
                return;
            }

            // 排在侧边栏之前：牌压在牌桌之上、侧边栏遮罩和弹窗之下；特效图播放时再临时提到它上面。
            PlaceBeforeHudLayer(template);
            int baseIndex = template.GetSiblingIndex();

            int count = playAreaRoots != null && playAreaRoots.Length > 0 ? playAreaRoots.Length : 3;
            if (count > _tableSlots.Length) count = _tableSlots.Length;

            for (int i = 0; i < count; i++)
            {
                RectTransform root;
                if (i == 0)
                {
                    root = template;
                }
                else
                {
                    var clone = Instantiate(template.gameObject, template.parent);
                    clone.name = "_tableCard" + i;
                    root = clone.transform as RectTransform;
                    if (root != null) root.SetSiblingIndex(baseIndex + i);
                }
                if (root == null) continue;

                var slot = new TableSlot { Root = root, View = i };
                slot.Glow = FindImage(root, "_glow");
                slot.Outline = FindImage(root, "_outline");
                slot.BadgeRing = FindImage(root, "_badgeRing");
                var badge = root.Find("_badge");
                slot.Badge = badge != null ? badge.GetComponent<Text>() : null;
                slot.BadgeImage = FindImage(root, "_badgeImage");

                if (slot.Glow != null) slot.Glow.sprite = GlowSprite();
                if (slot.Outline != null)
                {
                    slot.Outline.sprite = OutlineSprite();
                    slot.Outline.type = Image.Type.Sliced;
                    slot.Outline.fillCenter = false;
                }
                if (slot.BadgeRing != null) slot.BadgeRing.sprite = RingSprite();

                // 竖长牌的下半张：倒转 180° 的牌面镜像，以牌中心为轴拼在上半张下面。
                if (cardPrefab != null)
                {
                    var mirror = Instantiate(cardPrefab, root);
                    mirror.name = "_tableMirror";
                    mirror.SetFaceSize(CardView.FaceSize.Mid);
                    DisableInteraction(mirror);
                    mirror.SetFaceUp(true);
                    var mirrorRect = mirror.Rect;
                    mirrorRect.anchorMin = new Vector2(0.5f, 0.5f);
                    mirrorRect.anchorMax = new Vector2(0.5f, 0.5f);
                    mirrorRect.pivot = new Vector2(0.5f, 0.5f);
                    mirrorRect.anchoredPosition = Vector2.zero;
                    mirrorRect.localEulerAngles = Vector3.zero;
                    slot.Mirror = mirrorRect;
                    slot.MirrorView = mirror;
                    mirrorRect.gameObject.SetActive(false);
                }

                root.gameObject.SetActive(false);
                _tableSlots[i] = slot;
            }
        }

        private static Image FindImage(RectTransform root, string name)
        {
            if (root == null) return null;
            var child = root.Find(name);
            return child != null ? child.GetComponent<Image>() : null;
        }

        /// <summary>按座位找到它对应的出牌位桌面牌。</summary>
        private TableSlot SlotForSeat(RoomState room, int seat)
        {
            EnsureTableSlots();
            int viewCount = playAreaRoots != null && playAreaRoots.Length > 0 ? playAreaRoots.Length : 3;
            int view = SeatToViewIndex(seat, FindSelfSeat(room), viewCount);
            if (view < 0 || view >= _tableSlots.Length) return null;
            return _tableSlots[view];
        }

        /// <summary>金色光环：中心亮、四周透明的圆形渐变。</summary>
        private static Sprite GlowSprite()
        {
            if (_glowSprite != null) return _glowSprite;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * a;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _glowSprite;
        }

        /// <summary>徽标外圈：细圆环。</summary>
        private static Sprite RingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int size = 64;
            const float radius = 27f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - size * 0.5f;
                    float dy = y + 0.5f - size * 0.5f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius + 1.5f - Mathf.Abs(dist - radius));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _ringSprite;
        }

        /// <summary>描边：圆角边框，外侧带一圈渐隐，看起来像发光的描边。</summary>
        private static Sprite OutlineSprite()
        {
            if (_outlineSprite != null) return _outlineSprite;
            const int size = 32;
            const float edge = 6f;
            const float radius = 6f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - size * 0.5f;
                    float py = y + 0.5f - size * 0.5f;
                    float half = size * 0.5f - edge;
                    float qx = Mathf.Abs(px) - (half - radius);
                    float qy = Mathf.Abs(py) - (half - radius);
                    float ox = Mathf.Max(qx, 0f);
                    float oy = Mathf.Max(qy, 0f);
                    float d = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) + radius;
                    float a;
                    if (d <= 0f) a = d > -4f ? 1f : 0f;
                    else a = Mathf.Clamp01(1f - d / 5.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _outlineSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(14f, 14f, 14f, 14f));
            return _outlineSprite;
        }

        /// <summary>清掉该座位出牌位的旧牌，摆出 faces 这一列牌（自上而下），返回各张牌的节点。</summary>
        private List<RectTransform> ShowTableColumn(RoomState room, int seat, IList<CardInfo> faces, bool isDraw)
        {
            var slot = SlotForSeat(room, seat);
            if (slot == null) return new List<RectTransform>();
            ClearTableSlot(slot);
            slot.Seat = seat;
            slot.IsDraw = isDraw;
            slot.HideInRiver = !isDraw && faces != null && faces.Count > 0;
            slot.HideRiverCardId = 0;
            slot.RiverBaseCount = -1;
            slot.Root.position = PlayPosition(slot.View);
            slot.Root.gameObject.SetActive(true);
            SetTableBadgeVisible(slot, false);
            var cards = AppendTableCards(slot, faces, faces != null && faces.Count == 1);
            LayoutTableColumn(slot);
            return cards;
        }

        /// <summary>把 faces 追加到桌面牌列的末尾（最下面），返回新加进来的牌。单张竖长牌用 Max 档双牌面图。</summary>
        private List<RectTransform> AppendTableCards(TableSlot slot, IList<CardInfo> faces, bool maxFace = false)
        {
            var added = new List<RectTransform>();
            if (slot == null || slot.Root == null || faces == null || cardPrefab == null) return added;
            for (int i = 0; i < faces.Count; i++)
            {
                var clone = Instantiate(cardPrefab, slot.Root);
                clone.name = "_tableCard" + slot.Column.Count;
                clone.SetFaceSize(maxFace ? CardView.FaceSize.Max : CardView.FaceSize.Mid);
                clone.Bind(faces[i]);
                clone.SetFaceUp(true);
                DisableInteraction(clone);
                var rect = clone.Rect;
                float prefabW = Mathf.Max(1f, rect.sizeDelta.x);
                rect.sizeDelta = new Vector2(prefabW, prefabW * clone.FaceAspect);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.localRotation = Quaternion.identity;
                if (maxFace) slot.MaxFace = true;
                slot.Column.Add(rect);
                slot.Faces.Add(faces[i]);
                added.Add(rect);
            }
            return added;
        }

        /// <summary>整列以出牌位为中心上下居中；描边跟着整列的大小变化。单张牌（打出或摸出）显示成竖长双牌面牌。</summary>
        private void LayoutTableColumn(TableSlot slot)
        {
            if (slot == null || slot.Root == null) return;
            float cardH = TableCardHeight;
            bool tall = slot.Column.Count == 1;

            if (tall && slot.MaxFace)
            {
                // 效果图样式：单张 Max 档竖长双牌面图（上下各一个牌面），中间盖「打/摸」徽标。
                float prefabW = cardPrefab != null ? Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x) : TableCardWidth;
                float tallH = TableMaxCardWidth * TableMaxCardAspect;
                var top = slot.Column[0];
                if (top != null)
                {
                    top.anchoredPosition = Vector2.zero;
                    top.localScale = Vector3.one * (TableMaxCardWidth / prefabW);
                    top.localEulerAngles = Vector3.zero;
                }
                if (slot.Mirror != null) slot.Mirror.gameObject.SetActive(false);
                if (slot.Outline != null)
                    slot.Outline.rectTransform.sizeDelta = new Vector2(TableMaxCardWidth + 14f, tallH + 14f);
                if (slot.Glow != null)
                    slot.Glow.rectTransform.sizeDelta = new Vector2(TableMaxCardWidth + 64f, tallH + 64f);
            }
            else if (tall)
            {
                // 效果图样式：上下各一张牌面（下面倒转 180°）+ 中间「打/摸」徽标，整张牌竖长约 2 倍牌高。
                float prefabW = cardPrefab != null ? Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x) : TableCardWidth;
                float tallScale = TallDiscardWidth / prefabW;
                float tallCardH = cardH * (TallDiscardWidth / TableCardWidth);
                float columnH = tallCardH * 2f;
                var top = slot.Column[0];
                if (top != null)
                {
                    top.anchoredPosition = new Vector2(0f, tallCardH * 0.5f);
                    top.localScale = Vector3.one * tallScale;
                    top.localEulerAngles = Vector3.zero;
                }
                if (slot.Mirror != null && slot.MirrorView != null)
                {
                    bool hasFace = slot.Faces.Count > 0 && slot.Faces[0] != null;
                    if (slot.Faces.Count > 0) slot.MirrorView.Bind(slot.Faces[0]);
                    // 别人的摸牌是牌背：下半张也显示牌背，避免露出一张空白牌面。
                    slot.MirrorView.SetFaceUp(hasFace);
                    slot.Mirror.anchoredPosition = new Vector2(0f, -tallCardH * 0.5f);
                    slot.Mirror.localScale = Vector3.one * tallScale;
                    slot.Mirror.localEulerAngles = new Vector3(0f, 0f, 180f);
                }
                if (slot.Outline != null)
                    slot.Outline.rectTransform.sizeDelta = new Vector2(TallDiscardWidth + 14f, columnH + 14f);
            }
            else
            {
                float stepY = cardH * TableColumnVisible;
                float columnH = cardH + Mathf.Max(0, slot.Column.Count - 1) * stepY;
                for (int i = 0; i < slot.Column.Count; i++)
                {
                    var rect = slot.Column[i];
                    if (rect == null) continue;
                    rect.anchoredPosition = new Vector2(0f, columnH * 0.5f - cardH * 0.5f - i * stepY);
                    rect.localScale = Vector3.one * TableCardScale;
                    rect.localEulerAngles = Vector3.zero;
                }
                if (slot.Mirror != null) slot.Mirror.gameObject.SetActive(false);
                if (slot.Outline != null)
                    slot.Outline.rectTransform.sizeDelta = new Vector2(TableCardWidth + 14f, columnH + 14f);
            }

            // 描边、徽标环、徽标字/徽标图始终压在牌面之上。
            if (slot.Outline != null) slot.Outline.transform.SetAsLastSibling();
            if (slot.BadgeRing != null) slot.BadgeRing.transform.SetAsLastSibling();
            if (slot.Badge != null) slot.Badge.transform.SetAsLastSibling();
            if (slot.BadgeImage != null) slot.BadgeImage.transform.SetAsLastSibling();
        }

        private void SetTableBadgeVisible(TableSlot slot, bool visible)
        {
            if (slot == null) return;
            if (slot.BadgeRing != null) slot.BadgeRing.gameObject.SetActive(visible);
            if (slot.Badge != null) slot.Badge.gameObject.SetActive(visible);
            if (slot.BadgeImage != null) slot.BadgeImage.gameObject.SetActive(visible);
            if (slot.Outline != null) slot.Outline.gameObject.SetActive(visible);
            if (!visible && slot.Glow != null) slot.Glow.gameObject.SetActive(false);
            if (!visible && slot.Mirror != null) slot.Mirror.gameObject.SetActive(false);
        }

        /// <summary>给桌面牌盖徽标（摸/打/过）：打/摸用美术图，其余文字兜底；glow 为 true 时同时转出一圈金色光环。</summary>
        private void PresentTableBadge(TableSlot slot, string text, Color color, bool glow)
        {
            if (slot == null) return;
            Sprite badgeSprite = null;
            if (text == "打") badgeSprite = GameArt.Load("Chi/DiscardBadge");
            else if (text == "摸") badgeSprite = GameArt.Load("Deal/DrawBadge");
            bool useImage = badgeSprite != null && slot.BadgeImage != null;

            SetTableBadgeVisible(slot, true);

            bool tall = slot.Column.Count == 1;
            // Max 档竖长牌自带上下两个牌面，不再叠镜像牌。
            if (slot.Mirror != null) slot.Mirror.gameObject.SetActive(tall && !slot.MaxFace);
            if (slot.Outline != null) slot.Outline.color = color;

            float badgeSize = tall ? TallBadgeSize : NormalBadgeSize;
            if (useImage)
            {
                // 美术图自带圆圈和字，不再叠圆环和文字。
                if (slot.BadgeRing != null) slot.BadgeRing.gameObject.SetActive(false);
                if (slot.Badge != null) slot.Badge.gameObject.SetActive(false);
                slot.BadgeImage.gameObject.SetActive(true);
                slot.BadgeImage.sprite = badgeSprite;
                slot.BadgeImage.color = Color.white;
                slot.BadgeImage.rectTransform.sizeDelta = new Vector2(badgeSize, badgeSize);
            }
            else
            {
                if (slot.BadgeImage != null) slot.BadgeImage.gameObject.SetActive(false);
                if (slot.BadgeRing != null)
                {
                    slot.BadgeRing.color = color;
                    slot.BadgeRing.rectTransform.sizeDelta = new Vector2(badgeSize, badgeSize);
                }
                if (slot.Badge != null)
                {
                    slot.Badge.text = text;
                    slot.Badge.color = color;
                    slot.Badge.rectTransform.sizeDelta = new Vector2(badgeSize, badgeSize);
                    slot.Badge.fontSize = tall ? 26 : 30;
                }
            }
            if (!glow || slot.Glow == null) return;
            if (slot.GlowRoutine != null) StopCoroutine(slot.GlowRoutine);
            slot.GlowRoutine = StartCoroutine(TableGlowRoutine(slot));
        }

        /// <summary>摸牌到位后的金色光环：旋转着放大、淡出。</summary>
        private IEnumerator TableGlowRoutine(TableSlot slot)
        {
            var glow = slot != null ? slot.Glow : null;
            if (glow == null) yield break;
            glow.gameObject.SetActive(true);
            var rect = glow.rectTransform;
            const float duration = 0.7f;
            float t = 0f;
            while (t < duration && glow != null && slot.Root != null && slot.Root.gameObject.activeSelf)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / duration);
                rect.localEulerAngles = new Vector3(0f, 0f, 120f * k);
                float s = Mathf.Lerp(0.75f, 1.3f, k);
                rect.localScale = new Vector3(s, s, 1f);
                glow.color = new Color(1f, 1f, 1f, 0.85f * (1f - k));
                yield return null;
            }
            if (glow != null) glow.gameObject.SetActive(false);
        }

        /// <summary>倒计时固定在预制件里摆好的正中位置，不随操作玩家移动（view 参数保留仅为调用处语义清晰）。</summary>
        private void PlaceCountdown(int view)
        {
            if (countdownText == null) return;
            var rect = countdownText.rectTransform;
            if (!_countdownHomeSet)
            {
                _countdownHome = rect.anchoredPosition;
                _countdownHomeSet = true;
            }
            rect.anchoredPosition = _countdownHome;
        }

        private CardView SpawnTempCard(CardInfo card)
        {
            var clone = Instantiate(cardPrefab, transform);
            clone.name = "_tableFlightTemp";
            PlaceBeforeHudLayer(clone.Rect);
            clone.SetFaceSize(CardView.FaceSize.Mid);
            clone.Bind(card);
            clone.SetFaceUp(true);
            DisableInteraction(clone);
            var rect = clone.Rect;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * TableCardScale;
            _tempCards.Add(clone.gameObject);
            return clone;
        }

        private static float Ease(float k)
        {
            float rest = 1f - k;
            return 1f - rest * rest;
        }

        /// <summary>把一组牌同时从各自起点送到各自终点（缓动），作废时（epoch 变化）立即停住。</summary>
        private IEnumerator RunFlights(List<Flight> flights, float duration, int epoch)
        {
            float total = Mathf.Max(0.01f, duration);
            float t = 0f;
            while (t < total)
            {
                if (_actionEpoch != epoch) yield break;
                t += Time.unscaledDeltaTime;
                float k = Ease(Mathf.Clamp01(t / total));
                for (int i = 0; i < flights.Count; i++)
                {
                    var f = flights[i];
                    if (f.Rect == null) continue;
                    f.Rect.position = Vector3.LerpUnclamped(f.From, f.To, k);
                    float s = Mathf.Lerp(f.FromScale, f.ToScale, k);
                    f.Rect.localScale = new Vector3(s, s, 1f);
                }
                yield return null;
            }
            for (int i = 0; i < flights.Count; i++)
            {
                var f = flights[i];
                if (f.Rect == null) continue;
                f.Rect.position = f.To;
                f.Rect.localScale = Vector3.one * f.ToScale;
            }
        }

        /// <summary>刚摆上桌的牌从 from 飞到各自在列里的位置，同时从缩小状态放大到桌面尺寸。</summary>
        private IEnumerator FlyTableColumnIn(TableSlot slot, List<RectTransform> cards, Vector3 from, float startScale, float duration, int epoch)
        {
            if (slot == null || slot.Root == null) yield break;
            var flights = new List<Flight>();
            float prefabW = cardPrefab != null ? Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x) : TableCardWidth;
            // 单张竖长牌用 Max 档宽度，飞行途中和落位后大小一致。
            float baseScale = slot.MaxFace ? TableMaxCardWidth / prefabW : TableCardScale;
            for (int i = 0; i < cards.Count; i++)
            {
                var rect = cards[i];
                if (rect == null) continue;
                float s0 = baseScale * startScale;
                // 先记下 LayoutTableColumn 摆好的落点，再把牌挪到起点，否则落点会被起点覆盖（牌停在起点不动再瞬移）。
                Vector3 to = rect.position;
                rect.position = from;
                rect.localScale = Vector3.one * s0;
                flights.Add(new Flight
                {
                    Rect = rect,
                    From = from,
                    To = to,
                    FromScale = s0,
                    ToScale = baseScale,
                });
            }
            yield return StartCoroutine(RunFlights(flights, duration, epoch));
            LayoutTableColumn(slot);
        }

        /// <summary>某个出牌位上正好是 seat 打出的 face 时把它取出来交给副露列继续飞，并收走该出牌位的牌。</summary>
        private RectTransform TakeTableCard(CardInfo face, int seat)
        {
            EnsureTableSlots();
            RectTransform taken = null;
            for (int i = 0; i < _tableSlots.Length; i++)
            {
                var slot = _tableSlots[i];
                if (slot == null || !slot.Shown || slot.Seat != seat || slot.Column.Count != 1 ||
                    slot.Faces.Count == 0 || !SameFace(slot.Faces[0], face)) continue;
                taken = slot.Column[0];
                taken.SetParent(transform, true);
                PlaceBeforeHudLayer(taken);
                // 出牌位上的大牌是 Max 竖长双牌面，副露列用 Mid 档叠牌：取走时换回 Mid 比例再飞。
                var takenView = taken.GetComponent<CardView>();
                if (takenView != null && takenView.Data != null)
                {
                    Vector3 worldPos = taken.position;
                    takenView.SetFaceSize(CardView.FaceSize.Mid);
                    takenView.Bind(takenView.Data);
                    float takenW = Mathf.Max(1f, taken.sizeDelta.x);
                    taken.sizeDelta = new Vector2(takenW, takenW * takenView.FaceAspect);
                    taken.localRotation = Quaternion.identity;
                    // Bind 会把节点位置/缩放重置回默认值，这里恢复成从原出牌位起飞、副露列的尺寸。
                    taken.position = worldPos;
                    taken.localScale = Vector3.one * TableCardScale;
                }
                ClearTableSlot(slot);
                break;
            }
            if (taken != null) _tempCards.Add(taken.gameObject);
            return taken;
        }

        /// <summary>副露区在画面右半边的座位从右往左排，其余从左往右排。</summary>
        private static bool MeldFromRight(RectTransform root)
        {
            if (root == null) return false;
            var canvas = root.GetComponentInParent<Canvas>();
            var canvasRect = canvas != null ? canvas.transform as RectTransform : null;
            if (canvasRect == null) return false;
            float rootCanvasX = canvasRect.InverseTransformPoint(root.TransformPoint(root.rect.center)).x;
            return rootCanvasX > canvasRect.rect.center.x;
        }

        /// <summary>
        /// 副露区能放下 columnsCount 列、最多 maxRows 张牌时的整体缩放比例。
        /// RenderMelds 的正式摆放和飞牌落点都用这个值，保证两边位置一致。
        /// </summary>
        private float ComputeMeldFit(RectTransform root, bool fromRight, int columnsCount, int maxRows)
        {
            if (root == null || columnsCount <= 0) return 1f;
            float needW = (columnsCount - 1) * MeldColumnStep + MeldCardWidth;
            float needH = maxRows > 1 ? MeldCardHeight + (maxRows - 1) * MeldRowStep : MeldCardHeight;
            float availW = root.rect.width;
            float availH = root.rect.height;
            var canvas = root.GetComponentInParent<Canvas>();
            var canvasRect = canvas != null ? canvas.transform as RectTransform : null;
            if (canvasRect != null)
            {
                float anchorX = fromRight
                    ? (1f - root.pivot.x) * root.rect.width
                    : -root.pivot.x * root.rect.width;
                float anchorY = (1f - root.pivot.y) * root.rect.height;
                var anchorLocal = new Vector3(anchorX, anchorY, 0f);
                var canvasEdge = fromRight
                    ? canvasRect.TransformPoint(new Vector3(canvasRect.rect.xMin, canvasRect.rect.center.y, 0f))
                    : canvasRect.TransformPoint(new Vector3(canvasRect.rect.xMax, canvasRect.rect.center.y, 0f));
                var canvasBottom = canvasRect.TransformPoint(new Vector3(canvasRect.rect.center.x, canvasRect.rect.yMin, 0f));
                var edgeLocal = root.InverseTransformPoint(canvasEdge);
                var bottomLocal = root.InverseTransformPoint(canvasBottom);
                float screenW = fromRight ? anchorLocal.x - edgeLocal.x - 16f : edgeLocal.x - anchorLocal.x - 8f;
                // 从右往左排时允许超出副露区左边（往牌桌中间长），所以宽度只受屏幕限制。
                availW = fromRight ? screenW : Mathf.Min(availW, screenW);
                availH = Mathf.Min(availH, anchorLocal.y - bottomLocal.y - 8f);
            }
            float fit = 1f;
            if (availW > 0f) fit = Mathf.Min(fit, availW / needW);
            if (availH > 0f && needH > 0f) fit = Mathf.Min(fit, availH / needH);
            return Mathf.Clamp(fit, 0.3f, 1f);
        }

        /// <summary>
        /// 三个座位的副露区统一用同一套牌大小：取所有座位里能放下的最小缩放，三个座位共用。
        /// </summary>
        private float ComputeMeldFitAll(RoomState room, int selfSeat)
        {
            float fit = 1f;
            if (room == null || meldRoots == null) return fit;

            for (int view = 0; view < meldRoots.Length; view++)
            {
                var root = meldRoots[view];
                if (root == null) continue;

                var seatInfo = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, meldRoots.Length) == view);
                if (seatInfo == null) continue;

                int columns = 0;
                int maxRows = 0;
                foreach (var m in seatInfo.Melds)
                {
                    if (m == null || m.Cards == null || m.Cards.Count == 0) continue;
                    columns++;
                    if (m.Cards.Count > maxRows) maxRows = m.Cards.Count;
                }
                if (columns == 0) continue;

                fit = Mathf.Min(fit, ComputeMeldFit(root, MeldFromRight(root), columns, maxRows));
            }
            return fit;
        }

        /// <summary>副露区里第 column 列（rows 张牌）的中心世界坐标，与 RenderMelds 的摆放一致。</summary>
        private Vector3 MeldColumnCenter(int view, int column, int rows, bool fromRight, float fit)
        {
            var root = meldRoots != null && view >= 0 && view < meldRoots.Length ? meldRoots[view] : null;
            if (root == null) return PlayPosition(view);
            float cardW = MeldCardWidth * fit;
            float cardH = MeldCardHeight * fit;
            float height = cardH + (rows - 1) * MeldRowStep * fit;
            float bottom = root.TransformPoint(new Vector3(0f, root.rect.yMin, 0f)).y;
            float x = fromRight
                ? root.TransformPoint(new Vector3(root.rect.xMax - 8f - column * MeldColumnStep * fit - cardW * 0.5f, 0f, 0f)).x
                : root.TransformPoint(new Vector3(root.rect.xMin + column * MeldColumnStep * fit + cardW * 0.5f, 0f, 0f)).x;
            return new Vector3(x, bottom + height * 0.5f, 0f);
        }

        private IEnumerator RunDrawStep(ActionStep step)
        {
            if (step == null || step.Room == null || cardPrefab == null) yield break;
            var room = step.Room;
            int epoch = _actionEpoch;

            // 下一家开始操作（摸牌）时，之前没被吃/碰/招走的蹚出牌立即消失。
            ClearTableSlotsExceptSeat(step.Seat);

            // 摸/翻出的牌用大牌模型摆在摸牌者的出牌位，中间盖「摸」徽标；不再播文字提示。
            GameAudio.PlayDraw();

            var faces = new List<CardInfo> { step.Face };
            var cards = ShowTableColumn(room, step.Seat, faces, true);
            if (cards.Count == 0) yield break;
            var slot = SlotForSeat(room, step.Seat);
            if (slot == null) yield break;
            // 翻牌大牌如果本快照已在牌河（翻牌自动过），按精确河牌 Id 隐藏；普通摸牌不隐藏旧同面子牌。
            slot.HideInRiver = step.InRiver;
            slot.HideRiverCardId = step.RiverCardId;
            slot.RiverBaseCount = -1;
            // 旧蹚出牌刚让位，立即把它补进牌河，不等摸牌动作播完。
            RenderRivers(room);
            int view = slot.View;
            var drawn = cards[0].GetComponentInParent<CardView>();
            drawn.SetFaceUp(step.Face != null);
            Vector3 from = DrawOrigin;
            yield return StartCoroutine(FlyTableColumnIn(slot, cards, from, 0.3f, TableCardFlySeconds, epoch));
            if (_actionEpoch != epoch || !slot.Shown) yield break;
            PresentTableBadge(slot, "摸", DrawBadgeColor, true);
            PlaceCountdown(view);

            yield return StartCoroutine(WaitHold(drawPresentSeconds, epoch));
            if (_actionEpoch != epoch) yield break;

            if (step.Face != null || cards[0] == null) yield break;

            // 进手的牌：牌背飞进摸牌者的手牌区后消失（竖长牌的下半镜像、徽标和描边先收掉）。
            SetTableBadgeVisible(slot, false);
            var handRoot = HandTargetOf(room, step.Seat);
            Vector3 to = handRoot != null ? HandCardPoint(handRoot) : from;
            float scale = cards[0] != null ? cards[0].localScale.x : TableCardScale;
            var flight = new List<Flight>
            {
                new Flight
                {
                    Rect = cards[0],
                    From = cards[0].position,
                    To = to,
                    FromScale = scale,
                    ToScale = scale * 0.6f,
                },
            };
            yield return StartCoroutine(RunFlights(flight, TableCardFlySeconds, epoch));
            if (_actionEpoch != epoch) yield break;
            ClearTableSlot(slot);
            PlaceCountdown(view);
        }

        /// <summary>
        /// 打出的牌落到 seat 的出牌位：每个座位只保留最近一次打出的牌，先收走该出牌位的旧牌再摆本次
        /// （一次打出多张时叠成一列）。牌从手牌飞到出牌位，飞行途中就已经是带「打」徽标和蓝色描边的竖长牌，
        /// 落位后直接静止（与视频一致，不再落位后再弹一下）。
        /// </summary>
        private IEnumerator PresentDiscardColumn(RoomState room, int seat, IList<CardInfo> faces, bool isFlip,
            bool fromCenter, bool instant, int epoch, Vector3? fromOverride = null, bool hideInRiver = true,
            int riverCardId = 0, int riverBaseCount = -1)
        {
            if (faces == null || faces.Count == 0 || cardPrefab == null) yield break;
            var slot = SlotForSeat(room, seat);
            if (slot == null) yield break;

            ShowTableColumn(room, seat, new List<CardInfo>(), false);
            slot = SlotForSeat(room, seat);
            if (slot == null) yield break;

            var added = AppendTableCards(slot, faces, faces.Count == 1);
            slot.HideInRiver = hideInRiver;
            slot.HideRiverCardId = riverCardId > 0 ? riverCardId : 0;
            slot.RiverBaseCount = riverBaseCount;
            LayoutTableColumn(slot);
            // 翻牌自动过和「摸」一样：盖「摸」徽标 + 金色光环；普通出牌盖「打」徽标 + 蓝色描边。
            if (isFlip) PresentTableBadge(slot, "摸", DrawBadgeColor, true);
            else PresentTableBadge(slot, "打", DiscardBadgeColor, false);
            // 新大牌已占住当前出牌位，立即刷新牌河：上一张没被吃/碰走的牌同步补进牌河。
            RenderRivers(room);

            if (!instant)
            {
                var handRoot = HandTargetOf(room, seat);
                Vector3 from = fromOverride ?? (fromCenter
                    ? PlayPosition(slot.View)
                    : handRoot != null ? HandCardPoint(handRoot) : slot.Root.position);
                yield return StartCoroutine(FlyTableColumnIn(slot, added, from, 1f, discardFlySeconds, epoch));
                if (_actionEpoch != epoch || !slot.Shown) yield break;
            }

            PlaceCountdown(slot.View);
        }

        /// <summary>自己拖牌出牌：单牌落点相对出牌位中心抬高的比例（按竖长「打」牌高度算，视频测量）。</summary>
        private const float SelfDiscardLandLift = 0.41f;
        private const float SelfDiscardLandPauseSeconds = 0.10f;
        private const float SelfDiscardDropSeconds = 0.08f;
        private const float SelfDiscardDropStartScale = 0.82f;

        /// <summary>
        /// 自己拖牌出牌（与视频一致）：拖出的单牌从出牌线飞到出牌位上方停一下，
        /// 随后换成带「打」徽标和蓝色描边的竖长牌，从上方快速下落就位后静止，不再回弹。
        /// </summary>
        private IEnumerator PresentSelfDragDiscard(RoomState room, int seat, IList<CardInfo> faces, Vector3 from, int epoch,
            bool hideInRiver = true, int riverCardId = 0, int riverBaseCount = -1)
        {
            if (faces == null || faces.Count == 0 || cardPrefab == null) yield break;
            if (faces.Count > 1)
            {
                yield return StartCoroutine(PresentDiscardColumn(room, seat, faces, false, false, false, epoch, from,
                    hideInRiver, riverCardId, riverBaseCount));
                yield break;
            }
            var slot = SlotForSeat(room, seat);
            if (slot == null) yield break;

            ShowTableColumn(room, seat, new List<CardInfo>(), false);
            slot = SlotForSeat(room, seat);
            if (slot == null) yield break;
            slot.HideInRiver = hideInRiver;
            slot.HideRiverCardId = riverCardId > 0 ? riverCardId : 0;
            slot.RiverBaseCount = riverBaseCount;

            float prefabW = Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x);
            float tallScale = TableMaxCardWidth / prefabW;
            float tallH = TableMaxCardWidth * TableMaxCardAspect;
            Vector3 slotCenter = PlayPosition(slot.View);
            Vector3 landing = slotCenter + new Vector3(0f, tallH * SelfDiscardLandLift, 0f);

            // 一、拖出的单牌（不带徽标）从出牌线飞到出牌位上方
            var single = AppendTableCards(slot, faces, false);
            if (single.Count == 0) yield break;
            var singleRect = single[0];
            singleRect.position = from;
            singleRect.localScale = Vector3.one * tallScale;
            // 自己出牌时也立即刷新牌河，让上一张旧蹚出牌马上落到牌河里。
            RenderRivers(room);
            yield return StartCoroutine(RunFlights(new List<Flight>
            {
                new Flight { Rect = singleRect, From = from, To = landing, FromScale = tallScale, ToScale = tallScale },
            }, discardFlySeconds, epoch));
            if (_actionEpoch != epoch || !slot.Shown) yield break;

            yield return StartCoroutine(WaitHold(SelfDiscardLandPauseSeconds, epoch));
            if (_actionEpoch != epoch || !slot.Shown) yield break;

            // 二、换成竖长「打」牌（徽标 + 蓝色描边），从上方落到位后静止
            slot.Column.Remove(singleRect);
            slot.Faces.Clear();
            if (singleRect != null)
            {
                singleRect.gameObject.SetActive(false);
                Destroy(singleRect.gameObject);
            }
            var tall = AppendTableCards(slot, faces, true);
            if (tall.Count == 0) yield break;
            LayoutTableColumn(slot);
            PresentTableBadge(slot, "打", DiscardBadgeColor, false);
            var tallRect = tall[0];
            float startScale = tallScale * SelfDiscardDropStartScale;
            tallRect.position = landing;
            tallRect.localScale = Vector3.one * startScale;
            yield return StartCoroutine(RunFlights(new List<Flight>
            {
                new Flight { Rect = tallRect, From = landing, To = slotCenter, FromScale = startScale, ToScale = tallScale },
            }, SelfDiscardDropSeconds, epoch));
            if (_actionEpoch != epoch || !slot.Shown) yield break;

            LayoutTableColumn(slot);
            PlaceCountdown(slot.View);
        }

        private IEnumerator RunDiscardStep(ActionStep step)
        {
            if (step == null || step.Card == null || step.Room == null || cardPrefab == null) yield break;
            var room = step.Room;
            int epoch = _actionEpoch;

            // 下一家开始操作（出牌）时，之前没被吃/碰/招走的蹚出牌立即消失。
            ClearTableSlotsExceptSeat(step.Seat);

            int voice = 0;
            if (ChangPaiCard.TryFrom(step.Card, out var model))
                voice = model.Case == ChangPaiCase.Large ? 10 + (int)model.Rank : (int)model.Rank;

            // 谁打出什么牌直接用出牌位的大牌展示（中间盖「打」徽标），不再播文字提示。
            var slot = SlotForSeat(room, step.Seat);
            bool reuse = slot != null && slot.Shown && slot.IsDraw && slot.Seat == step.Seat &&
                          slot.Faces.Count > 0 && SameFace(slot.Faces[0], step.Card);
            if (reuse)
            {
                // 刚摸/翻出来的这张牌接着被打出去（或翻牌自动过）：牌留在原位，只把徽标换成「打」。
                // 翻牌自动过保持和「摸」一样的表现（「摸」徽标 + 金色光环）。
                slot.IsDraw = false;
                slot.HideInRiver = step.InRiver;
                slot.HideRiverCardId = step.RiverCardId;
                slot.RiverBaseCount = -1;
                LayoutTableColumn(slot);
                if (step.IsFlip) PresentTableBadge(slot, "摸", DrawBadgeColor, true);
                else PresentTableBadge(slot, "打", DiscardBadgeColor, false);
                RenderRivers(room);
            }
            else
            {
                yield return StartCoroutine(PresentDiscardColumn(room, step.Seat, new List<CardInfo> { step.Card },
                    step.IsFlip, step.FromCenter, false, epoch, null, step.InRiver, step.RiverCardId));
                if (_actionEpoch != epoch) yield break;
            }

            GameAudio.PlayDiscard(voice);

            // 牌留在桌面：等报牌播完再走下一步；被碰/吃/招走时由紧接着的副露步骤取走。
            float hold = Mathf.Max(discardPresentSeconds, GameAudio.DiscardVoiceSeconds(voice) + 0.15f);
            yield return StartCoroutine(WaitHold(hold, epoch));
        }

        /// <summary>
        /// 碰/吃/招的全过程：被他取走的那张牌（在原主人的出牌位）飞到碰牌人的出牌位，
        /// 碰牌人打出的手牌同时从手牌区飞过来，叠成一竖列（来源牌在最下面）；
        /// 碰/吃/招图标压在列中央弹出，停一下，整列再趁图标停留飞进碰牌人的副露区，
        /// 落点和 RenderMelds 的正式副露牌完全重合（不再缩放回弹）。
        /// </summary>
        private IEnumerator PlayMeldClaim(RoomState room, int ownerSeat, int view, MeldInfo meld, int column, int epoch)
        {
            var step = new ActionStep
            {
                Kind = StepKind.Meld,
                Room = room,
                Seat = ownerSeat,
                Meld = meld,
                MeldColumn = column,
            };
            yield return StartCoroutine(PlayMeldClaims(room, ownerSeat, view, new List<ActionStep> { step }, epoch));
        }

        /// <summary>
        /// 同一座位连续吃两个及以上时合成一次动画：多列牌同时飞出、共用一个「吃」特效，再一起飞进副露区。
        /// </summary>
        private IEnumerator PlayMeldClaims(RoomState room, int ownerSeat, int view, List<ActionStep> steps, int epoch)
        {
            if (cardPrefab == null || steps == null || steps.Count == 0) yield break;

            float cardH = TableCardHeight;
            float scale = TableCardScale;
            float stepY = cardH * TableColumnVisible;
            Vector3 anchor = PlayPosition(view);
            float prefabW = Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x);
            // 多组同时展示时横向并排，避免多列完全重叠（单组时 offsetX=0，与原来一致）。
            float columnPitch = TableCardWidth + 12f;
            var flights = new List<Flight>();
            var meldInfos = new List<MeldInfo>();
            var meldColumns = new List<int>();
            var meldRectColumns = new List<RectTransform[]>();
            var handCards = new List<CardView>();

            var handRoot = HandTargetOf(room, ownerSeat);
            Vector3 handPoint = handRoot != null ? HandCardPoint(handRoot) : anchor;

            int groupCount = steps.Count;
            for (int g = 0; g < groupCount; g++)
            {
                var step = steps[g];
                var meld = step != null ? step.Meld : null;
                if (meld == null || meld.Cards == null || meld.Cards.Count == 0) continue;

                meldInfos.Add(meld);
                meldColumns.Add(step.MeldColumn);
                int rows = meld.Cards.Count;
                int sourceIndex = meld.FromSeat >= 0 ? rows - 1 : -1;
                float columnH = cardH + (rows - 1) * stepY;
                float offsetX = (meldInfos.Count - 1 - (groupCount - 1) * 0.5f) * columnPitch;
                Vector3 columnCenter = anchor + new Vector3(offsetX, 0f, 0f);
                var columnRects = new RectTransform[rows];

                if (sourceIndex >= 0)
                {
                    RectTransform source = TakeTableCard(meld.Cards[sourceIndex], meld.FromSeat);
                    if (source == null)
                    {
                        // 这张牌没在桌面上播出来（进桌/重连后的补拍）：从原主人的出牌位起跳。
                        var spawned = SpawnTempCard(meld.Cards[sourceIndex]);
                        source = spawned.Rect;
                        source.position = PlayPosition(SeatToViewIndex(meld.FromSeat, FindSelfSeat(room), playAreaRoots.Length));
                    }
                    columnRects[sourceIndex] = source;
                    flights.Add(new Flight
                    {
                        Rect = source,
                        From = source.position,
                        To = columnCenter + new Vector3(0f, columnH * 0.5f - cardH * 0.5f - sourceIndex * stepY, 0f),
                        FromScale = scale,
                        ToScale = scale,
                    });
                }

                for (int row = 0; row < rows; row++)
                {
                    if (row == sourceIndex) continue;
                    var fly = SpawnTempCard(meld.Cards[row]);
                    fly.SetFaceUp(false); // 手牌飞出时是背面，到了才翻开
                    fly.Rect.position = handPoint;
                    handCards.Add(fly);
                    columnRects[row] = fly.Rect;
                    flights.Add(new Flight
                    {
                        Rect = fly.Rect,
                        From = handPoint,
                        To = columnCenter + new Vector3(0f, columnH * 0.5f - cardH * 0.5f - row * stepY, 0f),
                        FromScale = scale,
                        ToScale = scale,
                    });
                }

                // 列内层级按顺序：上面的牌先落（在下层），下面的牌依次压在它上面，最下面的来源牌在最上层。
                for (int row = 0; row < rows; row++)
                {
                    var rect = columnRects[row];
                    if (rect != null) rect.SetAsLastSibling();
                }
                meldRectColumns.Add(columnRects);
            }

            if (flights.Count == 0) yield break;

            yield return StartCoroutine(RunFlights(flights, TableCardFlySeconds, epoch));
            if (_actionEpoch != epoch) yield break;
            for (int i = 0; i < handCards.Count; i++)
            {
                if (handCards[i] != null) handCards[i].SetFaceUp(true);
            }
            PlaceCountdown(view);

            // 碰/吃/招图标压在这些牌的中央，声音和图标同时出；图标弹出后稍停，整列趁图标停留飞进副露区。
            var firstMeld = meldInfos[0];
            switch ((Api.MeldKind)firstMeld.Kind)
            {
                case Api.MeldKind.MeldPeng: GameAudio.PlayPeng(); break;
                case Api.MeldKind.MeldChi: GameAudio.PlayChi(); break;
                default: GameAudio.PlayGang(firstMeld.Kind == (int)Api.MeldKind.MeldLong); break;
            }
            var effectRoutine = StartCoroutine(SeatEffectRoutine(view, MeldEffectKey(firstMeld.Kind),
                0.37f + MeldEffectHoldSeconds));
            yield return StartCoroutine(WaitHold(MeldEffectPopBeforeFly, epoch));
            if (_actionEpoch != epoch) yield break;

            // 整列飞进副露区并缩小；落位后由 RenderMelds 画出正式的副露牌，位置和大小完全重合，不再缩放回弹。
            // 目标位置要和 RenderMelds 的正式摆放一致：三个副露区共用同一套大小，按这一手之后各座位的副露算缩放。
            var meldRoot = meldRoots != null && view >= 0 && view < meldRoots.Length ? meldRoots[view] : null;
            bool fromRight = MeldFromRight(meldRoot);
            float fit = ComputeMeldFitAll(room, FindSelfSeat(room));
            float meldCardH = MeldCardHeight * fit;
            float meldScale = MeldCardWidth / prefabW * fit;
            flights.Clear();
            for (int g = 0; g < meldInfos.Count; g++)
            {
                var meld = meldInfos[g];
                int column = meldColumns[g];
                int rows = meld.Cards.Count;
                var columnRects = meldRectColumns[g];
                float meldH = meldCardH + (rows - 1) * MeldRowStep * fit;
                Vector3 target = MeldColumnCenter(view, column, rows, fromRight, fit);
                for (int row = 0; row < rows; row++)
                {
                    var rect = columnRects[row];
                    if (rect == null) continue;
                    // 换成正式副露列用的 Min 档牌面（宽度不变），落点和 RenderMelds 摆出来的牌完全重合。
                    var viewComp = rect.GetComponent<CardView>();
                    if (viewComp != null)
                    {
                        Vector3 worldPos = rect.position;
                        viewComp.SetFaceSize(CardView.FaceSize.Min);
                        viewComp.Bind(meld.Cards[row]);
                        rect.sizeDelta = new Vector2(prefabW, prefabW * viewComp.FaceAspect);
                        // Bind 会把节点位置/缩放重置回默认值，这里恢复成飞行起点。
                        rect.position = worldPos;
                        rect.localScale = Vector3.one * scale;
                    }
                    flights.Add(new Flight
                    {
                        Rect = rect,
                        From = rect.position,
                        To = target + new Vector3(0f, meldH * 0.5f - meldCardH * 0.5f - row * MeldRowStep * fit, 0f),
                        FromScale = scale,
                        ToScale = meldScale,
                    });
                }
            }
            yield return StartCoroutine(RunFlights(flights, MeldFlySeconds, epoch));
            DestroyTempCards();
            if (_actionEpoch != epoch) yield break;
            if (effectRoutine != null) yield return effectRoutine;
        }

        private IEnumerator RunMeldStep(ActionStep step, List<PopInRequest> popIns)
        {
            if (step == null || step.Room == null || step.Meld == null || step.Meld.Cards.Count == 0) yield break;
            var room = step.Room;
            var meld = step.Meld;
            int epoch = _actionEpoch;

            int ownerSeat = step.Seat;
            int viewCount = meldRoots != null && meldRoots.Length > 0 ? meldRoots.Length : 3;
            int view = SeatToViewIndex(ownerSeat, FindSelfSeat(room), viewCount);
            if (view < 0 || view >= _meldRevealPending.Length) yield break;

            _meldRevealPending[view] = true;

            // 副露动作只保留被取走的来源牌，其他出牌位上的旧蹚出牌先清掉。
            ClearTableSlotsExceptSeat(meld.FromSeat);
            yield return StartCoroutine(PlayMeldClaim(room, ownerSeat, view, meld, step.MeldColumn, epoch));
            if (_actionEpoch != epoch) yield break;
            ClearTableCard();

            PopInRequest request = null;
            if (step.MeldColumn >= 0)
            {
                int shown = _meldShownCount[view];
                if (step.MeldColumn == shown)
                {
                    _meldShownCount[view] = step.MeldColumn + 1;
                    // 飞过来的临时牌马上换成正式副露列（位置、大小完全一致，不再做落位缩放）：
                    // 同一份快照里连续副露时，先摆好的那一列保持显示，不会等到整份快照播完才一起出现。
                    RenderMelds(room, view);
                    _meldRevealPending[view] = false;
                }
                else if (step.MeldColumn > shown)
                {
                    request = new PopInRequest { View = view, FromColumn = shown, Total = step.MeldTotal };
                    _meldShownCount[view] = step.MeldColumn + 1;
                }
            }
            _meldRevealPending[view] = false;
            if (request != null) popIns.Add(request);
        }

        private static bool IsChiMeldStep(ActionStep step)
        {
            return step != null && step.Kind == StepKind.Meld && step.Meld != null &&
                   step.Meld.Kind == (int)Api.MeldKind.MeldChi;
        }

        private static bool IsChiGroupMember(ActionStep first, ActionStep next)
        {
            if (first == null || next == null || next.Kind != StepKind.Meld || next.Meld == null) return false;
            if (next.Room != first.Room || next.Seat != first.Seat) return false;
            if (IsChiMeldStep(next)) return true;
            // 兼容比牌整列的 Meld 未填 kind 的情况（来源为 -1）。
            return next.Meld.FromSeat < 0 && next.Meld.Kind == (int)Api.MeldKind.MeldUnspecified;
        }

        private IEnumerator RunMeldGroupStep(List<ActionStep> group, List<PopInRequest> popIns)
        {
            if (group == null || group.Count == 0) yield break;
            var first = group[0];
            if (first == null || first.Room == null) yield break;
            var room = first.Room;
            int ownerSeat = first.Seat;
            int epoch = _actionEpoch;

            int viewCount = meldRoots != null && meldRoots.Length > 0 ? meldRoots.Length : 3;
            int view = SeatToViewIndex(ownerSeat, FindSelfSeat(room), viewCount);
            if (view < 0 || view >= _meldRevealPending.Length) yield break;

            _meldRevealPending[view] = true;

            // 副露动作只保留被取走的来源牌，其他出牌位上的旧蹚出牌先清掉。
            int keepSeat = -1;
            for (int i = 0; i < group.Count; i++)
            {
                var meld = group[i] != null ? group[i].Meld : null;
                if (meld != null && meld.FromSeat >= 0)
                {
                    keepSeat = meld.FromSeat;
                    break;
                }
            }
            ClearTableSlotsExceptSeat(keepSeat);

            yield return StartCoroutine(PlayMeldClaims(room, ownerSeat, view, group, epoch));
            if (_actionEpoch != epoch) yield break;
            ClearTableCard();

            PopInRequest request = null;
            for (int i = 0; i < group.Count; i++)
            {
                var step = group[i];
                if (step == null || step.MeldColumn < 0) continue;
                int shown = _meldShownCount[view];
                if (step.MeldColumn == shown)
                {
                    _meldShownCount[view] = step.MeldColumn + 1;
                    RenderMelds(room, view);
                    _meldRevealPending[view] = false;
                }
                else if (step.MeldColumn > shown)
                {
                    request = new PopInRequest { View = view, FromColumn = shown, Total = step.MeldTotal };
                    _meldShownCount[view] = step.MeldColumn + 1;
                }
            }
            _meldRevealPending[view] = false;
            if (request != null) popIns.Add(request);
        }

        private IEnumerator RunSelfDiscard(SelfDiscardCommand cmd)
        {
            if (cmd == null || cmd.Room == null || cmd.Cards.Count == 0) yield break;
            var room = cmd.Room;
            int epoch = _actionEpoch;
            int version = _selfDiscardVersion;
            int seat = FindSelfSeat(room);

            // 自己开始出牌时，之前没被吃/碰/招走的蹚出牌立即消失。
            ClearTableSlotsExceptSeat(seat);

            _presentedDiscardIds.Clear();
            _presentedDiscardCards.Clear();
            _presentedDiscardSeat = seat;

            // 点「打牌」按钮出牌不会经过 HandView 的拖拽流程，这里同步把手牌里的这些牌移除。
            if (!cmd.HandAlreadyRemoved && handView != null)
            {
                var hand = new List<CardInfo>(room.MyCards);
                hand.RemoveAll(c => cmd.Contains(c.Id));
                handView.ApplyCards(hand);
            }

            int voice = 0;
            var first = cmd.Cards[0];
            if (first != null && ChangPaiCard.TryFrom(first, out var model))
                voice = model.Case == ChangPaiCase.Large ? 10 + (int)model.Rank : (int)model.Rank;

            // 拖牌出牌时牌已停在出牌线上，桌面出牌位接管后立刻收掉拖拽留下的那张牌，避免和新牌重叠。
            if (cmd.HandAlreadyRemoved && handView != null) handView.ReleasePlayedDragCards();

            // 谁打出什么牌直接用出牌位的大牌展示（中间盖「打」徽标），不再播文字提示。
            // 刚摸/翻出来的这张牌接着被打出去：牌留在原位，只把徽标换成「打」。
            var slot = SlotForSeat(room, seat);
            bool reuse = cmd.Cards.Count == 1 && cmd.Cards[0] != null && slot != null && slot.Shown &&
                         slot.IsDraw && slot.Seat == seat && slot.Faces.Count == 1 &&
                         SameFace(slot.Faces[0], cmd.Cards[0]);
            if (reuse)
            {
                slot.IsDraw = false;
                slot.HideInRiver = false;
                slot.HideRiverCardId = 0;
                slot.RiverBaseCount = CountRiverFace(room, seat, cmd.Cards[0]);
                LayoutTableColumn(slot);
                PresentTableBadge(slot, "打", DiscardBadgeColor, false);
                RenderRivers(room);
            }
            // 拖牌出牌（与视频一致）：单牌从出牌线飞到出牌位上方停一下，再变成竖长「打」牌落到位；
            // 点「打牌」按钮出牌则从手牌区直接飞过来。
            else if (cmd.HandAlreadyRemoved && handView != null)
            {
                yield return StartCoroutine(PresentSelfDragDiscard(room, seat, cmd.Cards,
                    handView.PlayLineWorldPoint, epoch, false));
            }
            else
            {
                yield return StartCoroutine(PresentDiscardColumn(room, seat, cmd.Cards, false, false, false, epoch, null, false));
            }
            if (_actionEpoch != epoch || version != _selfDiscardVersion) yield break;

            // 本地预出牌时新牌还没进服务端牌河快照，先不隐藏旧同面子牌；等服务器确认快照中同面河牌数量增加后再隐藏新牌。
            slot = SlotForSeat(room, seat);
            if (slot != null)
            {
                slot.HideInRiver = true;
                slot.HideRiverCardId = 0;
                if (slot.RiverBaseCount < 0)
                    slot.RiverBaseCount = CountRiverFace(room, seat, cmd.Cards[0]);
            }

            GameAudio.PlayDiscard(voice);

            for (int i = 0; i < cmd.Cards.Count; i++)
            {
                var card = cmd.Cards[i];
                if (card == null) continue;
                if (!_presentedDiscardIds.Contains(card.Id)) _presentedDiscardIds.Add(card.Id);
                if (!_presentedDiscardCards.Contains(card)) _presentedDiscardCards.Add(card);
            }

            // 牌停在出牌位报牌；报牌停留结束后才轮到后续快照里的被碰/吃走。
            float hold = Mathf.Max(discardPresentSeconds, GameAudio.DiscardVoiceSeconds(voice) + 0.15f);
            yield return StartCoroutine(WaitHold(hold, epoch, version));
        }

        /// <summary>
        /// 复制一份只用于展示的牌局快照。ProtoMapper 每次推送都会原地改写同一个 RoomState，
        /// 队列里的动作必须保留推送时的状态，所以这里按引用复制牌面对象、按新实例复制集合。
        /// </summary>
        private static RoomState SnapshotRoom(RoomState src)
        {
            if (src == null) return null;

            var copy = new RoomState
            {
                RoomId = src.RoomId,
                OwnerId = src.OwnerId,
                CompetitionId = src.CompetitionId,
                BaseScore = src.BaseScore,
                RoundIndex = src.RoundIndex,
                TotalRounds = src.TotalRounds,
                State = src.State,
                Matchmaking = src.Matchmaking,
                Training = src.Training,
                CurrentSeat = src.CurrentSeat,
                CountdownMs = src.CountdownMs,
                WaitDeadlineMs = src.WaitDeadlineMs,
                Pot = src.Pot,
                Phase = src.Phase,
                WallRemain = src.WallRemain,
                DealerSeat = src.DealerSeat,
                LastDiscardSeat = src.LastDiscardSeat,
                LastCardIsDraw = src.LastCardIsDraw,
                RulesText = src.RulesText,
                LocationConfirmPending = src.LocationConfirmPending,
                Declaring = src.Declaring,
                SelfCanDeclareBao = src.SelfCanDeclareBao,
                SelfCanSpecialWin = src.SelfCanSpecialWin,
                DeclareDeadlineMs = src.DeclareDeadlineMs,
                DeadlineAtMs = src.DeadlineAtMs,
                ClaimOptions = src.ClaimOptions,
                Recommendation = src.Recommendation,
                DrawAckRequired = src.DrawAckRequired,
                ResultSeq = src.ResultSeq,
                DissolveVote = src.DissolveVote,
                KickVote = src.KickVote,
                VoteCooldownUntilMs = src.VoteCooldownUntilMs,
            };

            foreach (var seat in src.Seats)
            {
                var target = new SeatInfo
                {
                    Seat = seat.Seat,
                    PlayerId = seat.PlayerId,
                    Nickname = seat.Nickname,
                    AvatarUrl = seat.AvatarUrl,
                    Gold = seat.Gold,
                    Score = seat.Score,
                    Ready = seat.Ready,
                    Online = seat.Online,
                    CardCount = seat.CardCount,
                    IsDealer = seat.IsDealer,
                    Out = seat.Out,
                    ZhaoCount = seat.ZhaoCount,
                    Latitude = seat.Latitude,
                    Longitude = seat.Longitude,
                    UserId = seat.UserId,
                    LocationConfirmed = seat.LocationConfirmed,
                    Bao = seat.Bao,
                    DeclareResponded = seat.DeclareResponded,
                    Trustee = seat.Trustee,
                    Left = seat.Left,
                };
                target.Melds.AddRange(seat.Melds);
                target.Hand.AddRange(seat.Hand);
                copy.Seats.Add(target);
            }

            copy.MyCards.AddRange(src.MyCards);
            copy.TableCards.AddRange(src.TableCards);
            foreach (var pair in src.TableCardFlips) copy.TableCardFlips[pair.Key] = pair.Value;
            copy.LastDiscard.AddRange(src.LastDiscard);
            copy.SelfQuadCards.AddRange(src.SelfQuadCards);
            copy.LocationConflicts.AddRange(src.LocationConflicts);
            copy.ConflictLocations.AddRange(src.ConflictLocations);
            copy.Locations.AddRange(src.Locations);

            // 牌河归属映射挂在 RoomState 实例上，必须一并搬到快照里。
            var played = src.GetPlayedSeatMap();
            if (played != null)
            {
                var copyMap = copy.GetPlayedSeatMap();
                foreach (var pair in played) copyMap[pair.Key] = pair.Value;
            }

            return copy;
        }

        private void ApplyRoomRender(RoomState room)
        {
            _presentedDiscardIds.Clear();
            _presentedDiscardCards.Clear();
            _presentedDiscardSeat = -1;
            RenderRoomInternal(room);
        }

        private void RenderRoomInternal(RoomState room)
        {
            // 回放帧复用牌局内的牌桌表现，跳过房间/按钮等联网控件刷新。
            if (ReplaySession.Active)
            {
                RenderReplayRoom(room);
                return;
            }

            Debug.Log($"[Table] render state={room.State} gameStarted={_gameStarted} phase={room.Phase} hand={room.MyCards.Count} seats={room.Seats.Count} handView={(handView != null)}");
            // 换房间/换局时重置自动理牌状态：新一局发牌后再随机理一次。
            if (room.RoomId != _handArrangeRoomId || room.RoundIndex != _handArrangeRoundIndex)
            {
                _handArrangeRoomId = room.RoomId;
                _handArrangeRoundIndex = room.RoundIndex;
                _dealHandArranged = false;
                _selfMeldArrangeBaseline = -1;
            }
            // 行牌阶段必须已收到 GameStartEvent；等待/局间则重置，下一局重新等待服务器推送
            if (room.State != 2) _gameStarted = false;

            // 邀请只在“从未开局”的准备阶段显示：换房间时重置，只要开过局（含第一局结束）就不再出现。
            if (room.RoomId != _inviteRoomId)
            {
                _inviteRoomId = room.RoomId;
                _everStarted = false;
            }
            if (room.State == 2 || room.State == 3) _everStarted = true;

            // 结束态/局间保留桌面蹚出牌和副露的最后状态，直到下一局开始再清空。
            if (room.Phase == "finished") _roundEnded = true;
            if (room.State == 2) CacheRoundMelds(room);

            // 读取服务端绝对截止时间，行牌/声明/响应阶段都显示倒计时
            RefreshCountdown();

            if (roomInfoText != null)
            {
                string competition = string.IsNullOrEmpty(room.CompetitionId) ? string.Empty : $"  比赛 {room.CompetitionId}";
                // 匹配房没有房间号，显示底分；创建房间（含训练房）按效果图显示局数与比赛编号
                roomInfoText.text = room.Matchmaking
                    ? $"底分 {room.BaseScore}{competition}"
                    : $"局数{room.RoundIndex}/{room.TotalRounds} 比赛编号：{room.RoomId}{competition}";
            }
            if (potText != null)
                potText.text = room.WallRemain > 0 ? room.WallRemain.ToString() : string.Empty;

            // 服务端 players 含全部玩家；显示位固定以自己为 0 号（最下方），其他人按座位顺序环绕。
            int selfSeat = FindSelfSeat(room);
            bool hasActiveSeat = room.State == 2 && (room.Phase == "playing" || room.Phase == "claiming");
            int potLeftCount = 0;
            int potRightCount = 0;
            for (int view = 0; view < seatViews.Length; view++)
            {
                if (seatViews[view] == null) continue;
                SeatInfo seat = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, seatViews.Length) == view);
                if (seat != null)
                {
                    seatViews[view].Bind(seat);
                    // 当前操作玩家头像显示呼吸框
                    seatViews[view].SetCurrent(hasActiveSeat && seat.Seat == room.CurrentSeat);
                    // 顶部的两个红色小牌显示其他玩家剩余张数（头像框里不再显示）。
                    if (view == 1) potRightCount = seat.CardCount;
                    else if (view == 2) potLeftCount = seat.CardCount;
                }
                else
                {
                    seatViews[view].SetEmpty();
                }
            }
            if (_txtPotLeft != null) _txtPotLeft.text = potLeftCount > 0 ? potLeftCount.ToString() : string.Empty;
            if (_txtPotRight != null) _txtPotRight.text = potRightCount > 0 ? potRightCount.ToString() : string.Empty;

            RefreshProfileText(room);

            // 开局发牌后的第一份手牌随机理一次；自己新增吃/碰/招/垅副露后按最优牌型自动理牌。
            HandView.ArrangeMode handArrangeMode = HandView.ArrangeMode.None;
            SeatInfo ownSeatInfo = room.Seats.Find(s => s.Seat == selfSeat);
            int ownMeldCount = CountSeatMelds(ownSeatInfo);
            if (!_dealHandArranged && room.State == 2 && room.MyCards.Count > 0)
            {
                _dealHandArranged = true;
                handArrangeMode = HandView.ArrangeMode.Random;
            }
            else if (_selfMeldArrangeBaseline >= 0 && ownMeldCount > _selfMeldArrangeBaseline)
            {
                handArrangeMode = HandView.ArrangeMode.Best;
            }
            _selfMeldArrangeBaseline = ownMeldCount;

            if (handView != null) handView.SetDragPlayEnabled(CanSelfDiscard(room));
            if (handView != null) handView.ApplyCards(room.MyCards, handArrangeMode);
            if (handView != null) handView.SetWinCard(OwnWinCard(room));
            ApplyRecommendation(room);

            RefreshReadyButton(room);
            RefreshInviteButton(room);
            RefreshChangeTableButton(room);
            RefreshVoteButton(room);
            RefreshSidebarButtons(room);
            LayoutPrepButtons();
            RefreshActions(room);
            RefreshLocationConfirm(room);
            RefreshExitButton(room);
            RefreshDissolveVotePanel(room);
            RefreshKickVotePanel(room);

            RenderPlayAreas(room);
            RenderMelds(room);
            RenderRevealedHands(room);
            RenderLastDiscard(room);
            RenderRivers(room);
            UpdateAudioStateDiff(room);
        }

        // ============================== 动作音效 ==============================

        /// <summary>
        /// 服务端只推送牌局快照，没有独立的动作事件；这里对比上一次快照，
        /// 识别摸牌（手牌数增加）、出牌（牌河增加）、碰/吃/招/垅（副露增加）和轮到自己。
        /// </summary>
        private void UpdateAudioStateDiff(RoomState room)
        {
            if (room == null)
            {
                _audioSnapshotReady = false;
                return;
            }

            // 换房间或换局时重建基线，避免把发牌/重连快照当成摸牌、出牌。
            if (!_audioSnapshotReady || room.RoomId != _audioRoomId || room.RoundIndex != _audioRoundIndex)
            {
                _audioRoomId = room.RoomId;
                _audioRoundIndex = room.RoundIndex;
                _audioSnapshotReady = true;
                _pendingTurnSound = false;
                CaptureAudioSnapshot(room);
                return;
            }

            bool inGame = room.State == 2 && _gameStarted;
            // 开局后的第一份真正的行牌快照只用来建立基线，响铃交给洗牌/发牌音效。
            bool suppressDiff = inGame && _suppressAudioUntilPlaying;
            bool roundPhase = room.Phase == "playing" || room.Phase == "claiming" || room.Phase == "declaring";

            if (inGame)
            {
                bool forceTurn = suppressDiff && room.Phase == "playing";
                if (_pendingTurnSound)
                {
                    _pendingTurnSound = false;
                    forceTurn = true;
                }
                PlayTurnIfNeeded(room, forceTurn);
                if (suppressDiff && roundPhase) _suppressAudioUntilPlaying = false;
            }

            CaptureAudioSnapshot(room);
        }

        private void CaptureAudioSnapshot(RoomState room)
        {
            _audioPrevPhase = room.Phase ?? string.Empty;
            _audioPrevCurrentSeat = room.CurrentSeat;
        }

        /// <summary>行牌阶段轮到自己时播放提示音；force 用于开局后的第一份快照。</summary>
        private void PlayTurnIfNeeded(RoomState room, bool force)
        {
            if (room.Phase != "playing" || room.CurrentSeat != FindSelfSeat(room)) return;

            bool entered = force || _audioPrevPhase != "playing" || _audioPrevCurrentSeat != room.CurrentSeat;
            if (entered) GameAudio.PlayTurn();
        }

        /// <summary>副露动作对应的特效贴图名。</summary>
        private static string MeldEffectKey(int kind)
        {
            switch ((Api.MeldKind)kind)
            {
                case Api.MeldKind.MeldPeng: return "EffectText/EffectPeng";
                case Api.MeldKind.MeldChi: return "EffectText/EffectChi";
                case Api.MeldKind.MeldZhao: return "EffectText/EffectZhao";
                case Api.MeldKind.MeldLong: return "EffectText/EffectLong";
                default: return null;
            }
        }

        /// <summary>按座位号在对应位置播一次操作特效（胡牌等不涉及副露的场景用）。</summary>
        private void PlaySeatEffect(RoomState room, int seat, string key)
        {
            if (room == null || seat < 0 || string.IsNullOrEmpty(key)) return;
            if (seatEffectImages == null || seatEffectImages.Length == 0) return;

            int view = SeatToViewIndex(seat, FindSelfSeat(room), seatEffectImages.Length);
            StartCoroutine(SeatEffectRoutine(view, key, Mathf.Max(0.2f, seatEffectSeconds)));
        }

        /// <summary>把特效图压在该座位出牌位的桌面牌上，做一次「弹出 → 停留 → 淡出」，播完隐藏。</summary>
        private IEnumerator SeatEffectRoutine(int view, string key, float seconds)
        {
            if (seatEffectImages == null || view < 0 || view >= seatEffectImages.Length) yield break;

            var image = seatEffectImages[view];
            var sprite = string.IsNullOrEmpty(key) ? null : GameArt.Load(key);
            if (image == null || sprite == null) yield break;

            // 碰/吃/招的字要压在所有牌（桌面牌、碰牌竖列）上面：播放期间提到最上层，播完放回原位。
            int siblingIndex = image.transform.GetSiblingIndex();
            image.transform.SetAsLastSibling();

            image.sprite = sprite;
            image.gameObject.SetActive(true);
            var rect = image.rectTransform;
            rect.position = PlayPosition(view);
            var color = image.color;
            color.a = 0f;
            image.color = color;

            const float popTime = 0.18f;
            float t = 0f;
            while (t < popTime)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / popTime);
                float s = Mathf.Lerp(0.55f, 1.12f, k);
                rect.localScale = new Vector3(s, s, 1f);
                color.a = Mathf.Clamp01(k * 1.6f);
                image.color = color;
                yield return null;
            }

            float hold = Mathf.Max(0.05f, seconds - popTime - 0.22f);
            float ht = 0f;
            while (ht < hold)
            {
                ht += Time.unscaledDeltaTime;
                float s = Mathf.Lerp(1.12f, 1f, Mathf.Clamp01(ht / 0.12f));
                rect.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            float fade = 0f;
            while (fade < 0.22f)
            {
                fade += Time.unscaledDeltaTime;
                color.a = 1f - Mathf.Clamp01(fade / 0.22f);
                image.color = color;
                yield return null;
            }

            image.gameObject.SetActive(false);
            rect.localScale = Vector3.one;
            color.a = 1f;
            image.color = color;
            if (image != null) image.transform.SetSiblingIndex(siblingIndex);
        }

        /// <summary>新副露：先播特效，播完再把牌放上桌（直接以正式大小出现，不再缩放回弹）。</summary>
        private IEnumerator RevealMeldRoutine(RoomState room, int view, int from, int total)
        {
            _meldRevealPending[view] = true;
            int version = _meldRevealVersion[view];

            string key = null;
            if (room != null)
            {
                int selfSeat = FindSelfSeat(room);
                var seatInfo = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, meldRoots.Length) == view);
                if (seatInfo != null)
                {
                    var visible = new List<MeldInfo>();
                    foreach (var meld in seatInfo.Melds)
                        if (meld.Cards != null && meld.Cards.Count > 0) visible.Add(meld);
                    if (from >= 0 && from < visible.Count) key = MeldEffectKey(visible[from].Kind);
                }
            }

            float effectSeconds = Mathf.Max(0.2f, seatEffectSeconds);
            yield return StartCoroutine(SeatEffectRoutine(view, key, effectSeconds));
            if (meldRevealDelaySeconds > 0f) yield return new WaitForSeconds(meldRevealDelaySeconds);
            // 期间换局/换房则丢弃这次补牌，避免把旧局的数量写回去
            if (_meldRevealVersion[view] != version) yield break;

            _meldShownCount[view] = total;
            _meldRevealPending[view] = false;

            if (room != null) RenderMelds(room);
        }

        /// <summary>换局/换房时把副露基数重置，下一局第一手不会误播特效。</summary>
        private void ResetMeldRevealState()
        {
            for (int i = 0; i < _meldShownCount.Length; i++)
            {
                _meldShownCount[i] = 0;
                _meldRevealPending[i] = false;
                _meldRevealVersion[i]++;
            }
            _meldBaselinePending = true;
            if (seatEffectImages == null) return;
            for (int i = 0; i < seatEffectImages.Length; i++)
            {
                var image = seatEffectImages[i];
                if (image == null) continue;
                image.gameObject.SetActive(false);
                image.rectTransform.localScale = Vector3.one;
            }
        }

        /// <summary>只保留等待响应的牌（最后出牌）展示。牌堆节点只当摸牌起点，不再摆到桌面正中。</summary>
        private void BuildSpecialCardDisplay()
        {
            if (lastDiscardText != null)
                lastDiscardText.rectTransform.anchoredPosition = lastDiscardTextPosition;
            if (lastDiscardRoot != null)
                lastDiscardRoot.anchoredPosition = lastDiscardCardPosition;
        }

        private static int CountSeatMelds(SeatInfo seat)
        {
            if (seat == null || seat.Melds == null) return 0;
            int count = 0;
            foreach (var meld in seat.Melds)
                if (meld != null && meld.Cards != null && meld.Cards.Count > 0) count++;
            return count;
        }

        private static int FindSelfSeat(RoomState room)
        {
            long myId = PlayerData.Info != null ? PlayerData.Info.PlayerId : 0;
            if (myId != 0)
            {
                var self = room.Seats.Find(s => s.PlayerId == myId);
                if (self != null) return self.Seat;
            }
            return 0;
        }

        /// <summary>当前是否轮到自己自由出牌（非声明/响应阶段，且行动座位是自己）。</summary>
        private static bool CanSelfDiscard(RoomState room)
        {
            return room != null && room.State == 2 && room.Phase == "playing" &&
                   !room.Declaring && room.CurrentSeat == FindSelfSeat(room);
        }

        /// <summary>
        /// 服务端座位号 → 牌桌显示位：自己固定在 0（最下方），1=下家（右侧），2=上家（左侧）。
        /// 座位视图、牌河、副露都使用同一套映射，保证牌桌随自己视角旋转。
        /// </summary>
        private static int SeatToViewIndex(int seat, int selfSeat, int viewCount)
        {
            if (viewCount <= 0) return 0;
            int offset = (seat - selfSeat) % viewCount;
            return offset < 0 ? offset + viewCount : offset;
        }

        /// <summary>收到服务器推送的 GameStartEvent 后，才进入本局行牌阶段。</summary>
        private void OnGameStarted(RoomState room)
        {
            // 新一局开始：先停掉上一局还在播的动作，再清空所有上一局桌面显示，等本局快照重新渲染。
            _actionQueue.Clear();
            _actionEpoch++;
            _selfDiscardVersion++;
            ClearAllRoundDisplay();

            _gameStarted = true;
            _everStarted = true;
            // 开局后不再允许踢人投票，按钮立刻隐藏，不等下一次房间快照。
            if (voteButton != null) voteButton.gameObject.SetActive(false);
            // 开局后的第一份行牌快照建立音效基线，避免把发牌当成摸牌。
            _suppressAudioUntilPlaying = true;
            _initialDealBaselineDone = false;

            // 每局只播放一次洗牌/发牌音效（重连重推 GameStartEvent 时不重复播放）。
            if (room != null)
            {
                if (room.RoomId != _lastDealRoomId)
                {
                    _lastDealRoomId = room.RoomId;
                    _lastDealRound = -1;
                }
                if (room.RoundIndex == _lastDealRound) return;
                _lastDealRound = room.RoundIndex;
            }
            GameAudio.PlayShuffleAndDeal();
        }

        private const float PlayAreaCardMaxSpacing = 36f;
        /// <summary>min 档牌面显示宽高（按新图 50×60 的比例换算：宽固定 32，高 38.4）。</summary>
        private const float MinCardWidth = 32f;
        private const float MinCardHeight = 38.4f;
        /// <summary>min 档牌面的高宽比，按它反推牌节点高度，图片不会被拉伸。</summary>
        private const float MinCardAspect = MinCardHeight / MinCardWidth;

        /// <summary>牌局内不铺常驻牌河：桌面同一时刻只在出牌位留一张牌（见 RunDrawStep / RunDiscardStep），回放保持一致。</summary>
        private void RenderPlayAreas(RoomState room)
        {
            if (room == null || cardPrefab == null) return;
            ClearCards(playAreaRoots);
        }

        // ============================== 牌河（Min 小牌横排 + 打/翻小签） ==============================
        // 效果图位置：左右两家的牌河在各自头像下方靠屏幕边缘横排，自己的牌河在自己副露区上方靠左；
        // 牌用 Min 档小牌，每张牌底部压「打 / 翻」小签。每个座位最新那张牌由出牌位的大牌展示，牌河只铺更早的。
        private const float RiverTileWidth = 41.8f;
        private const float RiverTileHeight = 50.2f;
        private const float RiverPitch = 45.5f;
        private const float RiverRowStep = 54.2f;
        private const int RiverPerRow = 4;
        private const float RiverTagWidth = 41.8f;
        private const float RiverTagHeight = 17.4f;
        private const float RiverTagLift = 5.2f;
        /// <summary>牌河块底边相对副露区上沿的偏移（画布像素）：效果图里牌河紧贴在副露区上方。</summary>
        private const float RiverAboveMeld = 4f;

        private RectTransform _riverRoot;
        private Sprite _riverTagDiscard;
        private Sprite _riverTagFlip;

        /// <summary>牌河容器：运行时创建，压在牌桌背景之上、出牌位大牌和副露之下。</summary>
        private RectTransform RiverRoot
        {
            get
            {
                if (_riverRoot != null) return _riverRoot;
                var go = new GameObject("_trRivers", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                _riverRoot = (RectTransform)go.transform;
                _riverRoot.anchorMin = new Vector2(0.5f, 0.5f);
                _riverRoot.anchorMax = new Vector2(0.5f, 0.5f);
                _riverRoot.pivot = new Vector2(0.5f, 0.5f);
                _riverRoot.anchoredPosition = Vector2.zero;
                _riverRoot.sizeDelta = Vector2.zero;
                var anchor = transform.Find("_tableCard");
                if (anchor == null && meldRoots != null && meldRoots.Length > 0 && meldRoots[0] != null) anchor = meldRoots[0];
                if (anchor != null) _riverRoot.SetSiblingIndex(anchor.GetSiblingIndex());
                return _riverRoot;
            }
        }

        /// <summary>牌河块底边（右家为右下角）在本面板坐标系里的位置：贴着该座位副露区的上沿、靠屏幕边。</summary>
        private Vector2 RiverAnchor(int view, bool fromRight)
        {
            var mroot = meldRoots != null && view >= 0 && view < meldRoots.Length ? meldRoots[view] : null;
            if (mroot == null) return new Vector2(fromRight ? 457.1f : -457.1f, 542.9f);
            float rx = fromRight ? mroot.rect.xMax : mroot.rect.xMin;
            float ry = mroot.rect.yMax;
            var local = transform.InverseTransformPoint(mroot.TransformPoint(new Vector3(rx, ry, 0f)));
            return new Vector2(local.x, local.y - RiverAboveMeld);
        }

        /// <summary>按快照把三个座位的牌河铺成横排小牌（带打/翻小签）。</summary>
        private void RenderRivers(RoomState room)
        {
            var root = RiverRoot;
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
                Destroy(root.GetChild(i).gameObject);

            if (room == null || room.State != 2 || cardPrefab == null) return;
            EnsureTableSlots();

            int selfSeat = FindSelfSeat(room);
            int viewCount = playAreaRoots != null && playAreaRoots.Length > 0 ? playAreaRoots.Length : 3;
            var map = room.GetPlayedSeatMap();

            // 按出牌顺序收集每个座位的牌河（牌 Id + 是否翻牌）。
            var rows = new List<int>[viewCount];
            for (int v = 0; v < viewCount; v++) rows[v] = new List<int>();
            if (map != null)
            {
                foreach (var id in room.TableCards)
                {
                    if (id <= 0 || !map.TryGetValue(id, out int seat) || seat < 0) continue;
                    int view = SeatToViewIndex(seat, selfSeat, viewCount);
                    if (view < 0 || view >= viewCount) continue;
                    rows[view].Add(id);
                }
            }

            if (_riverTagDiscard == null) _riverTagDiscard = GameArt.Load("Deal/DiscardTagSmall");
            if (_riverTagFlip == null) _riverTagFlip = GameArt.Load("Deal/FlipTagSmall");

            float prefabW = Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x);
            float scale = RiverTileWidth / prefabW;

            for (int view = 0; view < viewCount; view++)
            {
                var list = rows[view];
                if (list.Count == 0) continue;

                // 本次快照里还没轮到展示的大牌先从牌河隐藏，避免牌河先出现、再变出牌、再回牌河。
                if (_pendingRiverHideRefs.Count > 0)
                    list.RemoveAll(id => _pendingRiverHideRefs.ContainsKey(id));

                // 出牌位大牌正在展示的那张（必须是牌河里同一张牌）不重复铺进牌河；按精确牌河 Id 隐藏，避免同牌面旧河牌被误删。
                if (view < _tableSlots.Length)
                {
                    var slot = _tableSlots[view];
                    if (slot != null && slot.Shown && slot.HideInRiver &&
                        slot.Faces.Count == 1 && slot.Faces[0] != null)
                    {
                        var shown = slot.Faces[0];
                        bool hidden = slot.HideRiverCardId > 0 && list.Remove(slot.HideRiverCardId);
                        if (!hidden && slot.RiverBaseCount >= 0)
                        {
                            // 自己本地出牌：等服务器快照里同面河牌数量真的增加后，再隐藏新进河的那张。
                            if (CountRiverFace(room, slot.Seat, shown) > slot.RiverBaseCount)
                            {
                                slot.HideRiverCardId = FindLastRiverCardId(room, slot.Seat, shown);
                                if (slot.HideRiverCardId > 0) list.Remove(slot.HideRiverCardId);
                            }
                        }
                        else if (!hidden && slot.RiverBaseCount < 0)
                        {
                            // 断线重连/回放或同面牌编号变化：从牌河最后一张同面牌解析。
                            int candidate = FindLastRiverCardId(room, slot.Seat, shown);
                            bool isRiverFlip = candidate > 0 && room.TableCardFlips != null &&
                                               room.TableCardFlips.TryGetValue(candidate, out bool flipFlag) && flipFlag;
                            if (candidate > 0 && list.Count > 0 && list[list.Count - 1] == candidate &&
                                (!slot.IsDraw || isRiverFlip))
                            {
                                slot.HideRiverCardId = candidate;
                                list.Remove(candidate);
                            }
                        }
                    }
                }
                if (list.Count == 0) continue;

                bool fromRight = view == 1;
                Vector2 anchor = RiverAnchor(view, fromRight);

                for (int i = 0; i < list.Count; i++)
                {
                    int id = list[i];
                    var info = ChangPaiCard.GetById(id);
                    if (info == null || info.Rank < 1 || info.Rank > 10) continue;
                    var card = new CardInfo { Id = id, Rank = info.Rank, Suit = info.Suit == 1 ? 1 : 0 };
                    bool isFlip = room.TableCardFlips != null && room.TableCardFlips.TryGetValue(id, out bool f) && f;

                    var clone = Instantiate(cardPrefab, root);
                    clone.name = $"River_{view}_{i}";
                    clone.SetFaceSize(CardView.FaceSize.Min);
                    clone.Bind(card);
                    clone.SetFaceUp(true);
                    DisableInteraction(clone);
                    var rect = clone.Rect;
                    rect.sizeDelta = new Vector2(prefabW, prefabW * clone.FaceAspect);
                    rect.anchorMin = new Vector2(0.5f, 0.5f);
                    rect.anchorMax = new Vector2(0.5f, 0.5f);
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.localRotation = Quaternion.identity;
                    rect.localScale = Vector3.one * scale;

                    int col = i % RiverPerRow;
                    int rowIndex = i / RiverPerRow;
                    float x = fromRight
                        ? anchor.x - col * RiverPitch - RiverTileWidth * 0.5f
                        : anchor.x + col * RiverPitch + RiverTileWidth * 0.5f;
                    float y = anchor.y + rowIndex * RiverRowStep + RiverTileHeight * 0.5f;
                    rect.anchoredPosition = new Vector2(x, y);

                    // 牌底压「打 / 翻」小签（效果图样式）。
                    var tagSprite = isFlip ? _riverTagFlip : _riverTagDiscard;
                    if (tagSprite == null) continue;
                    var tagGo = new GameObject("RiverTag", typeof(RectTransform), typeof(Image));
                    tagGo.transform.SetParent(rect, false);
                    var tagRect = (RectTransform)tagGo.transform;
                    tagRect.anchorMin = new Vector2(0.5f, 0f);
                    tagRect.anchorMax = new Vector2(0.5f, 0f);
                    tagRect.pivot = new Vector2(0.5f, 0.5f);
                    float inv = 1f / Mathf.Max(0.01f, scale);
                    tagRect.sizeDelta = new Vector2(RiverTagWidth * inv, RiverTagHeight * inv);
                    tagRect.anchoredPosition = new Vector2(0f, RiverTagLift * inv);
                    var tagImg = tagGo.GetComponent<Image>();
                    tagImg.sprite = tagSprite;
                    tagImg.color = Color.white;
                    tagImg.preserveAspect = false;
                    tagImg.raycastTarget = false;
                }
            }
        }

        /// <summary>副露牌宽（画布像素）：效果图里副露用 Min 档小牌，宽 41.8（牌面 50×60）。</summary>
        private const float MeldCardWidth = 41.8f;
        /// <summary>副露牌高：按 Min 档 50×60 的比例。</summary>
        private const float MeldCardHeight = MeldCardWidth * 1.2f;
        /// <summary>同一副露内上下两张的间距：露出约七成牌高，保证每张牌的大字都看得清。</summary>
        private const float MeldRowStep = 40.9f;
        /// <summary>多个副露之间的横向间距（效果图测量）。</summary>
        private const float MeldColumnStep = 47f;
        /// <summary>副露列底部金色圆箭头徽标：直径与距列底的高度（画布像素，效果图测量）。</summary>
        private const float MeldBadgeSize = 24.4f;
        private const float MeldBadgeLift = 13.5f;

        /// <summary>牌面角标配色：出牌/翻牌/副露类型/来源。</summary>
        private static readonly Color DiscardCornerColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        private static readonly Color FlipCornerColor = new Color32(0x6F, 0xD3, 0xFF, 0xFF);
        private static readonly Color MeldCornerColor = new Color32(0xFF, 0xD8, 0x6B, 0xFF);
        private static readonly Color SourceCornerColor = new Color32(0xFF, 0x8A, 0x4C, 0xFF);

        /// <summary>
        /// 渲染每个座位已亮出的副露：竖着摆，每个副露一列、列内自上而下叠牌，多列从左往右。
        /// 垅（暗四张）是「三张牌背 + 最上面一张牌面」，招/碰/吃全部亮牌面。
        /// </summary>
        private void RenderMelds(RoomState room, int onlyView = -1)
        {
            if (room == null || cardPrefab == null) return;
            if (onlyView < 0)
            {
                ClearCards(meldRoots);
            }
            else if (meldRoots != null && onlyView < meldRoots.Length && meldRoots[onlyView] != null)
            {
                ClearCards(new[] { meldRoots[onlyView] });
            }

            int selfSeat = FindSelfSeat(room);
            bool holdRoundEnd = HoldRoundEndVisuals(room);
            float sharedFit = holdRoundEnd ? ComputeCachedMeldFitAll() : ComputeMeldFitAll(room, selfSeat);

            // 进入牌桌/新一局后的第一帧记一次基线（这时通常还没有副露），
            // 之后的每一次副露都算新增，都会播特效；中途进桌则不会补播已有副露。
            // 只重画单个座位（onlyView）时不动基线，也不影响其他座位。
            if (_meldBaselinePending && onlyView < 0)
            {
                _meldBaselinePending = false;
                for (int view = 0; view < meldRoots.Length; view++)
                {
                    int count = 0;
                    if (holdRoundEnd)
                    {
                        var cached = view < _roundEndMeldCache.Length ? _roundEndMeldCache[view] : null;
                        count = cached != null ? cached.Count : 0;
                    }
                    else
                    {
                        var seat = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, meldRoots.Length) == view);
                        if (seat != null)
                        {
                            foreach (var meld in seat.Melds)
                                if (meld.Cards != null && meld.Cards.Count > 0) count++;
                        }
                    }
                    _meldShownCount[view] = count;
                }
            }

            for (int view = 0; view < meldRoots.Length; view++)
            {
                if (onlyView >= 0 && view != onlyView) continue;
                var root = meldRoots[view];
                if (root == null) continue;

                var columns = new List<MeldInfo>();
                int shown;
                if (holdRoundEnd)
                {
                    // 结算后到下一局开始前：用结束前缓存的副露继续显示，不因后续空快照消失。
                    var cached = view < _roundEndMeldCache.Length ? _roundEndMeldCache[view] : null;
                    if (cached != null) columns.AddRange(cached);
                    if (columns.Count == 0) continue;
                    _meldShownCount[view] = columns.Count;
                    shown = columns.Count;
                }
                else
                {
                    var seatInfo = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, meldRoots.Length) == view);
                    if (seatInfo == null || seatInfo.Melds.Count == 0) continue;

                    foreach (var meld in seatInfo.Melds)
                    {
                        if (meld.Cards != null && meld.Cards.Count > 0) columns.Add(meld);
                    }
                    if (columns.Count == 0) continue;

                    // 多出来的副露先播特效，播完再上桌
                    if (_meldShownCount[view] > columns.Count) _meldShownCount[view] = columns.Count;
                    shown = Mathf.Clamp(_meldShownCount[view], 0, columns.Count);
                    if (columns.Count > shown && !_meldRevealPending[view])
                        StartCoroutine(RevealMeldRoutine(room, view, shown, columns.Count));
                }

                // 靠屏幕右边的座位（副露区在画面右半）改成贴着副露区右下角从右往左排，避免排到屏幕右边被裁掉。
                bool fromRight = MeldFromRight(root);

                // 副露牌大小：三个座位统一用同一套大小（放不下时统一缩小），避免各座位大小不一。
                float prefabW = Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x);
                float fit = sharedFit;
                float meldScale = MeldCardWidth / prefabW * fit;
                var badgeSprite = GameArt.Load("Replay/ArrowHint");

                for (int column = 0; column < shown; column++)
                {
                    var meld = columns[column];
                    // 垅是暗四张：只亮最上面那张，其余盖牌背。
                    bool concealed = meld.Kind == (int)Api.MeldKind.MeldLong;
                    int rows = meld.Cards.Count;

                    for (int row = 0; row < rows; row++)
                    {
                        var clone = Instantiate(cardPrefab, root);
                        clone.name = $"Meld_{view}_{column}_{row}";

                        var rect = clone.Rect;
                        float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);

                        clone.SetFaceSize(CardView.FaceSize.Min);
                        clone.Bind(meld.Cards[row]);
                        DisableInteraction(clone);
                        // Min 档牌面比例和预制件默认（Mid）不同，按牌面比例改高度，图片不被拉伸。
                        rect.sizeDelta = new Vector2(prefabWidth, prefabWidth * clone.FaceAspect);

                        // 列底贴着副露区下沿、自下而上叠：row 0 在最上面，最后一张在列底。
                        float anchorX = fromRight ? 1f : 0f;
                        rect.anchorMin = new Vector2(anchorX, 0f);
                        rect.anchorMax = new Vector2(anchorX, 0f);
                        rect.pivot = new Vector2(anchorX, 0f);
                        float dir = fromRight ? -1f : 1f;
                        float offsetX = fromRight ? 8f : 0f; // 从右往左排时右边留一点边距，不贴屏幕边
                        rect.anchoredPosition = new Vector2(-offsetX + dir * (column * MeldColumnStep * fit), (rows - 1 - row) * MeldRowStep * fit);
                        rect.localScale = Vector3.one * meldScale;

                        if (concealed && row > 0) clone.SetFaceUp(false);

                        // 列底那张牌压一枚金色圆箭头徽标（效果图样式）：左半屏朝左、右半屏朝右。
                        if (row == rows - 1 && badgeSprite != null)
                        {
                            var badgeGo = new GameObject("MeldBadge", typeof(RectTransform), typeof(Image));
                            badgeGo.transform.SetParent(rect, false);
                            var badgeRect = (RectTransform)badgeGo.transform;
                            badgeRect.anchorMin = new Vector2(0.5f, 0f);
                            badgeRect.anchorMax = new Vector2(0.5f, 0f);
                            badgeRect.pivot = new Vector2(0.5f, 0.5f);
                            float inv = 1f / Mathf.Max(0.01f, meldScale);
                            badgeRect.sizeDelta = new Vector2(MeldBadgeSize * inv, MeldBadgeSize * inv);
                            badgeRect.anchoredPosition = new Vector2(0f, MeldBadgeLift * inv);
                            badgeRect.localScale = new Vector3(fromRight ? 1f : -1f, 1f, 1f);
                            var badgeImg = badgeGo.GetComponent<Image>();
                            badgeImg.sprite = badgeSprite;
                            badgeImg.color = Color.white;
                            badgeImg.preserveAspect = true;
                            badgeImg.raycastTarget = false;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 本局结束（phase == finished）时，把两位对手的手牌按自己的手牌布局正面摊开。
        /// 行牌中或换局后自动清空。
        /// </summary>
        private void RenderRevealedHands(RoomState room)
        {
            if (room == null)
            {
                HideRevealedHands();
                return;
            }

            // 换房间时清掉上一间房的公示手牌。
            if (_revealedHandCache.Count > 0 && room.RoomId != _revealedHandRoomId)
                ClearRevealedHands();

            // 结束态推送里才带所有玩家手牌；后续房间状态会重建 Seats 丢失手牌，
            // 因此在这里缓存下来，一直公示到下一局开始（OnGameStarted 清空）。
            if (room.Phase == "finished")
            {
                bool anyHand = false;
                foreach (var seat in room.Seats)
                {
                    if (seat.Hand.Count > 0) { anyHand = true; break; }
                }

                if (anyHand)
                {
                    _revealedHandCache.Clear();
                    foreach (var seat in room.Seats)
                    {
                        if (seat.Hand.Count > 0)
                            _revealedHandCache[seat.Seat] = new List<CardInfo>(seat.Hand);
                    }
                    _revealedTableCard = room.LastDiscard.Count > 0
                        ? new CardInfo { Id = -1, Rank = room.LastDiscard[room.LastDiscard.Count - 1].Rank, Suit = room.LastDiscard[room.LastDiscard.Count - 1].Suit, Wild = room.LastDiscard[room.LastDiscard.Count - 1].Wild }
                        : null;
                    _revealedWinnerSeat = FindRevealedWinner(room);
                    _revealedHandRoomId = room.RoomId;
                }
            }

            if (opponentHandViews == null) return;

            int selfSeat = FindSelfSeat(room);
            int viewCount = playAreaRoots != null ? playAreaRoots.Length : opponentHandViews.Length + 1;

            for (int i = 0; i < opponentHandViews.Length; i++)
            {
                var view = opponentHandViews[i];
                if (view == null) continue;

                int viewIndex = i + 1;
                var seatInfo = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, viewCount) == viewIndex);
                List<CardInfo> cached;
                if (seatInfo == null ||
                    !_revealedHandCache.TryGetValue(seatInfo.Seat, out cached) || cached.Count == 0)
                {
                    view.ShowRevealed(null);
                    continue;
                }

                // 服务端只给了牌面，列怎么摆由客户端按规则拆：胡牌者按最大胡数拆牌，并标出胡牌张。
                bool complete;
                int huShu;
                var columns = HandRevealLayout.Build(cached, seatInfo.Melds,
                    seatInfo.Seat == _revealedWinnerSeat ? _revealedTableCard : null, out complete, out huShu);
                view.ShowRevealed(columns);
            }

            if (handView != null) handView.SetWinCard(OwnWinCard(room));
        }

        /// <summary>自己胡牌时要在自己手牌里标红的胡牌张；不是自己胡牌或行牌中返回 null。</summary>
        private CardInfo OwnWinCard(RoomState room)
        {
            if (room == null || room.Phase != "finished" || _revealedTableCard == null || _revealedWinnerSeat < 0)
                return null;
            return FindSelfSeat(room) == _revealedWinnerSeat ? _revealedTableCard : null;
        }

        /// <summary>
        /// 本局胡牌者的座位，用于标出胡牌张。结算推送里带 winner_seat；
        /// 重连只补到结束态快照时没有结算推送，改用拆牌推断：
        /// 谁的手牌（并入桌面那张牌）能拆满 7 列且胡数够，谁就是胡牌者。
        /// </summary>
        private int FindRevealedWinner(RoomState room)
        {
            if (_resultNoWinner) return -1;
            if (_resultWinnerSeat >= 0) return _resultWinnerSeat;

            foreach (var seat in room.Seats)
            {
                if (seat.Hand.Count == 0) continue;
                bool complete;
                int huShu;
                HandRevealLayout.Build(seat.Hand, seat.Melds, _revealedTableCard, out complete, out huShu);
                if (complete && huShu >= HandRevealLayout.MinHuToWin) return seat.Seat;
            }
            return -1;
        }

        /// <summary>清空公示手牌缓存并隐藏摊牌手牌（新一局开始时调用）。</summary>
        private void ClearRevealedHands()
        {
            _revealedHandCache.Clear();
            _revealedHandRoomId = 0;
            _revealedTableCard = null;
            _revealedWinnerSeat = -1;
            _resultWinnerSeat = -1;
            _resultNoWinner = false;
            HideRevealedHands();
        }

        private void HideRevealedHands()
        {
            if (opponentHandViews == null) return;
            foreach (var view in opponentHandViews)
                if (view != null) view.ShowStatic(null);
        }

        /// <summary>
        /// 实时牌桌的桌面牌：动作队列把当前动作的牌摆在出牌位，下一家操作时清掉上一张；
        /// 结算后到下一局开始前保留最后一张蹚出牌。该座位出牌位为空且还有牌等着别人响应时（进桌/重连），
        /// 按快照把它补摆在原主人的出牌位。
        /// </summary>
        private void RenderTableCard(RoomState room)
        {
            if (lastDiscardText != null) lastDiscardText.text = string.Empty;
            EnsureTableSlots();

            if (room.State != 2 || room.Phase == "finished")
            {
                if (HoldRoundEndVisuals(room))
                {
                    // 结算后到下一局开始前：保留结算前停在桌面上的蹚出牌；若桌面没有牌则用最后出牌兜底。
                    if (!AnyTableSlotShown() && cardPrefab != null)
                    {
                        var lastCards = room.LastDiscard;
                        if (lastCards != null && lastCards.Count > 0)
                        {
                            var last = lastCards[lastCards.Count - 1];
                            int seat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
                            var slot = SlotForSeat(room, seat);
                            if (slot != null && !slot.Shown)
                            {
                                ShowTableColumn(room, seat, new List<CardInfo> { last }, room.LastCardIsDraw);
                                PresentTableBadge(slot, room.LastCardIsDraw ? "摸" : "打",
                                    room.LastCardIsDraw ? DrawBadgeColor : DiscardBadgeColor, false);
                            }
                        }
                    }
                    PlaceCountdown(-1);
                    return;
                }
                ClearTableCard();
                PlaceCountdown(-1);
                return;
            }

            var cards = room.LastDiscard;
            bool waiting = cards != null && cards.Count > 0 && (room.Phase == "claiming" || room.DrawAckRequired);
            if (waiting && cardPrefab != null)
            {
                var last = cards[cards.Count - 1];
                int seat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
                var slot = SlotForSeat(room, seat);
                if (slot != null && !slot.Shown)
                {
                    ShowTableColumn(room, seat, new List<CardInfo> { last }, room.LastCardIsDraw);
                    PresentTableBadge(slot, room.LastCardIsDraw ? "摸" : "打",
                        room.LastCardIsDraw ? DrawBadgeColor : DiscardBadgeColor, false);
                }
            }

            // 倒计时固定在正中，不随桌面牌移动。
            PlaceCountdown(-1);
        }

        private void RenderLastDiscard(RoomState room)
        {
            if (room == null) return;

            if (!ReplaySession.Active)
            {
                RenderTableCard(room);
                return;
            }

            if (cardPrefab == null || lastDiscardRoot == null) return;

            for (int i = lastDiscardRoot.childCount - 1; i >= 0; i--)
            {
                var child = lastDiscardRoot.GetChild(i);
                if (child.GetComponent<CardView>() != null) Destroy(child.gameObject);
            }

            var cards = room.LastDiscard;
            if (lastDiscardText != null)
            {
                if (cards == null || cards.Count == 0)
                {
                    lastDiscardText.text = string.Empty;
                }
                else
                {
                    // 谁、做了什么、什么牌：翻牌（摸出来的）与主动打出分开标注。
                    var player = room.Seats.Find(s => s.Seat == room.LastDiscardSeat);
                    string who = player != null ? player.Nickname : SeatName(room, room.LastDiscardSeat);
                    var last = cards[cards.Count - 1];
                    // 翻牌自动过入牌河后 last_card_is_draw 会变 false，这里按牌河角标再兜一次。
                    bool isFlip = room.LastCardIsDraw || RiverCardIsFlip(room, last);
                    string action = isFlip ? "翻牌" : "打出";
                    string face = CardText(last);
                    lastDiscardText.text = string.IsNullOrEmpty(who)
                        ? $"{action} {face}"
                        : $"{who} {action} {face}";
                }
            }
            if (cards == null || cards.Count == 0) return;

            const float spacing = MinCardWidth + 4f;
            float totalWidth = (cards.Count - 1) * spacing;
            float startX = -totalWidth * 0.5f;

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] == null) continue;
                var clone = Instantiate(cardPrefab, lastDiscardRoot);
                clone.name = $"LastDiscard_{i}";

                var rect = clone.Rect;
                float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);
                rect.sizeDelta = new Vector2(prefabWidth, prefabWidth * MinCardAspect);

                clone.SetFaceSize(CardView.FaceSize.Min);
                clone.Bind(cards[i]);
                DisableInteraction(clone);

                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(startX + i * spacing, 0f);
                rect.localScale = Vector3.one * (MinCardWidth / prefabWidth);
            }
        }

        // ============================== 翻牌摸牌动画 ==============================

        private RectTransform _deckRoot;

        /// <summary>牌堆节点（预制件里的 _trDeckRoot，只有空节点没有图），摸牌动画从它的位置起飞。</summary>
        private RectTransform DeckRoot
        {
            get
            {
                if (_deckRoot == null) _deckRoot = transform.Find("_trDeckRoot") as RectTransform;
                return _deckRoot;
            }
        }

        /// <summary>摸牌起飞点：优先牌堆节点，预制件里没有时取牌桌上方中间。</summary>
        private Vector3 DrawOrigin
        {
            get
            {
                var deck = DeckRoot;
                if (deck != null) return deck.position;
                var rect = transform as RectTransform;
                if (rect == null) return transform.position;
                float scale = Mathf.Abs(rect.lossyScale.y) > 0.0001f ? rect.lossyScale.y : 1f;
                return rect.position + rect.up * (390f * scale);
            }
        }

        /// <summary>last_discard 里的翻牌；没有时返回 null。</summary>
        private static CardInfo LastDiscardCard(RoomState room)
        {
            if (room == null || room.LastDiscard == null || room.LastDiscard.Count == 0) return null;
            return room.LastDiscard[room.LastDiscard.Count - 1];
        }


        /// <summary>牌河里同一张牌是否被标成了翻牌（系统自动过的翻牌）。</summary>
        private static bool RiverCardIsFlip(RoomState room, CardInfo card)
        {
            if (room == null || card == null) return false;
            if (room.TableCardFlips == null || room.TableCardFlips.Count == 0) return false;

            foreach (var pair in room.TableCardFlips)
            {
                if (!pair.Value) continue;
                var river = ChangPaiCard.GetById(pair.Key);
                if (river != null && river.Rank == card.Rank && river.Suit == card.Suit) return true;
            }
            return false;
        }

        /// <summary>翻牌落点：自己用自己的手牌区，其他人用对应座位的摊牌区。</summary>
        private Transform HandTargetOf(RoomState room, int seat)
        {
            if (room == null) return handView != null ? handView.transform : null;

            int view = SeatToViewIndex(seat, FindSelfSeat(room), seatViews != null && seatViews.Length > 0 ? seatViews.Length : 3);
            if (view == 0)
            {
                if (handView != null) return handView.transform;
                return null;
            }

            int index = view - 1;
            if (opponentHandViews != null && index >= 0 && index < opponentHandViews.Length && opponentHandViews[index] != null)
                return opponentHandViews[index].transform;
            return null;
        }

        /// <summary>手牌区里可见牌一带的位置（手牌区按底边对齐，取底边上方约 18% 高度）。</summary>
        private static Vector3 HandCardPoint(Transform handRoot)
        {
            var rect = handRoot as RectTransform;
            if (rect == null) return handRoot.position;
            return rect.TransformPoint(new Vector3(0f, rect.rect.height * 0.18f, 0f));
        }

        private static void ClearCards(RectTransform[] roots)
        {
            if (roots == null) return;
            for (int i = 0; i < roots.Length; i++)
            {
                var root = roots[i];
                if (root == null) continue;
                for (int j = root.childCount - 1; j >= 0; j--)
                {
                    var child = root.GetChild(j);
                    if (child.GetComponent<CardView>() == null) continue;
                    Destroy(child.gameObject);
                }
            }
        }

        private static void DisableInteraction(CardView view)
        {
            var group = view.GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        private static string CardText(CardInfo card)
        {
            return ChangPaiCard.TryFrom(card, out var model) ? model.Text : "?";
        }

        // ============================== 推荐 ==============================

        /// <summary>手牌中高亮服务端推荐打出的牌。</summary>
        private void ApplyRecommendation(RoomState room)
        {
            if (handView == null) return;

            var rec = room != null ? room.Recommendation : null;
            if (rec != null && rec.Action == "discard" && rec.Card != null)
                handView.SetRecommendedCards(new[] { rec.Card });
            else
                handView.SetRecommendedCards(null);
        }

        private static string RecommendationLabel(RecommendationInfo rec)
        {
            switch (rec.Action)
            {
                case "discard": return rec.Card != null ? "打 " + CardText(rec.Card) : "打牌";
                case "self_draw_win": return "自摸";
                case "declare_quad": return rec.Card != null ? "招/拢 " + CardText(rec.Card) : "招/拢";
                case "claim_hu": return "胡";
                case "claim_zhao": return "招";
                case "claim_peng": return "碰";
                case "claim_chi": return "吃";
                case "pass": return "过";
                case "declare_bao": return "爆牌";
                default: return rec.Action;
            }
        }

        private static bool IsRecommendedChi(RoomState room, ChiOptionInfo option)
        {
            var rec = room != null ? room.Recommendation : null;
            if (rec == null || rec.Action != "claim_chi" || option == null) return false;

            return SameFaceSet(new[] { option.First, option.Second }, rec.Cards);
        }

        private static bool IsRecommendedCompare(RoomState room, IList<CardInfo> compare)
        {
            var rec = room != null ? room.Recommendation : null;
            if (rec == null || rec.Action != "claim_chi" || rec.CompareCards.Count == 0) return false;

            return SameFaceSet(compare, rec.CompareCards);
        }

        private static bool SameFace(CardInfo a, CardInfo b)
        {
            return a != null && b != null && a.Rank == b.Rank && a.Suit == b.Suit;
        }

        private static bool SameFaceSet(IList<CardInfo> a, IList<CardInfo> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;

            var used = new bool[b.Count];
            foreach (var card in a)
            {
                bool found = false;
                for (int i = 0; i < b.Count; i++)
                {
                    if (used[i] || !SameFace(card, b[i])) continue;
                    used[i] = true;
                    found = true;
                    break;
                }
                if (!found) return false;
            }
            return true;
        }

        private void RefreshProfileText(RoomState room)
        {
            var info = PlayerData.Info;
            int selfSeat = FindSelfSeat(room);
            var seat = room.Seats.Find(s => s.Seat == selfSeat);

            if (myScoreText != null)
                myScoreText.text = seat != null ? $"累计 {seat.Score:+#;-#;0}" : "累计 0";
            if (myHandCountText != null)
                myHandCountText.text = $"手牌 {(seat != null && seat.CardCount > 0 ? seat.CardCount : room.MyCards.Count)} 张";
        }

        // ============================== 准备 ==============================

        /// <summary>准备按钮来自牌桌预制件的 _btnReady，这里只做绑定与位置调整。</summary>
        private void EnsureReadyButton()
        {
            if (readyButton == null) readyButton = this.FindComponent<Button>("_btnReady");
            if (readyButton == null)
            {
                Debug.LogError("[Table] 牌桌预制件缺少 _btnReady 节点");
                return;
            }

            var rect = readyButton.transform as RectTransform;
            if (rect != null)
            {
                // 排到 UI 弹窗层之前，避免准备按钮盖在规则/退出等弹窗上面
                PlaceBeforeUiLayer(rect);
                rect.anchoredPosition = new Vector2(0f, PrepButtonY());
            }

            GameArt.Apply(readyButton.GetComponent<Image>(), "Opening/ReadyButton");
            _readyButtonText = readyButton.GetComponentInChildren<Text>(true);
            if (_readyButtonText != null)
            {
                _readyButtonText.text = "准备";
                _readyButtonText.fontSize = 38;
                _readyButtonText.fontStyle = FontStyle.Bold;
                _readyButtonText.color = new Color32(0x7A, 0x2E, 0x18, 0xFF);
            }

            readyButton.gameObject.SetActive(false);
        }

        private void RefreshReadyButton(RoomState room)
        {
            if (readyButton == null) return;

            // 等待开局 / 局间等待准备时显示；行牌中隐藏
            bool show = room != null && (room.State == 1 || room.State == 3);
            readyButton.gameObject.SetActive(show);
            if (!show) return;

            bool ready = IsSelfReady(room);
            readyButton.interactable = !ready;
            if (_readyButtonText != null) _readyButtonText.text = ready ? "已准备" : "准备";
        }

        private static bool IsSelfReady(RoomState room)
        {
            long myId = PlayerData.Info != null ? PlayerData.Info.PlayerId : 0;

            SeatInfo seat = myId != 0 ? room.Seats.Find(s => s.PlayerId == myId) : null;
            if (seat == null) seat = room.Seats.Find(s => s.Seat == 0);
            return seat != null && seat.Ready;
        }

        // ============================== 邀请 ==============================

        /// <summary>仅在房间等待开局且从未开过局时，与准备按钮并排显示。</summary>
        private void RefreshInviteButton(RoomState room)
        {
            if (inviteButton == null) return;
            inviteButton.gameObject.SetActive(room != null && room.State == 1 && !_everStarted);
        }

        private void OnInviteClicked()
        {
            var room = TableManager.Room;
            if (room == null || room.RoomId <= 0)
            {
                AppBootstrap.ShowToast("房间信息未同步");
                return;
            }
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }

            string rules = string.IsNullOrEmpty(room.RulesText)
                ? $"底分{room.BaseScore} · {room.TotalRounds}局"
                : room.RulesText;
            string title = $"长牌 · 房间{room.RoomId} · {rules}";
            string query = "room=" + room.RoomId;
            // 带上分享人 user_id，进房时用于识别邀请来源并展示邀请人。
            query += "&inviter=" + PlayerData.PlayerId.ToString(CultureInfo.InvariantCulture);

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            WX.ShareAppMessage(new ShareAppMessageOption
            {
                title = title,
                query = query,
            });
#else
            AppBootstrap.ShowToast($"邀请：{title}（仅微信小游戏可分享）");
#endif
        }

        // ============================== 换桌 ==============================

        /// <summary>仅匹配房在等待/局间准备阶段显示；创建房、训练房不显示。已准备时不可点击。</summary>
        private void RefreshChangeTableButton(RoomState room)
        {
            if (changeTableButton == null) return;

            bool show = room != null && room.Matchmaking && (room.State == 1 || room.State == 3);
            changeTableButton.gameObject.SetActive(show);
            if (!show) return;

            changeTableButton.interactable = !IsSelfReady(room);
        }

        private void OnChangeTableClicked()
        {
            CloseSidebar();
            var room = TableManager.Room;
            if (room == null) return;
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            if (IsSelfReady(room))
            {
                AppBootstrap.ShowToast("已准备，无法换桌");
                return;
            }

            if (changeTableButton != null) changeTableButton.interactable = false;
            AppBootstrap.ShowToast("正在换桌…");
            TableReq.ChangeTable(OnActionFailed);
        }

        /// <summary>底部准备按钮的中心 y：距画布底边约 422 画布单位（效果图位置）。</summary>
        private float PrepButtonY()
        {
            var rootRect = transform as RectTransform;
            float halfHeight = rootRect != null && rootRect.rect.height > 0f ? rootRect.rect.height * 0.5f : 1059.5f;
            return -(halfHeight - 428.8f);
        }

        /// <summary>邀请/准备/换桌同一条居中摆放；3 个时统一缩小。</summary>
        private void LayoutPrepButtons()
        {
            var buttons = new List<Button>(3);
            if (inviteButton != null && inviteButton.gameObject.activeSelf) buttons.Add(inviteButton);
            if (readyButton != null && readyButton.gameObject.activeSelf) buttons.Add(readyButton);
            if (changeTableButton != null && changeTableButton.gameObject.activeSelf) buttons.Add(changeTableButton);

            int count = buttons.Count;
            if (count == 0) return;

            // 效果图底部按钮：中心距底约 422 画布单位（按当前画布高度换算，横竖屏通用）。
            float buttonY = PrepButtonY();

            float width, height, gap;
            if (count == 1)
            {
                width = 276.6f;
                height = 94.8f;
                gap = 0f;
            }
            else if (count == 2)
            {
                width = 276.6f;
                height = 94.8f;
                gap = 40f;
            }
            else if (count == 3)
            {
                width = 240f;
                height = 86f;
                gap = 18f;
            }
            else
            {
                width = 210f;
                height = 80f;
                gap = 12f;
            }

            float step = width + gap;
            for (int i = 0; i < count; i++)
            {
                var rect = (RectTransform)buttons[i].transform;
                rect.sizeDelta = new Vector2(width, height);
                rect.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * step, buttonY);
            }
        }

        // ============================== 位置相近 ==============================

        /// <summary>
        /// 对齐 H5：自己卷入冲突且未确认时弹出锁定弹窗；点「确认继续」后保留等待态，
        /// 服务端确认（或冲突解除）后自动关闭；8 秒未生效则关闭并提示重试。
        /// </summary>
        private void RefreshLocationConfirm(RoomState room)
        {
            if (room == null) return;

            string selfId = SelfUserId(room);
            // 只有自己卷入了位置相近冲突才需要确认；其他玩家之间的冲突不打扰本端。
            bool involved = string.IsNullOrEmpty(selfId)
                ? room.LocationConflicts.Count > 0
                : IsUserInConflict(room, selfId);
            bool need = involved && room.LocationConfirmPending > 0 && !IsSelfLocationConfirmed(room);

            if (!need)
            {
                _locationConfirmSent = false;
                CloseLocationPanel();
                return;
            }

            // 已提交确认：等待服务端广播，超时由 TickLocationConfirm 处理。
            if (_locationConfirmSent) return;
            if (_locationPanel != null && _locationPanel.IsOpen) return;
            if (uiManager == null) return;

            var args = new LocationConfirmPanel.Args
            {
                Warning = BuildLocationWarning(room),
                OnConfirm = OnLocationConfirmClicked,
                OnLeave = () =>
                {
                    TableReq.LeaveRoom(room.RoomId.ToString());
                    PlayerData.PendingRoom = null;
                    SceneFlow.LoadLobby();
                },
            };

            _locationPanel = uiManager.Show<LocationConfirmPanel>(args);
        }

        private void OnLocationConfirmClicked()
        {
            TableReq.ConfirmLocation(error =>
            {
                _locationConfirmSent = false;
                OnActionFailed(error);
                if (_locationPanel != null && _locationPanel.IsOpen) _locationPanel.ResetToConfirm();
            });

            // 未连接时上面的失败回调会恢复按钮，不进入等待态。
            if (!GameNet.IsConnected) return;

            _locationConfirmSent = true;
            _locationConfirmSentAt = Time.unscaledTime;
            if (_locationPanel != null && _locationPanel.IsOpen) _locationPanel.ShowSubmitted();
        }

        /// <summary>提交确认后 8 秒仍未生效（丢包/断线）时关闭弹窗并提示重试，避免永久锁死。</summary>
        private void TickLocationConfirm()
        {
            if (!_locationConfirmSent) return;
            if (Time.unscaledTime - _locationConfirmSentAt < 8f) return;

            _locationConfirmSent = false;
            CloseLocationPanel();
            AppBootstrap.ShowToast("位置确认未生效，请重试");

            var room = TableManager.Room;
            if (room != null) RefreshLocationConfirm(room);
        }

        private void CloseLocationPanel()
        {
            if (_locationPanel != null && _locationPanel.IsOpen) _locationPanel.Close();
            _locationPanel = null;
        }

        /// <summary>服务端 user_id（字符串）；座位模型里保存的就是原始 id。</summary>
        private static string SelfUserId(RoomState room)
        {
            int selfSeat = FindSelfSeat(room);
            var seat = room.Seats.Find(s => s.Seat == selfSeat);
            return seat != null ? seat.UserId : string.Empty;
        }

        private static bool IsUserInConflict(RoomState room, string userId)
        {
            foreach (var pair in room.LocationConflicts)
            {
                if (pair.UserIdA == userId || pair.UserIdB == userId) return true;
            }
            return false;
        }

        private static bool IsSelfLocationConfirmed(RoomState room)
        {
            var seat = room.Seats.Find(s => s.Seat == FindSelfSeat(room));
            return seat != null && seat.LocationConfirmed;
        }

        /// <summary>按 H5 列出所有卷入冲突的玩家，显示坐标及与自己大致的距离。</summary>
        private static string BuildLocationWarning(RoomState room)
        {
            string myUserId = SelfUserId(room);
            var myLocation = FindLocation(room, myUserId);

            var involvedIds = new List<string>();
            foreach (var pair in room.LocationConflicts)
            {
                if (!string.IsNullOrEmpty(pair.UserIdA) && !involvedIds.Contains(pair.UserIdA))
                    involvedIds.Add(pair.UserIdA);
                if (!string.IsNullOrEmpty(pair.UserIdB) && !involvedIds.Contains(pair.UserIdB))
                    involvedIds.Add(pair.UserIdB);
            }

            var seats = new List<SeatInfo>();
            foreach (var id in involvedIds)
            {
                var seat = room.Seats.Find(s => s.UserId == id);
                if (seat != null) seats.Add(seat);
            }
            seats.Sort((a, b) => a.Seat.CompareTo(b.Seat));

            var lines = new List<string>();
            foreach (var seat in seats)
            {
                var location = FindLocation(room, seat.UserId);
                string detail;
                if (location == null)
                {
                    detail = "位置未知";
                }
                else if (seat.UserId == myUserId)
                {
                    detail = "我的位置：" + FormatCoord(location);
                }
                else if (myLocation != null)
                {
                    double meters = LocationService.DistanceMeters(
                        myLocation.Latitude, myLocation.Longitude,
                        location.Latitude, location.Longitude);
                    detail = FormatCoord(location) + "（距您约 " + LocationService.FormatDistance(meters) + "）";
                }
                else
                {
                    detail = FormatCoord(location);
                }

                string name = string.IsNullOrEmpty(seat.Nickname) ? "玩家" : seat.Nickname;
                lines.Add("· " + name + "\n    " + detail);
            }

            if (lines.Count == 0) lines.Add("· 检测到同房间玩家位置相近");

            return "检测到以下玩家位置相近，请确认后继续本局：\n\n" + string.Join("\n", lines);
        }

        /// <summary>优先取服务端下发的全量坐标（locations），兼容只下发冲突坐标的旧字段。</summary>
        private static PlayerLocationInfo FindLocation(RoomState room, string userId)
        {
            if (string.IsNullOrEmpty(userId)) return null;

            var location = room.Locations.Find(l => l.UserId == userId);
            if (location != null) return location;

            location = room.ConflictLocations.Find(l => l.UserId == userId);
            if (location != null) return location;

            var seat = room.Seats.Find(s => s.UserId == userId);
            if (seat != null && LocationService.IsValid(seat.Latitude, seat.Longitude))
            {
                return new PlayerLocationInfo
                {
                    UserId = seat.UserId,
                    Latitude = seat.Latitude,
                    Longitude = seat.Longitude,
                };
            }
            return null;
        }

        /// <summary>坐标文本与 H5 一致：保留三位小数。</summary>
        private static string FormatCoord(PlayerLocationInfo location)
        {
            return location.Latitude.ToString("0.000", CultureInfo.InvariantCulture)
                   + ", " + location.Longitude.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private void OnLocationConflict(Api.LocationConflictEvent push)
        {
            // 与 H5 一致：全房提示哪些玩家位置相近，需要确认后才能开局。
            if (push != null && push.Nicknames.Count > 0)
            {
                AppBootstrap.ShowToast("检测到 " + string.Join("、", push.Nicknames) + " 位置相近，需确认后才能开局");
            }
            if (TableManager.Room != null) RenderRoom(TableManager.Room);
        }

        // ============================== 语音 ==============================

        private void OnVoiceClicked()
        {
            if (uiManager == null) return;
            uiManager.Show<VoicePanel>();
        }
        /// <summary>横竖屏各用一套预制件：先切换画布参考分辨率，再静默替换成对应朝向的界面。</summary>
        private void OnSwitchClicked()
        {
            // 不能再用屏幕宽高判断：小游戏切换后 Unity 侧宽高不一定立即更新，会导致只能切一次。
            bool toLandscape = !ScreenOrientationSwitch.IsLandscape;
            if (!SceneFlow.HasTableLayout(toLandscape))
            {
                Debug.LogWarning($"[Table] 未配置{(toLandscape ? "横屏" : "竖屏")}牌桌预制件");
                return;
            }

            ScreenOrientationSwitch.Set(toLandscape, err =>
            {
                // 平台拒绝切换：退回原界面，保证界面和屏幕方向一致。
                SceneFlow.SwapTableLayout(!toLandscape);
                Debug.LogWarning("[Table] 切换横竖屏失败: " + err);
            });

            if (!SceneFlow.SwapTableLayout(toLandscape))
            {
                ScreenOrientationSwitch.Set(!toLandscape);
                Debug.LogWarning($"[Table] 切换{(toLandscape ? "横屏" : "竖屏")}界面失败");
                return;
            }

            Debug.Log($"[Table] 已切换为{(toLandscape ? "横屏（2040×1080）" : "竖屏（1080×1920）")}");
        }
        

        private void OnVoiceReceived(Api.VoiceEvent push)
        {
            Debug.Log($"[Table] 收到语音 seat={push.Seat} nickname={push.Nickname} voiceId={push.VoiceId} " +
                      $"voiceKey={push.VoiceKey} duration={push.DurationMs} url={push.Url}");

            string who = push.Nickname;
            if (string.IsNullOrEmpty(who))
            {
                var speaker = TableManager.Room != null
                    ? TableManager.Room.Seats.Find(s => s.Seat == push.Seat)
                    : null;
                who = speaker != null ? speaker.Nickname : "玩家";
            }

            // 录音语音：播放服务端签名地址，字幕只显示发送者与时长。
            if (!string.IsNullOrEmpty(push.VoiceKey))
            {
                // 同一条语音在重连重放时可能重复下发，短时间内只播一次。
                if (push.VoiceKey == _lastVoiceKey && Time.unscaledTime - _lastVoiceAt < 3f)
                    return;
                _lastVoiceKey = push.VoiceKey;
                _lastVoiceAt = Time.unscaledTime;

                string url = ResolveVoiceUrl(push.Url);
                Debug.Log($"[Table] 播放录音语音 url={url}");
                VoiceAudio.PlayUrl(url);
                float seconds = Mathf.Max(0.1f, push.DurationMs / 1000f);
                AppBootstrap.ShowToast($"{who}：语音 {seconds:0.#} 秒");
                return;
            }

            VoiceAudio.Play(push.VoiceId);
            // 服务端下发的 text 为准，缺失时回退本地预设，保证字幕一致。
            string text = !string.IsNullOrEmpty(push.Text)
                ? push.Text
                : push.VoiceId >= 1 && push.VoiceId <= VoicePanel.Presets.Length
                    ? VoicePanel.Presets[push.VoiceId - 1]
                    : "（快捷语音）";
            AppBootstrap.ShowToast($"{who}：{text}");
        }

        private void OnVoiceRevoked(Api.VoiceRevokedEvent push)
        {
            if (push == null) return;
            Debug.Log($"[Table] 语音已撤回 key={push.VoiceKey} reason={push.Reason}");
            AppBootstrap.ShowToast("一条语音已被撤回");
        }

        /// <summary>
        /// 服务端可能按自己的配置下发 127.0.0.1/localhost 的播放地址，
        /// 真机上这个地址指向手机自身。这里在保留签名和路径的前提下生成候选地址，
        /// 由 WXAUDIO_Play 按顺序尝试，避免依赖服务端配置。
        /// 多个地址用 '|' 分隔。
        /// </summary>
        private static string ResolveVoiceUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;

            string serverUrl = NetworkManager.Exists ? NetworkManager.Instance.ServerUrl : null;
            if (string.IsNullOrEmpty(serverUrl)) return url;

            if (!Uri.TryCreate(url, UriKind.Absolute, out var voiceUri)) return url;
            // 已经是可达地址（正式环境配置了公网域名）时直接用。
            if (!voiceUri.IsLoopback) return url;
            if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var apiUri)) return url;

            var candidates = new List<string>();
            void Add(UriBuilder builder)
            {
                string candidate = builder.Uri.ToString();
                if (!candidates.Contains(candidate)) candidates.Add(candidate);
            }

            // 1) 换成客户端实际连接的服务器（host + port，通常带端口映射/代理）。
            Add(new UriBuilder(voiceUri) { Scheme = apiUri.Scheme, Host = apiUri.Host, Port = apiUri.Port });
            // 2) 只换 host，保留服务端原始端口（服务端默认 :8080）。
            Add(new UriBuilder(voiceUri) { Scheme = apiUri.Scheme, Host = apiUri.Host });
            // 3) 原始地址兜底（PC 编辑器/本机调试可用）。
            Add(new UriBuilder(voiceUri));

            return string.Join("|", candidates);
        }

        // ============================== 按住说话 ==============================

        /// <summary>按住说话按钮来自预制件，这里只绑定按下/松开/上滑取消事件。</summary>
        private void BindHoldTalkButton()
        {
            if (holdTalkButton == null) return;

            var hold = holdTalkButton.GetComponent<HoldToTalkButton>();
            if (hold == null)
            {
                Debug.LogWarning("[Table] 预制件的语音按钮缺少 HoldToTalkButton 组件");
                return;
            }

            hold.Pressed -= OnHoldTalkPressed;
            hold.Released -= OnHoldTalkReleased;
            hold.CancelChanged -= OnHoldTalkCancelChanged;
            hold.Pressed += OnHoldTalkPressed;
            hold.Released += OnHoldTalkReleased;
            hold.CancelChanged += OnHoldTalkCancelChanged;
        }

        /// <summary>原快捷语音按钮改为「聊天」，新按钮「语音」负责按住说话。</summary>
        private void RenameVoiceButtonToChat()
        {
            if (voiceButton == null) return;
            var label = voiceButton.GetComponentInChildren<Text>();
            if (label != null) label.text = "聊天";
        }

        private void OnHoldTalkPressed()
        {
            if (_holdingTalk) return;

            if (!VoiceRecorder.IsSupported)
            {
                AppBootstrap.ShowToast("请在微信小游戏中体验语音");
                return;
            }

            _holdingTalk = true;
            _talkStarted = false;
            VoiceRecorder.Start(
                () =>
                {
                    _talkStarted = true;
                    if (!_holdingTalk)
                    {
                        VoiceRecorder.Cancel();
                        return;
                    }
                    if (_voiceHud != null) _voiceHud.Show();
                },
                OnHoldTalkDone,
                error =>
                {
                    _holdingTalk = false;
                    _talkStarted = false;
                    if (_voiceHud != null) _voiceHud.Hide();
                    AppBootstrap.ShowToast(error);
                });
        }

        private void OnHoldTalkDone(VoiceClip clip)
        {
            // 录音到达 60 秒上限会自动结束，这里统一恢复到未按住状态。
            _holdingTalk = false;
            _talkStarted = false;
            if (_voiceHud != null) _voiceHud.Hide();

            if (clip == null) return;
            if (_voiceUploading)
            {
                AppBootstrap.ShowToast("上一条语音还在发送中");
                return;
            }

            var room = TableManager.Room;
            if (room == null || room.RoomId <= 0 || !GameNet.IsConnected || !NetworkManager.Exists)
            {
                AppBootstrap.ShowToast("语音发送失败：未连接服务器");
                return;
            }

            byte[] audio = VoiceRecorder.ReadClipBytes(clip);
            if (audio == null || audio.Length == 0)
            {
                AppBootstrap.ShowToast("读取录音失败，请重试");
                return;
            }

            _voiceUploading = true;
            AppBootstrap.ShowToast("语音发送中…");
            NetworkManager.Instance.UploadVoice(audio, clip.DurationMs, room.RoomId.ToString(), "audio/mpeg",
                response =>
                {
                    _voiceUploading = false;
                    int duration = response.DurationMs > 0 ? response.DurationMs : clip.DurationMs;
                    TableReq.SendVoiceKey(response.VoiceKey, duration, OnActionFailed);
                    AppBootstrap.ShowToast($"语音已发送（{duration / 1000f:0.0} 秒）");
                },
                error =>
                {
                    _voiceUploading = false;
                    Debug.LogWarning($"[Voice] 录音上传失败: {error}");
                    AppBootstrap.ShowToast(error);
                });
        }

        private void OnHoldTalkCancelChanged(bool cancelled)
        {
            if (!_talkStarted || _voiceHud == null) return;
            _voiceHud.SetCancelled(cancelled);
        }

        private void OnHoldTalkReleased(bool cancelled)
        {
            if (!_holdingTalk) return;

            _holdingTalk = false;
            if (_voiceHud != null) _voiceHud.Hide();

            if (!_talkStarted)
            {
                // 权限弹窗/录音尚未启动时松手：直接放弃，避免残留在录音状态。
                VoiceRecorder.Cancel();
                if (!cancelled) AppBootstrap.ShowToast("说话时间太短");
                return;
            }

            if (cancelled)
            {
                _talkStarted = false;
                VoiceRecorder.Cancel();
                AppBootstrap.ShowToast("已取消发送");
                return;
            }

            VoiceRecorder.Stop();
        }

        private void UpdateVoiceHud()
        {
            if (_voiceHud == null || !_voiceHud.Visible) return;
            _voiceHud.SetSeconds(VoiceRecorder.ElapsedSeconds);
        }

        // ============================== 结算 ==============================

        private void OnGameResultReceived(Api.GameResult result)
        {
            if (result == null) return;

            // 同一局的同一条结算可能被重复推送（断线快照等），按「牌局 roundId + resultSeq」去重。
            // 不能只比较 resultSeq：新的一场 resultSeq 会从 1 重新计数，会被误判成重复而不再弹结算。
            bool duplicated = !string.IsNullOrEmpty(result.RoundId)
                ? result.ResultSeq == _lastResultSeq && string.Equals(result.RoundId, _lastResultRoundId)
                : result.ResultSeq == _lastResultSeq && result.Round == _lastResultRound;
            if (duplicated) return;

            _lastResultSeq = result.ResultSeq;
            _lastResultRoundId = result.RoundId ?? string.Empty;
            _lastResultRound = result.Round;

            Debug.Log($"[Table] 收到结算：reason={result.Reason} round={result.Round} final={result.FinalRound} " +
                      $"bao={result.BaoType} special={result.Special} patterns={string.Join(",", result.Patterns)}");

            // 结算同样进入动作队列：前面排队的飞牌/吃碰语音播完后，才处理结算弹窗和结算音效。
            EnqueueCommand(new GameResultCommand
            {
                Result = result,
                Room = SnapshotRoom(TableManager.Room),
            });
        }

        /// <summary>真正展示结算：由动作队列按顺序执行，确保结算界面不会盖住尚未播完的牌局动作。</summary>
        private void PresentGameResult(Api.GameResult result, RoomState room)
        {
            if (result == null) return;

            // 结束态快照可能先于结算推送应用：记下胡牌者，摊牌重新摆一次以标出胡牌张。
            bool resultChanged = result.Reason == "hu"
                ? _resultNoWinner || _resultWinnerSeat != result.WinnerSeat
                : !_resultNoWinner;
            _resultNoWinner = result.Reason != "hu";
            _resultWinnerSeat = result.Reason == "hu" ? result.WinnerSeat : -1;
            if (resultChanged && _revealedHandCache.Count > 0 && room != null &&
                room.Phase == "finished")
                RenderRevealedHands(room);

            PlayResultAudio(result, room);

            if (uiManager == null) return;

            // 本局已结束（standard 胡牌/黄庄）才显示「准备下一局」；血战中间胡继续行牌。
            bool roundEnd = result.FinalRound ||
                            (room != null && (room.State == 1 || room.State == 3 || room.Phase == "finished"));

            // 上次结算还没关就来了新结算时，先关掉旧面板，保证按新结果重新渲染。
            if (uiManager.IsOpen<GameResultPanel>()) uiManager.Hide<GameResultPanel>();

            uiManager.Show<GameResultPanel>(new GameResultPanel.Args
            {
                Result = result,
                CanReadyNext = roundEnd && !result.FinalRound,
                OnReadyNext = OnReadyClicked,
            });
        }

        /// <summary>本局结算音效：胡牌/自摸，再按自己的得失分播放胜利/失败结算音。</summary>
        private void PlayResultAudio(Api.GameResult result, RoomState room)
        {
            if (result == null) return;

            if (result.Reason == "hu")
            {
                if (string.Equals(result.WinType, "self_draw", StringComparison.Ordinal))
                {
                    GameAudio.PlayZimo();
                    PlaySeatEffect(room, result.WinnerSeat, "EffectText/EffectHu");
                }
                else
                {
                    GameAudio.PlayHu();
                    PlaySeatEffect(room, result.WinnerSeat, "EffectText/EffectHu");
                }
            }
            else if (result.Reason == "draw")
            {
                GameAudio.PlayHuangZhuang();
            }

            // 爆牌：胡牌语音之后补一句「爆」+ 爆炸声。
            if (!string.IsNullOrEmpty(result.BaoType)) GameAudio.PlayBao(0.6f);

            int selfSeat = room != null ? FindSelfSeat(room) : 0;
            int delta = selfSeat >= 0 && selfSeat < result.Deltas.Count ? result.Deltas[selfSeat] : 0;
            // 延后一点播放，避免和胡牌/自摸音效完全重叠。
            if (delta > 0) GameAudio.PlayWin(0.4f);
            else if (delta < 0) GameAudio.PlayLose(0.4f);

            // 整场结束：在结算音之后补一个收尾音。
            if (result.FinalRound) GameAudio.PlayGameOver(1.4f);
        }

        /// <summary>任意弹窗关闭：若有挂起的场结算且已无弹窗，再展示出来。</summary>
        private void OnPanelClosed(UIPanel panel)
        {
            if (panel is KickVotePanel && ReferenceEquals(panel, _kickVotePanel))
            {
                _kickVotePanel = null;
                _kickVoteGraceUntil = 0f;
            }

            TryFlushPendingSession();
        }

        /// <summary>动作队列走完且没有其他弹窗时，再展示挂起的场结算。</summary>
        private void TryFlushPendingSession()
        {
            if (_pendingSession == null || uiManager == null) return;
            if (_actionRunning || _actionQueue.Count > 0) return;
            if (uiManager.OpenCount > 0) return;

            var pending = _pendingSession;
            _pendingSession = null;
            ShowSessionResult(pending);
        }

        /// <summary>收到场结算：非中断场自动弹窗；已有弹窗或牌局动作队列未播完时排队，结束后再弹（与 H5 一致）。</summary>
        private void OnSessionResultReceived(Api.SessionResult result)
        {
            if (result == null) return;
            // 中途终止的场由随后的房间关闭流程统一展示，避免重复弹窗。
            if (result.Aborted) return;
            if (uiManager == null) return;

            if (uiManager.OpenCount > 0 || _actionRunning || _actionQueue.Count > 0)
            {
                _pendingSession = result;
                return;
            }
            ShowSessionResult(result);
        }

        private void ShowSessionResult(Api.SessionResult result)
        {
            if (result == null || uiManager == null) return;
            if (uiManager.IsOpen<SessionResultPanel>()) uiManager.Hide<SessionResultPanel>();
            var panel = uiManager.Show<SessionResultPanel>(result);
            if (panel != null) panel.OnPlayAgain = OnReadyClicked;
        }

        private void OnReadyClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }

            if (readyButton != null) readyButton.interactable = false;
            if (_readyButtonText != null) _readyButtonText.text = "已准备";
            TableReq.Ready(true, OnActionFailed);
        }

        /// <summary>进入牌桌后同步一次房间信息；玩家列表由随后的 RoomState 推送刷新。</summary>
        private void RequestRoomSync(RoomState room)
        {
            if (room == null || room.RoomId <= 0 || !GameNet.IsConnected) return;
            if (room.State == 2) return; // 行牌中由服务端推送恢复，不重复加入
            LobbyReq.JoinRoom(room.RoomId.ToString());
        }

        // ============================== 交互 ==============================

        private void OnSortClicked()
        {
            if (handView == null) return;

            string message = handView.ArrangeNext();
            AppBootstrap.ShowToast(string.IsNullOrEmpty(message) ? "已理牌" : message);
        }

        /// <summary>手牌拖到出牌区松手后出牌。</summary>
        private void OnCardDraggedToPlay(List<CardInfo> cards)
        {
            if (cards == null || cards.Count == 0) return;

            var room = TableManager.Room;
            if (room != null && room.Declaring)
            {
                ShowInvalidOperation("请先完成爆牌声明");
                if (handView != null) handView.ApplyCards(room.MyCards);
                return;
            }
            if (!CanSelfDiscard(room))
            {
                ShowInvalidOperation("当前不是你的出牌回合");
                if (handView != null && room != null) handView.ApplyCards(room.MyCards);
                return;
            }

            var ids = new List<int>(cards.Count);
            foreach (var c in cards) if (c != null) ids.Add(c.Id);
            // HandView 拖拽出牌时已经把牌从手牌里取走并飞向出牌区。
            PlayCards(ids, true);
        }

        private void PlayCards(IList<int> ids, bool handAlreadyRemoved = false)
        {
            if (ids == null || ids.Count == 0) return;

            var room = TableManager.Room;
            if (!GameNet.IsConnected || room == null)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }

            HideRecommendPresentation();
            PresentSelfDiscard(room, ids, handAlreadyRemoved);
            TableReq.PlayCards(room, ids, OnActionFailed);
            HideActionBarUntilNextState();
        }

        /// <summary>
        /// 自己出牌时先在本地把牌摆进牌河并播报牌语音：服务端「有碰必碰」会在同一次结算里
        /// 直接把舍牌取走并推送碰牌结果，不预演的话玩家看不到「出牌 → 被碰走」的过程。
        /// 出牌同样进入动作消息队列，排完「飞到牌河 + 报牌停留」才处理后续被碰/吃/招的快照。
        /// </summary>
        private void PresentSelfDiscard(RoomState room, IList<int> ids, bool handAlreadyRemoved)
        {
            if (room == null || cardPrefab == null) return;
            if (ids == null || ids.Count == 0) return;

            var command = new SelfDiscardCommand
            {
                Room = SnapshotRoom(room),
                HandAlreadyRemoved = handAlreadyRemoved,
            };
            // 一次拖多张出牌时按拖出的顺序全部记下，桌面牌会叠成一列。
            for (int i = 0; i < ids.Count; i++)
            {
                var card = room.MyCards.Find(c => c.Id == ids[i]);
                if (card != null && !command.Contains(card.Id)) command.Cards.Add(card);
            }
            if (command.Cards.Count == 0) return;

            EnqueueCommand(command);
        }


        /// <summary>「过」按钮：放弃本次响应。</summary>
        private void OnPassClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }

            TableReq.Pass(OnActionFailed);
            HideActionBarUntilNextState();
            GameAudio.PlayPass();
            AppBootstrap.ShowToast("已过牌");
        }

        private void OnHintClicked()
        {
            var rec = TableManager.Room != null ? TableManager.Room.Recommendation : null;
            if (rec == null || string.IsNullOrEmpty(rec.Action))
            {
                AppBootstrap.ShowToast("暂无推荐，等待服务端提示");
                return;
            }

            ShowHuHintPanel(rec, TableManager.Room);
        }

        // ============================== 操作栏（吃/碰/招/胡/提/自摸） ==============================

        /// <summary>操作栏及其按钮全部来自牌桌预制件的 _trActionBar，这里只做事件绑定。</summary>
        private void EnsureActionBar()
        {
            if (actionBar != null) _actionBar = actionBar;
            else _actionBar = transform.Find("_trActionBar") as RectTransform;

            if (_actionBar == null)
            {
                Debug.LogError("[Table] 牌桌预制件缺少 _trActionBar 节点");
                return;
            }

            // 操作按钮以屏幕中心为基准排布（位置见 LayoutActionButtons，按效果图放在中右侧）。
            _actionBar.anchorMin = new Vector2(0.5f, 0.5f);
            _actionBar.anchorMax = new Vector2(0.5f, 0.5f);
            _actionBar.pivot = new Vector2(0.5f, 0.5f);
            _actionBar.anchoredPosition = Vector2.zero;
            _actionBar.sizeDelta = Vector2.zero;

            _btnClaimHu = BindActionButton("_btnClaimHu", "胡", OnClaimHuClicked);
            _btnClaimPeng = BindActionButton("_btnClaimPeng", "碰", OnClaimPengClicked);
            _btnClaimZhao = BindActionButton("_btnClaimZhao", "招", OnClaimZhaoClicked);
            _btnClaimChi = BindActionButton("_btnClaimChi", "吃", OnClaimChiClicked);
            _btnActionPass = BindActionButton("_btnActionPass", "过", OnPassClicked);
            _btnSelfWin = BindActionButton("_btnSelfWin", "自摸", OnSelfDrawWinClicked);
            _btnDiscardAction = BindActionButton("_btnDiscardAction", "打牌", OnDiscardActionClicked);
            _btnDeclareBao = BindActionButton("_btnDeclareBao", "爆牌", OnDeclareBaoClicked);

            var recTag = _actionBar.Find("_imgBtnRecommend");
            _btnRecommendTag = recTag != null ? recTag.GetComponent<Image>() : null;
            if (_btnRecommendTag != null)
            {
                // 推荐签用美术图（带「推荐」字的红气泡），隐藏占位文字。
                GameArt.Apply(_btnRecommendTag, "Chi/RecommendBubble", true);
                _btnRecommendTag.rectTransform.sizeDelta = new Vector2(106.1f, 49.6f);
                var recLabel = recTag.Find("_txtBtnRecommend");
                if (recLabel != null) recLabel.gameObject.SetActive(false);
                _btnRecommendTag.gameObject.SetActive(false);

                // 可吃但推荐动作不是吃时，在「吃」按钮上方挂灰色「不推荐」签。
                var notRecGo = Instantiate(recTag.gameObject, _actionBar);
                notRecGo.name = "_imgBtnNotRecommend";
                notRecGo.transform.SetAsLastSibling();
                _btnNotRecommendTag = notRecGo.GetComponent<Image>();
                if (_btnNotRecommendTag != null)
                {
                    GameArt.Apply(_btnNotRecommendTag, "Chi/NotRecommendBubble", true);
                    _btnNotRecommendTag.rectTransform.sizeDelta = new Vector2(106.1f, 49.6f);
                    var notRecLabel = notRecGo.transform.Find("_txtBtnRecommend");
                    if (notRecLabel != null) notRecLabel.gameObject.SetActive(false);
                    _btnNotRecommendTag.gameObject.SetActive(false);
                }
            }

            _chiPrompt = transform.Find("_trChiPrompt") as RectTransform;
            if (_chiPrompt != null)
            {
                _chiPromptBg = _chiPrompt.Find("_imgPromptBg") != null
                    ? _chiPrompt.Find("_imgPromptBg").GetComponent<Image>() : null;
                if (_chiPromptBg != null) GameArt.Apply(_chiPromptBg, "Chi/ChiPromptBg", false);
                _chiPrompt.anchoredPosition = new Vector2(ChiPromptCenterX, ChiPromptY);
                _chiPrompt.sizeDelta = new Vector2(ChiPromptSingleWidth, ChiPromptHeight);
                _chiPromptTitle = _chiPrompt.Find("_txtPromptTitle") != null
                    ? _chiPrompt.Find("_txtPromptTitle").GetComponent<Text>() : null;
                _chiPromptCards = _chiPrompt.Find("_trPromptCards") as RectTransform;
                if (_chiPromptCards != null)
                {
                    _chiPromptCards.anchoredPosition = new Vector2(PromptCardsCenterX, 0f);
                    _chiPromptCards.sizeDelta = new Vector2(PromptTileWidth, PromptCardsHeight);
                }
                var promptTag = _chiPrompt.Find("_imgPromptRecommend");
                _chiPromptRecommend = promptTag != null ? promptTag.gameObject : null;
                if (promptTag != null) promptTag.gameObject.SetActive(false);
                // 吃牌标题用竖排金字美术图（效果图样式），找不到图时退回文字。
                if (_chiPromptTitle != null)
                {
                    var titleArt = GameArt.Load("Chi/ChiPromptTitle");
                    if (titleArt != null)
                    {
                        var artGo = new GameObject("Art", typeof(RectTransform), typeof(Image));
                        artGo.transform.SetParent(_chiPromptTitle.transform, false);
                        var artRect = (RectTransform)artGo.transform;
                        artRect.anchorMin = new Vector2(0.5f, 0.5f);
                        artRect.anchorMax = new Vector2(0.5f, 0.5f);
                        artRect.pivot = new Vector2(0.5f, 0.5f);
                        artRect.anchoredPosition = Vector2.zero;
                        artRect.sizeDelta = new Vector2(51.3f, 108.8f);
                        _chiPromptTitleArt = artGo.GetComponent<Image>();
                        _chiPromptTitleArt.sprite = titleArt;
                        _chiPromptTitleArt.preserveAspect = true;
                        _chiPromptTitleArt.raycastTarget = false;
                    }
                }
                _chiPrompt.gameObject.SetActive(false);
            }

            // 多列比牌面板：独立比牌底框、比牌竖排标题，位于吃牌面板正上方。
            if (_chiPrompt != null)
            {
                _chiComparePrompt = Instantiate(_chiPrompt, _chiPrompt.parent);
                _chiComparePrompt.name = "_trChiComparePrompt";
                _chiCompareBg = _chiComparePrompt.Find("_imgPromptBg") != null
                    ? _chiComparePrompt.Find("_imgPromptBg").GetComponent<Image>() : null;
                if (_chiCompareBg != null) GameArt.Apply(_chiCompareBg, "Chi/ComparePromptBg", false);
                if (_chiPromptTitle != null)
                {
                    var clonedTitle = _chiComparePrompt.Find("_txtPromptTitle");
                    _chiCompareTitle = clonedTitle != null ? clonedTitle.GetComponent<Text>() : null;
                    var art = _chiComparePrompt.Find("_txtPromptTitle/Art");
                    if (art != null)
                    {
                        _chiCompareTitleArt = art.GetComponent<Image>();
                        var compareTitleArt = GameArt.Load("Chi/ComparePromptTitle");
                        if (compareTitleArt != null)
                        {
                            _chiCompareTitleArt.sprite = compareTitleArt;
                            _chiCompareTitleArt.preserveAspect = true;
                            _chiCompareTitleArt.raycastTarget = false;
                            art.GetComponent<RectTransform>().sizeDelta = new Vector2(54f, 116.7f);
                        }
                    }
                    if (_chiCompareTitle != null)
                        _chiCompareTitle.text = _chiCompareTitleArt != null ? string.Empty : "比\n牌";
                }
                _chiCompareCards = _chiComparePrompt.Find("_trPromptCards") as RectTransform;
                if (_chiCompareCards != null)
                {
                    _chiCompareCards.anchoredPosition = new Vector2(PromptCardsCenterX, 0f);
                    _chiCompareCards.sizeDelta = new Vector2(PromptTileWidth, PromptCardsHeight);
                }
                var oldTag = _chiComparePrompt.Find("_imgPromptRecommend");
                if (oldTag != null) oldTag.gameObject.SetActive(false);
                _chiComparePrompt.gameObject.SetActive(false);
            }

            _actionBar.gameObject.SetActive(false);
        }

        private Button BindActionButton(string name, string label, Action onClick)
        {
            var child = _actionBar.Find(name);
            var button = child != null ? child.GetComponent<Button>() : null;
            if (button == null)
            {
                Debug.LogError("[Table] 牌桌预制件操作栏缺少 " + name);
                return null;
            }

            button.onClick.AddListener(() => onClick?.Invoke());
            var text = button.GetComponentInChildren<Text>(true);
            if (text != null) text.text = label;
            button.gameObject.SetActive(false);
            return button;
        }

        private Button CreateActionButton(string name, string label, Action onClick)
        {
            if (_quadTemplate == null)
            {
                var template = transform.Find("_templates/_btnQuad");
                _quadTemplate = template != null ? template.GetComponent<Button>() : null;
            }
            if (_quadTemplate == null)
            {
                Debug.LogError("[Table] 牌桌预制件缺少 _templates/_btnQuad 模板");
                return null;
            }

            var button = Instantiate(_quadTemplate, _actionBar, false);
            button.name = name;
            button.gameObject.SetActive(true);
            button.onClick.AddListener(() => onClick?.Invoke());
            var text = button.GetComponentInChildren<Text>(true);
            if (text != null) text.text = label;
            button.gameObject.SetActive(false);
            return button;
        }

        /// <summary>根据当前阶段显示可执行操作；行牌中自己的回合同时展示自摸/提/打牌。</summary>
        private void RefreshActions(RoomState room)
        {
            if (_actionBar == null) return;

            var opts = room != null ? room.ClaimOptions : null;
            bool claiming = room != null && room.State == 2 &&
                            (room.Phase == "claiming" || room.DrawAckRequired);
            // 服务端在别人响应阶段也会推 claiming，只有本家有实际吃/碰/招/胡选项时才显示操作栏
            bool hasClaim = opts != null &&
                            (opts.CanHu || opts.CanPeng || opts.CanZhao || opts.CanChi ||
                             opts.ChiOptions.Count > 0);
            bool claimActing = claiming && (hasClaim || (opts != null && opts.MustClaim) || room.DrawAckRequired);
            bool declaring = room != null && room.State == 2 && room.Declaring;
            bool myTurn = CanSelfDiscard(room);

            bool visible = claimActing || declaring || myTurn;
            _actionBar.gameObject.SetActive(visible);
            if (!visible)
            {
                if (_chiPrompt != null) _chiPrompt.gameObject.SetActive(false);
                if (_chiComparePrompt != null) _chiComparePrompt.gameObject.SetActive(false);
                _chiPromptOpen = false;
                _chiCompareOptionIndex = -1;
                RefreshRecommendPanel(null);
                return;
            }

            SetButtonActive(_btnClaimHu, false);
            SetButtonActive(_btnClaimPeng, false);
            SetButtonActive(_btnClaimZhao, false);
            SetButtonActive(_btnClaimChi, false);
            SetButtonActive(_btnActionPass, false);
            SetButtonActive(_btnSelfWin, false);
            SetButtonActive(_btnDiscardAction, false);
            SetButtonActive(_btnDeclareBao, false);
            foreach (var button in _quadButtons)
            {
                if (button != null) Destroy(button.gameObject);
            }
            _quadButtons.Clear();
            _activeActionButtons.Clear();
            _recommendedActionButton = null;
            _chiButtonNotRecommended = false;

            var rec = room.Recommendation;
            string recAction = rec != null ? rec.Action : string.Empty;

            if (claimActing)
            {
                if (opts != null && opts.CanHu) ShowAction(_btnClaimHu, "胡", recAction == "claim_hu");
                if (opts != null && opts.CanPeng) ShowAction(_btnClaimPeng, "碰", recAction == "claim_peng");
                if (opts != null && opts.CanZhao) ShowAction(_btnClaimZhao, "招", recAction == "claim_zhao");
                if (opts != null && opts.CanChi)
                {
                    // 选中了哪种吃法：选中的正好是推荐吃法时「吃」按钮才带推荐签。
                    int chiIndex = EnsureChiSelection(room, opts, recAction);
                    bool chiRecommended = recAction == "claim_chi" && chiIndex >= 0 && chiIndex < opts.ChiOptions.Count &&
                                          IsRecommendedChi(room, opts.ChiOptions[chiIndex]);
                    ShowAction(_btnClaimChi, "吃", chiRecommended);
                    _chiButtonNotRecommended = !string.IsNullOrEmpty(recAction) && recAction != "claim_chi";
                }
                // 只有确实有可响应的牌（或有摸牌确认）时才给「过」
                if (opts != null && !opts.MustClaim && (hasClaim || room.DrawAckRequired))
                    ShowAction(_btnActionPass, "过", recAction == "pass");
            }
            else if (declaring)
            {
                int selfSeat = FindSelfSeat(room);
                var self = room.Seats.Find(s => s.Seat == selfSeat);
                bool responded = self != null && self.DeclareResponded;

                if (room.SelfCanSpecialWin)
                    ShowAction(_btnSelfWin, "起手胡", recAction == "self_draw_win");

                AddQuadButtons(room, rec, recAction);

                if (!responded)
                {
                    if (room.SelfCanDeclareBao)
                        ShowAction(_btnDeclareBao, "爆牌（叫牌）", recAction == "declare_bao");
                    ShowAction(_btnActionPass, "不爆", recAction == "pass");
                }
            }
            else
            {
                if (room.SelfCanSpecialWin) ShowAction(_btnSelfWin, "自摸胡", recAction == "self_draw_win");

                AddQuadButtons(room, rec, recAction);

                bool discardRecommended = rec != null && rec.Action == "discard" && rec.Card != null;
                // 推荐出牌面板显示时由「推荐出牌」面板 + 拖动过线提示接管，不再显示「打牌」按钮和红色推荐签。
                if (!ShouldShowRecommendPanel(room))
                {
                    ShowAction(_btnDiscardAction,
                        discardRecommended ? "打牌：" + CardText(rec.Card) : "打牌",
                        discardRecommended);
                }
            }

            RefreshChiPrompt(room, opts, rec, recAction, claimActing);
            LayoutActionButtons();
            RefreshRecommendPanel(room);
        }

        // ============================== 推荐出牌面板（参照视频 29 秒样式） ==============================

        private RectTransform _recommendPanel;
        private CardView _recommendCardView;
        private RectTransform _recommendCursor;
        private Vector2 _recommendCursorHome;
        private Image _recommendBeam;
        private Image _recommendSpark;
        private float _recommendFxAt = -10f;
        // 已经出牌、本地立刻收起的推荐信息：服务端下一次状态推送（新的推荐对象/空）前不再重新弹出。
        private RecommendationInfo _dismissedRecommendation;

        // 手指光标循环拖拽动画（参照视频 29 秒：在牌面和出牌区之间来回拖动，带光带拖尾，直到打出牌才停）。
        private const float RecommendLoopDuration = 1.1f;
        private static readonly Vector2 RecommendHandDragOffset = new Vector2(-54f, -42f);
        private static readonly Vector2 RecommendBeamOffset = new Vector2(-42f, -35f);
        private static readonly Vector2 RecommendSparkOffset = new Vector2(-6f, -4f);

        private bool ShouldShowRecommendPanel(RoomState room)
        {
            var rec = room != null ? room.Recommendation : null;
            return room != null && room.State == 2 && room.Phase == "playing" &&
                   CanSelfDiscard(room) && rec != null && rec.Action == "discard" && rec.Card != null &&
                   !ReferenceEquals(rec, _dismissedRecommendation) &&
                   (_replayFrames == null || _replayFrames.Count == 0);
        }

        private void RefreshRecommendPanel(RoomState room)
        {
            bool show = ShouldShowRecommendPanel(room);
            // 视频里「拖动过线出牌」提示与推荐面板同时常驻显示，不是拖拽时才出现。
            if (handView != null) handView.SetPlayHintPersistent(show);
            if (!show)
            {
                if (_recommendPanel != null && _recommendPanel.gameObject.activeSelf)
                    _recommendPanel.gameObject.SetActive(false);
                if (_recommendCursor != null) _recommendCursor.anchoredPosition = _recommendCursorHome;
                return;
            }

            EnsureRecommendPanel();
            if (_recommendPanel == null) return;
            if (_recommendCardView != null) _recommendCardView.Bind(room.Recommendation.Card);
            if (!_recommendPanel.gameObject.activeSelf)
            {
                _recommendPanel.gameObject.SetActive(true);
                _recommendFxAt = Time.unscaledTime;
                if (_recommendCursor != null) _recommendCursor.anchoredPosition = _recommendCursorHome;
            }
            _recommendPanel.SetAsLastSibling();
        }

        /// <summary>推荐出牌面板节点在 Panel_Table.prefab 中预摆放（_trRecommendPanel），这里绑定美术、光标光效与牌面。</summary>
        private void EnsureRecommendPanel()
        {
            if (_recommendPanel != null) return;
            _recommendPanel = transform.Find("_trRecommendPanel") as RectTransform;
            if (_recommendPanel == null) return;

            var panelImage = _recommendPanel.GetComponent<Image>();
            if (panelImage != null) GameArt.Apply(panelImage, "Deal/RecommendPanelBg");

            var cursor = _recommendPanel.Find("Cursor");
            if (cursor != null)
            {
                _recommendCursor = cursor as RectTransform;
                if (_recommendCursor != null) _recommendCursorHome = _recommendCursor.anchoredPosition;
                var cursorImage = cursor.GetComponent<Image>();
                if (cursorImage != null) GameArt.Apply(cursorImage, "Deal/HandCursor", true);
            }

            CreateRecommendFx();

            var slot = _recommendPanel.Find("CardSlot") as RectTransform;
            if (slot == null || cardPrefab == null) return;
            _recommendCardView = Instantiate(cardPrefab, slot);
            _recommendCardView.name = "Card";
            _recommendCardView.SetFaceSize(CardView.FaceSize.Mid);
            _recommendCardView.SetFaceUp(true);
            DisableInteraction(_recommendCardView);
            var cardRect = _recommendCardView.Rect;
            cardRect.anchorMin = Vector2.zero;
            cardRect.anchorMax = Vector2.one;
            cardRect.offsetMin = Vector2.zero;
            cardRect.offsetMax = Vector2.zero;
            cardRect.localScale = Vector3.one;
        }

        /// <summary>出牌后立刻收起推荐出牌面板、手指光标/光带、拖动提示和手牌推荐标记，不等服务端下一次状态推送。</summary>
        private void HideRecommendPresentation()
        {
            var room = TableManager.Room;
            if (room != null && room.Recommendation != null) _dismissedRecommendation = room.Recommendation;
            if (_recommendPanel != null && _recommendPanel.gameObject.activeSelf)
                _recommendPanel.gameObject.SetActive(false);
            if (_recommendCursor != null) _recommendCursor.anchoredPosition = _recommendCursorHome;
            if (_recommendBeam != null) _recommendBeam.gameObject.SetActive(false);
            if (_recommendSpark != null) _recommendSpark.gameObject.SetActive(false);
            if (handView != null)
            {
                handView.SetDragPlayEnabled(false);
                handView.SetRecommendedCards(null);
            }
        }

        /// <summary>手指光标拖拽时的光带/光点（跟随手指移动，循环出现）。</summary>
        private void CreateRecommendFx()
        {
            if (_recommendPanel == null || _recommendBeam != null) return;
            Vector2 handHome = _recommendCursorHome;
            _recommendBeam = CreateRecommendFxImage("Beam", "Deal/RecommendBeam",
                handHome + RecommendBeamOffset, new Vector2(28f, 108f), -50f);
            _recommendSpark = CreateRecommendFxImage("Spark", "Deal/RecommendSpark",
                handHome + RecommendSparkOffset, new Vector2(46f, 46f), 0f);
            if (_recommendBeam != null) _recommendBeam.gameObject.SetActive(false);
            if (_recommendSpark != null) _recommendSpark.gameObject.SetActive(false);
        }

        private Image CreateRecommendFxImage(string nodeName, string art, Vector2 position, Vector2 size, float rotation)
        {
            var sprite = GameArt.Load(art);
            if (sprite == null) return null;

            var go = new GameObject(nodeName, typeof(RectTransform), typeof(Image));
            go.layer = _recommendPanel.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(_recommendPanel, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, rotation);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = Color.white;
            image.raycastTarget = false;
            image.preserveAspect = false;
            // 光效画在光标下面。
            var cursor = _recommendPanel.Find("Cursor");
            if (cursor != null) rect.SetSiblingIndex(cursor.GetSiblingIndex());
            return image;
        }

        /// <summary>
        /// 推荐面板显示期间手指光标持续循环拖动：从牌面拖向左下出牌区再回到牌面，拖尾光带在拖到尽头和回程时亮起并淡出。
        /// 面板隐藏（已出牌/回合结束）即停止。
        /// </summary>
        private void UpdateRecommendFx()
        {
            if (_recommendPanel == null || !_recommendPanel.gameObject.activeSelf) return;
            if (_recommendCursor == null) return;

            float elapsed = Time.unscaledTime - _recommendFxAt;
            float p = Mathf.Repeat(elapsed, RecommendLoopDuration) / RecommendLoopDuration;

            float move;   // 0 = 停在牌面，1 = 拖到出牌区
            float trail;  // 光带强度
            if (p < 0.12f)
            {
                move = 0f;
                trail = 0f;
            }
            else if (p < 0.42f)
            {
                float k = Mathf.InverseLerp(0.12f, 0.42f, p);
                move = 1f - (1f - k) * (1f - k);
                trail = Mathf.Clamp01((p - 0.30f) / 0.12f);
            }
            else if (p < 0.58f)
            {
                move = 1f;
                trail = 1f;
            }
            else if (p < 0.82f)
            {
                float k = Mathf.InverseLerp(0.58f, 0.82f, p);
                float e = k * k * (3f - 2f * k);
                move = 1f - e;
                trail = 1f - e;
            }
            else
            {
                move = 0f;
                trail = 0f;
            }

            Vector2 handPos = _recommendCursorHome + RecommendHandDragOffset * move;
            _recommendCursor.anchoredPosition = handPos;

            bool showTrail = trail > 0.01f;
            if (_recommendBeam != null)
            {
                if (_recommendBeam.gameObject.activeSelf != showTrail) _recommendBeam.gameObject.SetActive(showTrail);
                _recommendBeam.rectTransform.anchoredPosition = handPos + RecommendBeamOffset;
                _recommendBeam.color = new Color(0.72f, 1f, 0.9f, 0.9f * trail);
                _recommendBeam.rectTransform.localScale = new Vector3(1f, 0.7f + 0.3f * trail, 1f);
            }
            if (_recommendSpark != null)
            {
                if (_recommendSpark.gameObject.activeSelf != showTrail) _recommendSpark.gameObject.SetActive(showTrail);
                _recommendSpark.rectTransform.anchoredPosition = handPos + RecommendSparkOffset;
                _recommendSpark.color = new Color(0.85f, 1f, 0.94f, trail);
                float scale = 0.7f + 0.4f * trail;
                _recommendSpark.rectTransform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        // ============================== 高级胡牌提示（胡牌提示效果图） ==============================

        private RectTransform _huHintPanel;
        private readonly CardView[] _huHintCards = new CardView[4];
        private readonly Text[] _huHintCountTexts = new Text[4];
        private readonly Text[] _huHintScoreTexts = new Text[4];
        private float _huHintHideAt;

        private void ShowHuHintPanel(RecommendationInfo rec, RoomState room)
        {
            if (rec == null) return;
            EnsureHuHintPanel();
            if (_huHintPanel == null)
            {
                AppBootstrap.ShowToast(string.IsNullOrEmpty(rec.Reason) ? "暂无推荐，等待服务端提示" : "推荐：" + rec.Reason);
                return;
            }

            var candidates = new List<CardInfo>();
            if (rec.Card != null) candidates.Add(rec.Card);
            if (rec.Cards != null)
            {
                foreach (var card in rec.Cards)
                {
                    if (card != null) candidates.Add(card);
                }
            }
            if (candidates.Count == 0)
            {
                AppBootstrap.ShowToast(string.IsNullOrEmpty(rec.Reason) ? "暂无推荐，等待服务端提示" : rec.Reason);
                return;
            }

            for (int i = 0; i < _huHintCards.Length; i++)
            {
                var card = candidates[Mathf.Min(i, candidates.Count - 1)];
                if (_huHintCards[i] != null) _huHintCards[i].Bind(card);
                if (_huHintCountTexts[i] != null)
                {
                    int visible = 0;
                    if (room != null && room.MyCards != null)
                    {
                        foreach (var owned in room.MyCards)
                        {
                            if (owned != null && owned.Rank == card.Rank && owned.Suit == card.Suit) visible++;
                        }
                    }
                    _huHintCountTexts[i].text = "剩" + Mathf.Max(0, 4 - visible) + "张";
                }
                if (_huHintScoreTexts[i] != null)
                {
                    _huHintScoreTexts[i].text = Mathf.Max(0, rec.Score) + "颗";
                }
            }

            _huHintHideAt = Time.unscaledTime + 5f;
            _huHintPanel.gameObject.SetActive(true);
            _huHintPanel.SetAsLastSibling();
        }

        private void HideHuHintPanel()
        {
            if (_huHintPanel != null && _huHintPanel.gameObject.activeSelf)
                _huHintPanel.gameObject.SetActive(false);
        }

        /// <summary>高级胡牌提示节点在 Panel_Table.prefab 中预摆放（_trHuHint），这里只绑定 4 张牌的 CardView。</summary>
        private void EnsureHuHintPanel()
        {
            if (_huHintPanel != null) return;
            _huHintPanel = transform.Find("_trHuHint") as RectTransform;
            if (_huHintPanel == null) return;

            var closeButton = _huHintPanel.GetComponent<Button>();
            if (closeButton != null) closeButton.onClick.AddListener(HideHuHintPanel);

            for (int i = 0; i < 4; i++)
            {
                var slot = _huHintPanel.Find("Card" + i) as RectTransform;
                if (slot != null && cardPrefab != null)
                {
                    _huHintCards[i] = Instantiate(cardPrefab, slot);
                    _huHintCards[i].name = "Card";
                    _huHintCards[i].SetFaceSize(CardView.FaceSize.Mid);
                    _huHintCards[i].SetFaceUp(true);
                    DisableInteraction(_huHintCards[i]);
                    var cardRect = _huHintCards[i].Rect;
                    cardRect.anchorMin = Vector2.zero;
                    cardRect.anchorMax = Vector2.one;
                    cardRect.offsetMin = Vector2.zero;
                    cardRect.offsetMax = Vector2.zero;
                    cardRect.localScale = Vector3.one;
                }

                var remain = _huHintPanel.Find("RemainTag" + i + "/Label");
                _huHintCountTexts[i] = remain != null ? remain.GetComponent<Text>() : null;
                var score = _huHintPanel.Find("ScoreTag" + i + "/Label");
                _huHintScoreTexts[i] = score != null ? score.GetComponent<Text>() : null;
            }
        }

        /// <summary>吃/碰/招/胡/过/爆 用「特效字」美术图，其余按钮退回圆形按钮图 + 文字。</summary>
        private static string ActionEffectArt(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            if (label.StartsWith("胡") || label.StartsWith("自摸") || label.StartsWith("起手")) return "EffectText/EffectHu";
            if (label.StartsWith("碰")) return "EffectText/EffectPeng";
            if (label.StartsWith("招")) return "EffectText/EffectZhao";
            if (label.StartsWith("吃")) return "EffectText/EffectChi";
            if (label.StartsWith("过") || label.StartsWith("不爆")) return "EffectText/EffectGuo";
            if (label.StartsWith("爆牌")) return "EffectText/EffectBao";
            if (label.StartsWith("垅") || label.StartsWith("拢")) return "EffectText/EffectLong";
            return null;
        }

        /// <summary>
        /// 吃法选中下标：同一批吃法（同一张舍牌/同一推荐）保持玩家上次点选的吃法，
        /// 吃法变化时默认选推荐吃法（没有推荐选第一个）。
        /// </summary>
        private int EnsureChiSelection(RoomState room, ClaimOptionsInfo opts, string recAction)
        {
            if (opts == null || opts.ChiOptions.Count == 0)
            {
                _chiOptionIndex = -1;
                _chiOptionKey = string.Empty;
                _chiPromptOpen = false;
                _chiCompareOptionIndex = -1;
                return -1;
            }

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < opts.ChiOptions.Count; i++)
            {
                var o = opts.ChiOptions[i];
                if (o == null) continue;
                if (o.First != null) sb.Append(o.First.Id).Append(',');
                if (o.Second != null) sb.Append(o.Second.Id).Append(',');
                sb.Append(';');
            }
            string key = sb.ToString();
            if (key != _chiOptionKey || _chiOptionIndex < 0 || _chiOptionIndex >= opts.ChiOptions.Count)
            {
                _chiOptionKey = key;
                _chiOptionPicked = false;
                _chiPromptOpen = false;
                _chiCompareOptionIndex = -1;
            }
            // 玩家没点选过就跟着推荐走（推荐吃法后到时也会自动选上）。
            if (!_chiOptionPicked)
            {
                _chiOptionIndex = 0;
                if (recAction == "claim_chi")
                {
                    for (int i = 0; i < opts.ChiOptions.Count; i++)
                    {
                        if (IsRecommendedChi(room, opts.ChiOptions[i])) { _chiOptionIndex = i; break; }
                    }
                }
            }
            return _chiOptionIndex;
        }

        /// <summary>点吃牌面板里的某个吃法：直接按这一列吃，不需要再点「吃」按钮。</summary>
        private void OnChiOptionClicked(int index)
        {
            var room = TableManager.Room;
            var opts = room != null ? room.ClaimOptions : null;
            if (room == null || opts == null || index < 0 || index >= opts.ChiOptions.Count) return;
            _chiOptionIndex = index;
            _chiOptionPicked = true;
            ChooseChi(room, opts.ChiOptions[index], index);
        }

        /// <summary>点比牌面板里的某一列：直接按这一列比牌吃。</summary>
        private void OnChiCompareClicked(int index)
        {
            var room = TableManager.Room;
            var opts = room != null ? room.ClaimOptions : null;
            if (room == null || opts == null ||
                _chiCompareOptionIndex < 0 || _chiCompareOptionIndex >= opts.ChiOptions.Count) return;
            var option = opts.ChiOptions[_chiCompareOptionIndex];
            if (option == null || option.CompareOptions == null ||
                index < 0 || index >= option.CompareOptions.Count) return;
            var cards = new List<CardInfo> { option.First, option.Second };
            TableReq.ClaimChi(cards, option.CompareOptions[index], OnActionFailed);
            HideActionBarUntilNextState();
        }

        /// <summary>吃牌阶段的提示面板：吃牌标题 + 每个吃法一列（舍牌 + 两张手牌共三张）+ 推荐签，选中的那列带金框。</summary>
        private void RefreshChiPrompt(RoomState room, ClaimOptionsInfo opts, RecommendationInfo rec, string recAction, bool claimActing)
        {
            if (_chiPrompt == null) return;

            bool canChi = claimActing && opts != null && opts.CanChi && opts.ChiOptions.Count > 0;
            if (!canChi)
            {
                _chiPromptOpen = false;
                _chiCompareOptionIndex = -1;
            }
            bool show = canChi && _chiPromptOpen;
            if (_chiPrompt.gameObject.activeSelf != show) _chiPrompt.gameObject.SetActive(show);
            if (!show)
            {
                if (_chiComparePrompt != null && _chiComparePrompt.gameObject.activeSelf)
                    _chiComparePrompt.gameObject.SetActive(false);
                return;
            }

            int selected = EnsureChiSelection(room, opts, recAction);
            if (_chiPromptRecommend != null && _chiPromptRecommend.activeSelf)
                _chiPromptRecommend.SetActive(false);
            if (_chiPromptTitle != null)
                _chiPromptTitle.text = _chiPromptTitleArt != null ? string.Empty : "吃\n牌";
            ShowChiPromptCards(room, opts, selected);
            RefreshChiComparePrompt(room, opts, recAction);
        }

        /// <summary>多列比牌面板：使用比牌底框与比牌竖排标题，位于吃牌面板正上方；点哪列直接按该列吃。</summary>
        private void RefreshChiComparePrompt(RoomState room, ClaimOptionsInfo opts, string recAction)
        {
            if (_chiComparePrompt == null) return;

            ChiOptionInfo option = null;
            if (opts != null && _chiCompareOptionIndex >= 0 && _chiCompareOptionIndex < opts.ChiOptions.Count)
                option = opts.ChiOptions[_chiCompareOptionIndex];
            bool show = option != null && option.CompareOptions != null && option.CompareOptions.Count > 1;
            if (!show)
            {
                if (_chiComparePrompt.gameObject.activeSelf) _chiComparePrompt.gameObject.SetActive(false);
                if (option == null) _chiCompareOptionIndex = -1;
                return;
            }

            if (!_chiComparePrompt.gameObject.activeSelf) _chiComparePrompt.gameObject.SetActive(true);

            var compares = option.CompareOptions;
            int count = compares.Count;
            float panelW = ComparePromptBaseWidth + (count - 1) * ComparePromptOptionPitch;
            float panelH = ChiPromptHeight;
            _chiComparePrompt.sizeDelta = new Vector2(panelW, panelH);

            int chiCount = opts != null && opts.ChiOptions.Count > 0 ? opts.ChiOptions.Count : 1;
            float chiCenterX = ChiPromptCenterX - (chiCount - 1) * ChiPromptExpandShift;
            // 比牌面板在吃牌面板正上方，比效果图略向右偏一点。
            _chiComparePrompt.anchoredPosition = new Vector2(
                chiCenterX + ComparePromptCenterOffsetX,
                ChiPromptY + ChiPromptHeight + ComparePromptGapY);
            if (_chiCompareTitle != null)
            {
                _chiCompareTitle.text = _chiCompareTitleArt != null ? string.Empty : "比\n牌";
                var titleRect = (RectTransform)_chiCompareTitle.transform;
                titleRect.anchoredPosition = new Vector2(-panelW * 0.5f + PromptTitleOffsetX, 0f);
            }

            ShowChiCompareCards(room, compares);
        }

        private void ShowChiCompareCards(RoomState room, IList<List<CardInfo>> compares)
        {
            if (_chiCompareCards == null || cardPrefab == null || compares == null) return;
            for (int i = _chiCompareCards.childCount - 1; i >= 0; i--)
                Destroy(_chiCompareCards.GetChild(i).gameObject);
            int count = compares.Count;
            if (count == 0) return;

            float prefabW = Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x);
            const float tileW = PromptTileWidth;
            const float cardsHeight = PromptCardsHeight;
            float scale = tileW / prefabW;
            float tileH = tileW * 1.2f;
            var tagSprite = GameArt.Load("Chi/RecommendBubbleSmall");

            for (int i = 0; i < count; i++)
            {
                var compare = compares[i];
                if (compare == null || compare.Count == 0) continue;
                int index = i;
                var groupGo = new GameObject("_chiCompareOption" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                groupGo.transform.SetParent(_chiCompareCards, false);
                var groupRect = (RectTransform)groupGo.transform;
                groupRect.anchorMin = new Vector2(0.5f, 0.5f);
                groupRect.anchorMax = new Vector2(0.5f, 0.5f);
                groupRect.pivot = new Vector2(0.5f, 0.5f);
                groupRect.sizeDelta = new Vector2(ComparePromptOptionPitch, cardsHeight + 14f);
                groupRect.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * ComparePromptOptionPitch, 0f);

                var frameImg = groupGo.GetComponent<Image>();
                frameImg.color = new Color(1f, 1f, 1f, 0f);
                frameImg.raycastTarget = true;
                var btn = groupGo.GetComponent<Button>();
                btn.targetGraphic = frameImg;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => OnChiCompareClicked(index));

                var faces = new List<CardInfo>(compare);
                faces.RemoveAll(c => c == null);
                faces.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : b.Suit.CompareTo(a.Suit));
                float step = faces.Count > 1 ? (cardsHeight - tileH) / (faces.Count - 1) : 0f;
                float top = (faces.Count - 1) * step * 0.5f;
                for (int c = 0; c < faces.Count; c++)
                {
                    var clone = Instantiate(cardPrefab, groupRect);
                    clone.name = "_compareCard" + c;
                    clone.SetFaceSize(CardView.FaceSize.Min);
                    clone.Bind(faces[c]);
                    clone.SetFaceUp(true);
                    DisableInteraction(clone);
                    var rect = clone.Rect;
                    rect.anchorMin = new Vector2(0.5f, 0.5f);
                    rect.anchorMax = new Vector2(0.5f, 0.5f);
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.sizeDelta = new Vector2(prefabW, prefabW * clone.FaceAspect);
                    rect.localScale = Vector3.one * scale;
                    rect.anchoredPosition = new Vector2(0f, top - c * step);
                }

                if (tagSprite != null && IsRecommendedCompare(room, compare))
                {
                    var tagGo = new GameObject("Tag", typeof(RectTransform), typeof(Image));
                    tagGo.transform.SetParent(groupRect, false);
                    var tagRect = (RectTransform)tagGo.transform;
                    tagRect.anchorMin = new Vector2(0.5f, 0.5f);
                    tagRect.anchorMax = new Vector2(0.5f, 0.5f);
                    tagRect.pivot = new Vector2(0.5f, 0.5f);
                    tagRect.sizeDelta = new Vector2(67.9f, 31.3f);
                    tagRect.anchoredPosition = new Vector2(0f, cardsHeight * 0.5f + 16f);
                    var tagImg = tagGo.GetComponent<Image>();
                    tagImg.sprite = tagSprite;
                    tagImg.preserveAspect = true;
                    tagImg.raycastTarget = false;
                    tagImg.color = Color.white;
                }
            }
        }

        private void ShowChiPromptCards(RoomState room, ClaimOptionsInfo opts, int selected)
        {
            if (_chiPromptCards == null || cardPrefab == null) return;
            for (int i = _chiPromptCards.childCount - 1; i >= 0; i--)
                Destroy(_chiPromptCards.GetChild(i).gameObject);
            if (opts == null || opts.ChiOptions.Count == 0) return;

            var options = opts.ChiOptions;
            int count = options.Count;

            // 面板随吃法列数加宽：列区固定在面板中偏右，面板向左展开较多、向右少量外扩，贴合效果图。
            float panelW = ChiPromptSingleWidth + (count - 1) * ChiPromptOptionPitch;
            float panelX = ChiPromptCenterX - (count - 1) * ChiPromptExpandShift;
            if (_chiPrompt != null)
            {
                _chiPrompt.sizeDelta = new Vector2(panelW, ChiPromptHeight);
                _chiPrompt.anchoredPosition = new Vector2(panelX, ChiPromptY);
            }
            if (_chiPromptBg != null)
                GameArt.Apply(_chiPromptBg, count > 1 ? "Chi/ChiPromptBgWide" : "Chi/ChiPromptBg", false);
            if (_chiPromptTitle != null)
            {
                var titleRect = (RectTransform)_chiPromptTitle.transform;
                titleRect.anchoredPosition = new Vector2(-panelW * 0.5f + PromptTitleOffsetX, PromptTitleOffsetY);
            }

            float prefabW = Mathf.Max(1f, cardPrefab.Rect.sizeDelta.x);
            const float tileW = PromptTileWidth;
            // 参照效果图：每列竖排三张（舍牌 + 两张手牌），三张紧挨着叠成一列。
            const float cardsHeight = PromptCardsHeight;
            float scale = tileW / prefabW;
            float tileH = tileW * 1.2f;
            var claimedCard = LastDiscardCard(room);
            var tagSprite = GameArt.Load("Chi/RecommendBubbleSmall");
            var selectedSprite = GameArt.Load("Chi/ChiPromptSelected");

            for (int i = 0; i < count; i++)
            {
                var option = options[i];
                if (option == null) continue;
                int index = i;
                bool isSelected = i == selected;

                // 每个吃法一列：整列可点，选中时显示效果图的选中金框。
                var groupGo = new GameObject("_chiOption" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                groupGo.transform.SetParent(_chiPromptCards, false);
                var groupRect = (RectTransform)groupGo.transform;
                groupRect.anchorMin = new Vector2(0.5f, 0.5f);
                groupRect.anchorMax = new Vector2(0.5f, 0.5f);
                groupRect.pivot = new Vector2(0.5f, 0.5f);
                groupRect.sizeDelta = new Vector2(ChiPromptOptionPitch, cardsHeight + 14f);
                groupRect.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * ChiPromptOptionPitch, 0f);

                var frameImg = groupGo.GetComponent<Image>();
                frameImg.color = new Color(1f, 1f, 1f, 0f);
                frameImg.raycastTarget = true;

                var btn = groupGo.GetComponent<Button>();
                btn.targetGraphic = frameImg;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => OnChiOptionClicked(index));

                if (isSelected && selectedSprite != null)
                {
                    var selectedGo = new GameObject("Selected", typeof(RectTransform), typeof(Image));
                    selectedGo.transform.SetParent(groupRect, false);
                    var selectedRect = (RectTransform)selectedGo.transform;
                    selectedRect.anchorMin = new Vector2(0.5f, 0.5f);
                    selectedRect.anchorMax = new Vector2(0.5f, 0.5f);
                    selectedRect.pivot = new Vector2(0.5f, 0.5f);
                    selectedRect.anchoredPosition = Vector2.zero;
                    selectedRect.sizeDelta = new Vector2(ChiPromptOptionPitch - 2f, cardsHeight + 12f);
                    var selectedImg = selectedGo.GetComponent<Image>();
                    selectedImg.sprite = selectedSprite;
                    selectedImg.color = Color.white;
                    selectedImg.preserveAspect = false;
                    selectedImg.raycastTarget = false;
                }

                var faces = new List<CardInfo>();
                if (claimedCard != null) faces.Add(claimedCard);
                if (option.First != null) faces.Add(option.First);
                if (option.Second != null) faces.Add(option.Second);
                // 按牌点从大到小竖排（如：十、九、八），与效果图一致。
                faces.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : b.Suit.CompareTo(a.Suit));
                float step = faces.Count > 1 ? (cardsHeight - tileH) / (faces.Count - 1) : 0f;
                float top = (faces.Count - 1) * step * 0.5f;
                for (int c = 0; c < faces.Count; c++)
                {
                    var clone = Instantiate(cardPrefab, groupRect);
                    clone.name = "_promptCard" + c;
                    clone.SetFaceSize(CardView.FaceSize.Min);
                    clone.Bind(faces[c]);
                    clone.SetFaceUp(true);
                    DisableInteraction(clone);
                    var rect = clone.Rect;
                    rect.anchorMin = new Vector2(0.5f, 0.5f);
                    rect.anchorMax = new Vector2(0.5f, 0.5f);
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    // Min 档牌面按 50×60 比例改高度，图片不被拉伸。
                    rect.sizeDelta = new Vector2(prefabW, prefabW * clone.FaceAspect);
                    rect.localScale = Vector3.one * scale;
                    rect.anchoredPosition = new Vector2(0f, top - c * step);
                }

                // 推荐吃法：列顶挂「推荐」小签（效果图样式）。
                if (tagSprite != null && IsRecommendedChi(room, option))
                {
                    var tagGo = new GameObject("Tag", typeof(RectTransform), typeof(Image));
                    tagGo.transform.SetParent(groupRect, false);
                    var tagRect = (RectTransform)tagGo.transform;
                    tagRect.anchorMin = new Vector2(0.5f, 0.5f);
                    tagRect.anchorMax = new Vector2(0.5f, 0.5f);
                    tagRect.pivot = new Vector2(0.5f, 0.5f);
                    tagRect.sizeDelta = new Vector2(67.9f, 31.3f);
                    tagRect.anchoredPosition = new Vector2(0f, cardsHeight * 0.5f + 16f);
                    var tagImg = tagGo.GetComponent<Image>();
                    tagImg.sprite = tagSprite;
                    tagImg.preserveAspect = true;
                    tagImg.raycastTarget = false;
                    tagImg.color = Color.white;
                }
            }
        }

        /// <summary>把当前可提/垅的牌各做成一个按钮（声明阶段与行牌阶段共用）。</summary>
        private void AddQuadButtons(RoomState room, RecommendationInfo rec, string recAction)
        {
            foreach (var card in room.SelfQuadCards)
            {
                var quadCard = card;
                var button = CreateActionButton("_btnQuad", "招/拢", () => OnQuadClicked(quadCard));
                _quadButtons.Add(button);

                bool recommended = recAction == "declare_quad" && rec != null && SameFace(rec.Card, quadCard);
                ShowAction(button, "招/拢 " + CardText(quadCard), recommended);
            }
        }

        private void ShowAction(Button button, string label, bool recommended)
        {
            if (button == null) return;

            button.gameObject.SetActive(true);
            _activeActionButtons.Add(button);
            if (recommended) _recommendedActionButton = button;

            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                bool passive = button == _btnActionPass || button == _btnDeclareBao;
                text.color = passive ? PassGlyphColor : ActionGlyphColor;
            }

            var image = button.GetComponent<Image>();
            string effectArt = ActionEffectArt(label);
            if (effectArt != null)
            {
                // 特效字贴图自带字形，隐藏旧圆钮上的文字。
                GameArt.Apply(image, effectArt, true);
                if (text != null) text.gameObject.SetActive(false);
            }
            else
            {
                GameArt.Apply(image, "Deal/ActionButtonTeal", true);
                if (text != null) text.gameObject.SetActive(true);
            }
            if (image != null) image.color = Color.white;
        }

        private void LayoutActionButtons()
        {
            int count = _activeActionButtons.Count;
            if (count == 0)
            {
                if (_btnRecommendTag != null) _btnRecommendTag.gameObject.SetActive(false);
                if (_btnNotRecommendTag != null) _btnNotRecommendTag.gameObject.SetActive(false);
                return;
            }

            float total = (count - 1) * ActionButtonPitch;
            // 按钮多时整体左移，保证最后一个按钮不超出屏幕右边。
            float startX = Mathf.Min(ActionCenterX - total * 0.5f, 470f - ActionButtonSize * 0.5f - total);
            for (int i = 0; i < count; i++)
            {
                var rect = (RectTransform)_activeActionButtons[i].transform;
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(ActionButtonSize, ActionButtonSize);
                rect.anchoredPosition = new Vector2(startX + i * ActionButtonPitch, ActionCenterY);
                // 推荐按钮比其它按钮大一圈（效果图里吃按钮带推荐时更大）。
                float scale = _activeActionButtons[i] == _recommendedActionButton ? 1.14f : 1f;
                rect.localScale = new Vector3(scale, scale, 1f);
            }

            // 推荐按钮上方挂「推荐」红签（效果图里在吃按钮右上方）。
            if (_btnRecommendTag != null)
            {
                bool show = _recommendedActionButton != null && _activeActionButtons.Contains(_recommendedActionButton);
                _btnRecommendTag.gameObject.SetActive(show);
                if (show)
                {
                    var buttonRect = (RectTransform)_recommendedActionButton.transform;
                    _btnRecommendTag.rectTransform.anchoredPosition =
                        buttonRect.anchoredPosition + new Vector2(38f, 50f);
                }
            }

            // 可以吃但推荐动作不是吃时，在「吃」按钮上方显示灰色「不推荐」签。
            if (_btnNotRecommendTag != null)
            {
                bool show = _chiButtonNotRecommended && _btnClaimChi != null && _btnClaimChi.gameObject.activeSelf;
                _btnNotRecommendTag.gameObject.SetActive(show);
                if (show)
                {
                    var chiRect = (RectTransform)_btnClaimChi.transform;
                    _btnNotRecommendTag.rectTransform.anchoredPosition =
                        chiRect.anchoredPosition + new Vector2(38f, 50f);
                }
            }
        }

        /// <summary>发出操作后先收起操作栏，等服务器新状态到达再按需显示，避免已出牌后残留按钮。</summary>
        private void HideActionBarUntilNextState()
        {
            if (_actionBar != null) _actionBar.gameObject.SetActive(false);
            if (_chiPrompt != null) _chiPrompt.gameObject.SetActive(false);
            if (_chiComparePrompt != null) _chiComparePrompt.gameObject.SetActive(false);
            if (_btnNotRecommendTag != null) _btnNotRecommendTag.gameObject.SetActive(false);
            _chiPromptOpen = false;
            _chiCompareOptionIndex = -1;
        }

        private static void SetButtonActive(Button button, bool active)
        {
            if (button != null && button.gameObject.activeSelf != active)
                button.gameObject.SetActive(active);
        }

        private void OnClaimHuClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            TableReq.ClaimHu(OnActionFailed);
            HideActionBarUntilNextState();
        }

        private void OnClaimPengClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            TableReq.ClaimPeng(OnActionFailed);
            HideActionBarUntilNextState();
        }

        private void OnClaimZhaoClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            TableReq.ClaimZhao(OnActionFailed);
            HideActionBarUntilNextState();
        }

        private void OnSelfDrawWinClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            TableReq.SelfDrawWin(OnActionFailed);
            HideActionBarUntilNextState();
        }

        private void OnDeclareBaoClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            TableReq.DeclareBao(OnActionFailed);
            HideActionBarUntilNextState();
        }

        private void OnQuadClicked(CardInfo card)
        {
            if (card == null) return;
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }
            TableReq.DeclareQuad(card, OnActionFailed);
            HideActionBarUntilNextState();
        }

        private void OnDiscardActionClicked()
        {
            var room = TableManager.Room;
            if (room == null) return;
            if (!CanSelfDiscard(room))
            {
                ShowInvalidOperation("当前不是你的出牌回合");
                return;
            }

            var rec = room.Recommendation;
            if (rec != null && rec.Action == "discard" && rec.Card != null)
            {
                var mine = room.MyCards.Find(c => SameFace(c, rec.Card));
                if (mine != null)
                {
                    PlayCards(new List<int> { mine.Id });
                    return;
                }
            }

            ShowInvalidOperation("请拖拽牌过线出牌");
        }

        /// <summary>点「吃」：首次点击展开吃牌列表；展开后点击某一列直接吃，不再通过此按钮二次确认。</summary>
        private void OnClaimChiClicked()
        {
            var room = TableManager.Room;
            var opts = room != null ? room.ClaimOptions : null;
            if (opts == null || opts.ChiOptions.Count == 0)
            {
                ShowInvalidOperation("当前没有可吃组合");
                return;
            }

            if (_chiPromptOpen) return;
            var rec = room.Recommendation;
            string recAction = rec != null ? rec.Action : string.Empty;
            EnsureChiSelection(room, opts, recAction);
            _chiPromptOpen = true;
            _chiCompareOptionIndex = -1;
            RefreshActions(room);
        }

        private void ChooseChi(RoomState room, ChiOptionInfo option, int optionIndex)
        {
            if (option == null) return;

            var cards = new List<CardInfo> { option.First, option.Second };
            if (option.CompareOptions.Count == 0)
            {
                TableReq.ClaimChi(cards, null, OnActionFailed);
                HideActionBarUntilNextState();
                return;
            }

            if (option.CompareOptions.Count == 1)
            {
                TableReq.ClaimChi(cards, option.CompareOptions[0], OnActionFailed);
                HideActionBarUntilNextState();
                return;
            }

            // 多列比牌：留在牌桌内用「比牌」面板展示，点某一列直接吃。
            _chiCompareOptionIndex = optionIndex;
            _chiOptionPicked = true;
            RefreshActions(room);
        }

        private void OnRulesClicked()
        {
            if (uiManager == null) return;
            var room = TableManager.Room;
            uiManager.Show<RulesPanel>(room);
        }

        /// <summary>点击「距离」：用房内下发的经纬度本地计算并弹出三名玩家的距离示意图。</summary>
        private void OnDistanceClicked()
        {
            if (uiManager == null) return;

            var room = TableManager.Room;
            if (room == null)
            {
                AppBootstrap.ShowToast("暂无玩家位置信息");
                return;
            }

            var self = room.Seats.Find(s => s.Seat == FindSelfSeat(room));
            var others = room.Seats.FindAll(s => s != self);
            var player1 = others.Count > 0 ? others[0] : null;
            var player2 = others.Count > 1 ? others[1] : null;

            var args = new PlayerDistancePanel.Args
            {
                SelfName = self != null ? self.Nickname : "我",
                Player1Name = player1 != null ? player1.Nickname : "—",
                Player2Name = player2 != null ? player2.Nickname : "—",
                Distance12 = FormatDistance(room, player1, player2),
                DistanceSelf1 = FormatDistance(room, self, player1),
                DistanceSelf2 = FormatDistance(room, self, player2),
            };

            uiManager.Show<PlayerDistancePanel>(args);
        }

        /// <summary>取服务端下发的全量坐标（locations）计算距离；未上报定位的玩家显示「定位未知」。</summary>
        private static string FormatDistance(RoomState room, SeatInfo from, SeatInfo to)
        {
            if (from == null || to == null) return "未知";

            var fromLocation = FindLocation(room, from.UserId);
            var toLocation = FindLocation(room, to.UserId);
            if (fromLocation == null || toLocation == null) return "定位未知";

            double meters = LocationService.DistanceMeters(
                fromLocation.Latitude, fromLocation.Longitude,
                toLocation.Latitude, toLocation.Longitude);
            return LocationService.FormatDistance(meters);
        }

        private void OnExitClicked()
        {
            var room = TableManager.Room;
            if (room == null || uiManager == null) return;

            // 匹配房没有房主，退出就是离开本桌：行牌中退出由服务端保留座位并托管代打，
            // 本场结束前重新匹配可回到原座位（与 H5 一致，不能走解散/投票解散）。
            if (room.Matchmaking)
            {
                if (room.State == 2)
                {
                    uiManager.Show<ExitRoomPanel>(new ExitRoomPanel.Args
                    {
                        Title = "退出牌局？",
                        Message = "退出后本局由托管代打，本场结束前重新匹配可回到原座位。",
                        ConfirmLabel = "退出房间",
                        OnConfirm = LeaveRoomNow,
                    });
                    return;
                }

                LeaveRoomNow();
                return;
            }

            // 牌局开始后（行牌/局间）所有人只能发起/参与解散投票（与 H5 一致）
            if (room.State == 2 || room.State == 3)
            {
                if (room.DissolveVote != null)
                {
                    AppBootstrap.ShowToast("解散投票进行中，请等待其他玩家表态");
                    return;
                }
                if (IsVoteCooldown(room))
                {
                    AppBootstrap.ShowToast("解散投票冷却中，请稍后再试");
                    return;
                }

                uiManager.Show<ExitRoomPanel>(new ExitRoomPanel.Args
                {
                    Title = "发起解散投票？",
                    Message = (room.State == 2 ? "本局进行中" : "本局已结束") +
                              "，需所有在线玩家同意后才会解散。\n\n" + BuildSessionStandings(room),
                    ConfirmLabel = "发起投票",
                    OnConfirm = () => TableReq.VoteDissolve(room.RoomId.ToString(), true, OnActionFailed),
                });
                return;
            }

            var args = new ExitRoomPanel.Args();
            if (IsSelfOwner(room))
            {
                args.Title = "确认解散房间？";
                args.Message = "本场未打完的局将提前结束。\n\n" + BuildSessionStandings(room);
                args.ConfirmLabel = "确认解散";
                args.OnConfirm = () => TableReq.Dissolve(room.RoomId.ToString(), OnActionFailed);
            }
            else
            {
                args.Title = "退出房间";
                args.Message = "确定要退出当前房间吗？";
                args.ConfirmLabel = "确定退出";
                args.OnConfirm = LeaveRoomNow;
            }
            uiManager.Show<ExitRoomPanel>(args);
        }

        /// <summary>离开房间：通知服务端后本地回大厅（服务端对 leave 不回包，与 H5 的乐观退出一致）。</summary>
        private static void LeaveRoomNow()
        {
            var room = TableManager.Room;
            if (room == null) return;
            if (!TableReq.LeaveRoom(room.RoomId.ToString()))
                TableManager.LeaveRoomLocally();
        }

        /// <summary>自己是否为房主：优先按座位上的服务端 user_id 比较。</summary>
        private static bool IsSelfOwner(RoomState room)
        {
            if (room == null || string.IsNullOrEmpty(room.OwnerId)) return false;

            var self = room.Seats.Find(s => s.Seat == FindSelfSeat(room));
            if (self != null && !string.IsNullOrEmpty(self.UserId))
                return self.UserId == room.OwnerId;

            return PlayerData.Info != null && PlayerData.Info.PlayerId == ProtoMapper.ParseUserId(room.OwnerId);
        }

        private static bool IsVoteCooldown(RoomState room)
        {
            return room != null &&
                   room.VoteCooldownUntilMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        /// <summary>本场战绩摘要，供解散/投票确认弹窗展示（与 H5 一致）。</summary>
        private static string BuildSessionStandings(RoomState room)
        {
            bool playing = room.State == 2;
            int completed = playing ? Math.Max(0, room.RoundIndex - 1) : room.RoundIndex;
            string head = playing
                ? $"已完成 {completed}/{room.TotalRounds} 局（当前局未结算）"
                : $"已完成 {completed}/{room.TotalRounds} 局";

            var seats = new List<SeatInfo>(room.Seats);
            seats.Sort((a, b) => a.Seat.CompareTo(b.Seat));
            var parts = new List<string>(seats.Count);
            foreach (var seat in seats)
            {
                string delta = seat.Score > 0 ? "+" + seat.Score : seat.Score.ToString();
                parts.Add($"{seat.Nickname} {delta}");
            }

            return head + "：" + (parts.Count > 0 ? string.Join(" · ", parts) : "—");
        }

        // ============================== 踢人投票 ==============================

        /// <summary>横竖屏按钮下方的「投票」入口：等待阶段发起或参与踢人投票。</summary>
        // ============================== 投票踢人 ==============================

        /// <summary>踢人只能在等待开局阶段发起，开局后按钮隐藏。</summary>
        private void RefreshVoteButton(RoomState room)
        {
            if (voteButton == null) return;
            voteButton.gameObject.SetActive(room != null && room.State == 1 && !_gameStarted);
        }

        private void OnVoteClicked()
        {
            var room = TableManager.Room;
            if (room == null)
            {
                AppBootstrap.ShowToast("房间信息未同步");
                return;
            }
            if (uiManager == null) return;

            if (room.KickVote != null)
            {
                ShowKickVotePanel(room);
                return;
            }
            if (room.State != 1)
            {
                AppBootstrap.ShowToast("仅等待开局时才能发起踢人投票");
                return;
            }
            if (room.Matchmaking || room.Training)
            {
                AppBootstrap.ShowToast("匹配房/训练房不支持踢人");
                return;
            }
            if (room.Seats.Count < 3)
            {
                AppBootstrap.ShowToast("至少 3 人才能发起踢人投票");
                return;
            }

            ShowKickVotePanel(room);
        }

        private void ShowKickVotePanel(RoomState room)
        {
            if (uiManager == null) return;

            _kickVoteGraceUntil = 0f;
            var panel = uiManager.Show<KickVotePanel>();
            if (panel == null) return;

            _kickVotePanel = panel;
            panel.Bind(room);
        }

        /// <summary>有进行中的踢人投票时自动弹出；服务器清空投票后留一段等待结果的时间。</summary>
        private void RefreshKickVotePanel(RoomState room)
        {
            if (uiManager == null) return;

            if (room != null && room.KickVote != null)
            {
                ShowKickVotePanel(room);
                return;
            }

            // 选人面板打开时牌局开始了，直接收起，避免发起无效请求。
            if (_kickVotePanel != null && _kickVotePanel.IsOpen && !_kickVotePanel.IsVoting &&
                room != null && room.State != 1)
            {
                _kickVotePanel.Close();
                _kickVotePanel = null;
                return;
            }

            if (_kickVotePanel != null && _kickVotePanel.IsOpen && _kickVotePanel.IsVoting &&
                !_kickVotePanel.AwaitingResult && _kickVoteGraceUntil <= 0f)
                _kickVoteGraceUntil = Time.unscaledTime + 3f;
        }

        /// <summary>投票结果迟迟未到（如断线）时兜底关闭踢人投票面板。</summary>
        private void TickKickVotePanelGrace()
        {
            if (_kickVotePanel == null || !_kickVotePanel.IsOpen || _kickVotePanel.AwaitingResult) return;
            if (_kickVoteGraceUntil <= 0f || Time.unscaledTime < _kickVoteGraceUntil) return;

            _kickVoteGraceUntil = 0f;
            _kickVotePanel.Close();
            _kickVotePanel = null;
        }

        private void OnKickVoteResult(Api.KickVoteResult result)
        {
            if (result == null) return;
            var room = TableManager.Room;

            if (_kickVotePanel != null && _kickVotePanel.IsOpen && _kickVotePanel.IsVoting)
            {
                _kickVoteGraceUntil = 0f;
                _kickVotePanel.ApplyResult(result, room);
                return;
            }

            ShowKickVoteResultToast(result, room);
        }

        private static void ShowKickVoteResultToast(Api.KickVoteResult result, RoomState room)
        {
            if (result == null) return;
            string target = room != null ? SeatName(room, result.TargetSeat) : "目标玩家";

            if (result.Passed)
            {
                AppBootstrap.ShowToast($"{target} 已被请出房间");
                return;
            }

            string rejector = result.RejectorSeat >= 0 && room != null
                ? SeatName(room, result.RejectorSeat)
                : "有玩家";
            AppBootstrap.ShowToast($"{rejector} 拒绝了踢出 {target} 的投票");
        }

        // ============================== 解散投票 ==============================

        private static string SeatName(RoomState room, int seat)
        {
            var info = room.Seats.Find(s => s.Seat == seat);
            return info != null ? info.Nickname : $"座位 {seat + 1}";
        }

        /// <summary>投票进行中弹出不可关闭的投票面板；无投票且不在等待结果时收起。</summary>
        private void RefreshDissolveVotePanel(RoomState room)
        {
            if (uiManager == null) return;

            var vote = room != null && (room.State == 2 || room.State == 3) ? room.DissolveVote : null;
            if (vote != null)
            {
                _votePanelGraceUntil = 0f;
                var panel = uiManager.Show<DissolveVotePanel>(new DissolveVotePanel.Args
                {
                    OnFinished = OnVoteFinished,
                });
                if (panel != null)
                {
                    _votePanel = panel;
                    panel.Bind(room);
                }
                return;
            }

            // 服务器先清空投票状态、随后才下发投票结果：留一小段等待时间，避免结果面板被提前关掉。
            if (_votePanel != null && _votePanel.IsOpen && !_votePanel.AwaitingResult &&
                _votePanelGraceUntil <= 0f)
                _votePanelGraceUntil = Time.unscaledTime + 3f;
        }

        /// <summary>投票结果迟迟未到（如断线）时兜底关闭投票面板。</summary>
        private void TickVotePanelGrace()
        {
            if (_votePanel == null || !_votePanel.IsOpen || _votePanel.AwaitingResult) return;
            if (_votePanelGraceUntil <= 0f || Time.unscaledTime < _votePanelGraceUntil) return;

            _votePanelGraceUntil = 0f;
            _votePanel.Close();
            _votePanel = null;

            if (_leavePending) LeaveNow();
        }

        private void OnVoteResult(Api.DissolveVoteResult result)
        {
            if (result == null) return;
            var room = TableManager.Room;

            if (_votePanel != null && _votePanel.IsOpen)
            {
                // 面板展示最终投票状态后自动关闭，再走 OnFinished 的后续逻辑。
                _votePanelGraceUntil = 0f;
                _votePanel.ApplyResult(result, room);
                return;
            }

            ShowVoteResultToast(result, room);
        }

        /// <summary>投票面板自动关闭后的后续逻辑：结果提示 + 房间状态刷新；房间已解散则回大厅。</summary>
        private void OnVoteFinished(Api.DissolveVoteResult result)
        {
            _votePanel = null;
            _votePanelGraceUntil = 0f;

            if (_leavePending)
            {
                LeaveNow();
                return;
            }

            ShowVoteResultToast(result, TableManager.Room);
            if (TableManager.Room != null) RenderRoom(TableManager.Room);
        }

        private static void ShowVoteResultToast(Api.DissolveVoteResult result, RoomState room)
        {
            if (result == null) return;
            string initiator = room != null ? SeatName(room, result.InitiatorSeat) : "玩家";

            if (result.Passed)
            {
                AppBootstrap.ShowToast("全员同意解散，房间即将关闭");
            }
            else
            {
                string rejector = result.RejectorSeat >= 0 && room != null
                    ? SeatName(room, result.RejectorSeat)
                    : "有玩家";
                AppBootstrap.ShowToast($"{rejector} 拒绝了 {initiator} 发起的解散投票");
            }
        }

        /// <summary>按钮文案：未开局时房主「解散房间」、其他人「退出房间」；开局后（行牌/局间）统一「投票解散」。
        /// 匹配房没有房主，任何阶段都只显示「退出房间」。</summary>
        private void RefreshExitButton(RoomState room)
        {
            if (exitButton == null) return;
            if (_exitButtonText == null) _exitButtonText = exitButton.GetComponentInChildren<Text>();

            if (room != null && room.Matchmaking)
            {
                exitButton.interactable = true;
                if (_exitButtonText != null) _exitButtonText.text = "退出房间";
                return;
            }

            if (room != null && (room.State == 2 || room.State == 3))
            {
                RefreshVoteCooldown();
                return;
            }

            exitButton.interactable = true;
            if (_exitButtonText != null)
                _exitButtonText.text = IsSelfOwner(room) ? "解散房间" : "退出房间";
        }

        /// <summary>开局后无投票时刷新「投票解散」按钮的冷却倒计时。</summary>
        private void RefreshVoteCooldown()
        {
            var room = TableManager.Room;
            if (exitButton == null || room == null) return;
            // 匹配房不支持解散投票，按钮保持「退出房间」。
            if (room.Matchmaking) return;
            if (room.State != 2 && room.State != 3) return;
            if (_exitButtonText == null) _exitButtonText = exitButton.GetComponentInChildren<Text>();

            if (room.DissolveVote != null)
            {
                exitButton.interactable = true;
                if (_exitButtonText != null) _exitButtonText.text = "投票中";
                return;
            }

            long remainMs = room.VoteCooldownUntilMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (remainMs > 0)
            {
                exitButton.interactable = false;
                if (_exitButtonText != null)
                    _exitButtonText.text = $"投票（{Mathf.CeilToInt(remainMs / 1000f)}s）";
            }
            else
            {
                exitButton.interactable = true;
                if (_exitButtonText != null) _exitButtonText.text = "投票解散";
            }
        }

        private static void ShowInvalidOperation(string message)
        {
            GameAudio.PlayError();
            AppBootstrap.ShowToast(message);
        }

        private void OnActionFailed(string message)
        {
            GameAudio.PlayError();
            AppBootstrap.ShowToast(message);

            // 出牌被服务端拒绝：撤掉本地预演，按当前房间状态重画（手牌和推荐出牌面板会恢复）。
            CancelDiscardPresentation();
            _dismissedRecommendation = null;

            if (TableManager.Room != null)
                RenderRoom(TableManager.Room);
        }

        /// <summary>撤掉本地出牌预演（出牌被服务端拒绝时调用）。</summary>
        private void CancelDiscardPresentation()
        {
            _selfDiscardVersion++;
            _presentedDiscardIds.Clear();
            _presentedDiscardCards.Clear();
            _presentedDiscardSeat = -1;

            // 移除队列里还没开始播的自演出牌，正在播的由 _selfDiscardVersion 作废。
            if (_actionQueue.Count == 0) return;
            var remaining = new Queue<RoomCommand>();
            while (_actionQueue.Count > 0)
            {
                var command = _actionQueue.Dequeue();
                if (command is SelfDiscardCommand) continue;
                remaining.Enqueue(command);
            }
            while (remaining.Count > 0) _actionQueue.Enqueue(remaining.Dequeue());
        }

        private void BackToLobby()
        {
            // 解散投票通过时，先让面板把「全员同意」展示完，再回大厅。
            if (_votePanel != null && _votePanel.IsOpen && _votePanel.AwaitingResult)
            {
                _leavePending = true;
                return;
            }

            LeaveNow();
        }

        private void LeaveNow()
        {
            _leavePending = false;
            PlayerData.PendingRoom = null;
            SceneFlow.LoadLobby();
        }

        // ============================== 回放 ==============================

        /// <summary>回放每帧停留时间（秒）。</summary>
        private const float ReplayFrameSeconds = 1f;

        private List<ReplayFrame> _replayFrames;
        private ReplayFrame _replayFrame;
        private int _replayIndex = -1;
        private bool _replayPlaying;
        private float _replayTimer;
        private bool _replayHuEffectPlayed;

        /// <summary>回放是否正在播放；播放中「播放」键不可点。</summary>
        public bool ReplayPlaying => _replayPlaying;

        /// <summary>回放是否已播到最后一张；播完后播放/暂停都不可点。</summary>
        public bool ReplayAtEnd => _replayFrames == null || _replayIndex >= _replayFrames.Count - 1;

        /// <summary>播放/暂停状态变化，回放控制条据此刷新按钮。</summary>
        public event Action<bool> ReplayPlayStateChanged;

        /// <summary>进入回放：不做任何联网初始化，隐藏全部操作按钮，只保留右下角回放控制条。</summary>
        private void StartReplay()
        {
            _replayFrames = ReplaySession.Frames;

            // 回放走和牌局内同一套动作队列/动画：先复位动作识别基线与动画状态。
            _gameStarted = true;
            _suppressAudioUntilPlaying = false;
            _initialDealBaselineDone = true;
            _snapshotBaselineReady = false;
            _replayFrame = null;
            _replayHuEffectPlayed = false;
            _actionEpoch++;
            _actionQueue.Clear();
            ClearTableCard();
            ResetMeldRevealState();

            HideReplayControls();
            ApplyImage("_imgBackground", "Replay/Background");
            ApplyImage("_imgDeck", "Replay/DeckIcon", true);
            BuildSpecialCardDisplay();

            if (roomInfoText != null) roomInfoText.text = ReplaySession.Title;

            ShowReplayFrame(0);
            _replayPlaying = true;
            _replayTimer = ReplayFrameSeconds;

            ShowReplayHud();
        }

        /// <summary>
        /// 打开回放控制条：三个按钮全部来自 Assets/Prefabs/UI/Panel_ReplayHud.prefab，
        /// 后期换按钮图只需改预制件。
        /// </summary>
        private void ShowReplayHud()
        {
            if (uiManager == null)
            {
                Debug.LogError("[Table] 未配置 UIManager，无法显示回放控制条");
                return;
            }

            var hud = uiManager.Show<ReplayHudPanel>(this);
            if (hud == null) Debug.LogError("[Table] 未找到回放控制条预制件：UI/Panel_ReplayHud");
        }

        /// <summary>回放推进：上一帧的动作动画播完后按间隔切到下一帧，播完停在最后一帧。</summary>
        private void TickReplay()
        {
            if (!_replayPlaying || _replayFrames == null || _replayFrames.Count == 0) return;

            // 上一帧还在播动画/报牌时先不推进，等牌桌上的动作做完再进下一帧。
            if (_actionRunning || _actionQueue.Count > 0) return;

            _replayTimer -= Time.unscaledDeltaTime;
            if (_replayTimer > 0f) return;

            if (ReplayAtEnd)
            {
                SetReplayPlaying(false);
                return;
            }

            ShowReplayFrame(_replayIndex + 1);
            _replayTimer = ReplayFrameSeconds;
            if (ReplayAtEnd) SetReplayPlaying(false);
        }

        /// <summary>「播放」键：继续播放（播放中或已播完不响应）。</summary>
        public void ReplayResume()
        {
            if (_replayFrames == null || _replayFrames.Count == 0) return;
            if (_replayPlaying || ReplayAtEnd) return;

            _replayTimer = ReplayFrameSeconds;
            SetReplayPlaying(true);
        }

        /// <summary>「暂停」键：停在当前帧。</summary>
        public void ReplayPause()
        {
            if (!_replayPlaying) return;
            SetReplayPlaying(false);
        }

        /// <summary>「快进」键：直接推进到下一帧，播放中则重置等待计时继续播放。</summary>
        public void ReplayFastForward()
        {
            if (_replayFrames == null || _replayFrames.Count == 0) return;
            if (ReplayAtEnd) return;
            ShowReplayFrame(_replayIndex + 1);
            _replayTimer = ReplayFrameSeconds;
            if (ReplayAtEnd) SetReplayPlaying(false);
        }

        /// <summary>「退出」键：清空回放数据并直接回大厅。</summary>
        public void ReplayExit()
        {
            _replayFrames = null;
            _replayPlaying = false;
            ReplaySession.Clear();
            SceneFlow.LoadLobby();
        }

        private void SetReplayPlaying(bool playing)
        {
            if (_replayPlaying == playing) return;
            _replayPlaying = playing;
            ReplayPlayStateChanged?.Invoke(playing);
        }

        /// <summary>隐藏全部操作类节点：回放界面只保留牌桌本身和回放控制条。</summary>
        private void HideReplayControls()
        {
            HideNode(hintButton);
            HideNode(sortButton);
            HideNode(distanceButton);
            HideNode(exitButton);
            HideNode(rulesButton);
            HideNode(voiceButton);
            HideNode(switchButton);
            HideNode(voteButton);
            HideNode(holdTalkButton);
            HideNode(voiceRecordHud);
            HideNodeByName("_trActionBar");
            HideNodeByName("_trRecommendPanel");
            HideHuHintPanel();
            HideNodeByName("_trPlayLine/_trPlayHint");

            // 自己的手牌区只用于胡牌摊牌展示，回放中不允许拖拽出牌。
            if (handView != null)
            {
                var group = handView.GetComponent<CanvasGroup>();
                if (group == null) group = handView.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            if (countdownText != null) countdownText.text = string.Empty;
            if (potText != null) potText.text = string.Empty;
            if (myHandCountText != null) myHandCountText.text = string.Empty;
            if (myScoreText != null) myScoreText.text = string.Empty;
        }

        private static void HideNode(Component node)
        {
            if (node != null) node.gameObject.SetActive(false);
        }

        private void HideNodeByName(string name)
        {
            var node = transform.Find(name);
            if (node != null) node.gameObject.SetActive(false);
        }

        private void ShowReplayFrame(int index)
        {
            if (_replayFrames == null || index < 0 || index >= _replayFrames.Count) return;

            _replayIndex = index;
            _replayFrame = _replayFrames[index];
            if (_replayFrame == null || _replayFrame.Room == null) return;

            // 和牌局内收到推送一样进动作队列：摸牌/出牌/吃碰招的飞牌、文字、音效、特效全部复用牌局内表现。
            RenderRoom(_replayFrame.Room);
        }

        /// <summary>回放帧的牌桌渲染：和牌局内同一套表现（座位、手牌、副露、摊牌、桌面牌、状态文字），只跳过联网相关控件刷新。</summary>
        private void RenderReplayRoom(RoomState room)
        {
            int selfSeat = FindSelfSeat(room);

            for (int view = 0; view < seatViews.Length; view++)
            {
                var seatView = seatViews[view];
                if (seatView == null) continue;

                SeatInfo seat = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, seatViews.Length) == view);
                if (seat != null)
                {
                    seatView.Bind(seat);
                    seatView.SetCurrent(seat.Seat == room.CurrentSeat);
                }
                else
                {
                    seatView.SetEmpty();
                }
            }

            if (roomInfoText != null) roomInfoText.text = ReplaySession.Title;

            // 自己的手牌（回放只有胡牌帧带整手牌）：静态摆好，不播发牌动画、不响应拖拽。
            if (handView != null) handView.ShowStatic(room.MyCards);

            // 结算摊牌沿用正常牌局逻辑：用这一帧的胡牌者与胡牌张。
            _resultWinnerSeat = _replayFrame != null ? _replayFrame.WinnerSeat : -1;
            _resultNoWinner = room.Phase == "finished" && _resultWinnerSeat < 0;

            RenderPlayAreas(room);
            RenderMelds(room);
            RenderRevealedHands(room);
            ApplyReplayTableCard(room);
            RenderRivers(room);

            // 胡牌帧和牌局内一样在赢家位置播一次胡牌特效。
            if (room.Phase == "finished" && _resultWinnerSeat >= 0 && !_replayHuEffectPlayed)
            {
                _replayHuEffectPlayed = true;
                PlaySeatEffect(room, _resultWinnerSeat, "EffectText/EffectHu");
            }
        }

        /// <summary>回放每个帧把桌面牌对齐到这一帧的待响应牌：和牌局内一样放在出牌位并带「打 / 摸」徽标。</summary>
        private void ApplyReplayTableCard(RoomState room)
        {
            if (lastDiscardText != null) lastDiscardText.text = string.Empty;
            EnsureTableSlots();

            if (room.State != 2 || room.Phase == "finished")
            {
                ClearTableCard();
                return;
            }

            var cards = room.LastDiscard;
            bool waiting = cards != null && cards.Count > 0 && (room.Phase == "claiming" || room.DrawAckRequired);
            if (!waiting || cardPrefab == null)
            {
                ClearTableCard();
                return;
            }

            var last = cards[cards.Count - 1];
            int seat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
            var slot = SlotForSeat(room, seat);
            if (slot == null) return;
            bool same = slot.Shown && slot.Seat == seat && slot.Faces.Count == 1 &&
                        SameFace(slot.Faces[0], last) && slot.IsDraw == room.LastCardIsDraw;
            if (!same)
            {
                ClearTableCard();
                ShowTableColumn(room, seat, new List<CardInfo> { last }, room.LastCardIsDraw);
                PresentTableBadge(slot, room.LastCardIsDraw ? "摸" : "打",
                    room.LastCardIsDraw ? DrawBadgeColor : DiscardBadgeColor, false);
            }
            PlaceCountdown(-1);
        }
    }
}
