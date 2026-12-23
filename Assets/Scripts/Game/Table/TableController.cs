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
        private Button _lastSessionButton;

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
        [SerializeField] private Text stateText;
        [SerializeField] private Text myScoreText;
        [SerializeField] private Text myHandCountText;
        [SerializeField] private Text lastDiscardText;

        [Header("音效文字")]
        [Tooltip("播音效时在座位旁显示的浮字：0=自己、1=下家（左）、2=上家（右）")]
        [SerializeField] private Text[] seatSoundTexts = new Text[3];
        [Tooltip("浮字显示多久后隐藏（秒）")]
        [SerializeField] private float seatSoundTextSeconds = 1.5f;
        private float[] _seatSoundHideAt;

        [Header("操作特效")]
        [Tooltip("三个座位的操作特效：0=自己、1=下家（左）、2=上家（右）")]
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

        // 音效状态对比：服务端不推送具体动作，只能按手牌数/牌河/副露的变化识别摸牌、出牌、碰吃杠。
        private bool _audioSnapshotReady;
        private bool _suppressAudioUntilPlaying;
        private long _audioRoomId;
        private int _audioRoundIndex = -1;
        private string _audioPrevPhase = string.Empty;
        private int _audioPrevCurrentSeat = -1;
        private int _audioPrevTableCount;
        private int _audioPrevMyCards;
        private readonly Dictionary<int, int> _audioPrevHandCounts = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _audioPrevMeldCounts = new Dictionary<int, int>();

        // 出牌预演：自己打出的牌先在本地摆进牌河并播完报牌语音，之后的服务器快照再应用。
        // 服务端「有碰必碰」会在同一次结算里就把舍牌取走，不预演的话看不到出牌被取走的过程。
        [Tooltip("出牌后等待多久再应用下一份服务器快照（秒）：先看到牌落到桌面、播完报牌，再看到被碰走")]
        [SerializeField] private float discardPresentSeconds = 1.2f;
        [Tooltip("点「打牌」出牌时，牌从手牌飞到牌河的时间（秒）")]
        [SerializeField] private float discardFlySeconds = 0.32f;
        private readonly List<int> _presentedDiscardIds = new List<int>();
        private int _presentedDiscardSeat = -1;
        private float _presentDiscardUntil;
        private bool _suppressDiscardAudioOnce;
        private RoomState _deferredRoom;
        // 预演所属的房间/局：换房间或换局后的快照不再延后，避免整局开牌被拖住。
        private long _presentedRoomId;
        private int _presentedRoundIndex = -1;

        // 摸牌动画：任何人出牌前先播一次「从牌堆摸一张牌到手牌」。
        // 服务端翻牌放在 last_discard 下发，普通摸牌只能靠手牌数/牌河变化识别，
        // 直接应用快照会变成「牌凭空打出来」，观感很突兀。
        [Tooltip("摸牌动画时长（秒）：从牌堆飞到摸牌者手牌")]
        [SerializeField] private float drawRevealSeconds = 0.5f;
        private bool _drawRevealPlaying;
        private int _drawRevealVersion;
        private bool _drawRevealSnapshotReady;
        private long _drawRevealRoomId;
        private int _drawRevealRoundIndex = -1;
        private int _drawRevealPrevLastDiscardId;
        private readonly Dictionary<int, int> _drawRevealPrevHandCounts = new Dictionary<int, int>();
        private readonly int[] _drawRevealPrevDiscards = new int[3];
        // 已经播过摸牌、但还没看到该座位出牌的标记：同一次摸牌不要重复播。
        private int _drawCreditedSeat = -1;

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
        private readonly List<Button> _activeActionButtons = new List<Button>();
        private readonly List<Button> _quadButtons = new List<Button>();

        private Text _exitButtonText;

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
        [SerializeField] private Vector2 deckPosition = Vector2.zero;
        [SerializeField] private Vector2 lastDiscardTextPosition = new Vector2(0f, -125f);
        [SerializeField] private Vector2 lastDiscardCardPosition = new Vector2(0f, -200f);

        protected virtual void Awake()
        {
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
            EnsureLastSessionButton();
            EnsureActionBar();
            BindHoldTalkButton();
            _voiceHud = voiceRecordHud;
            if (_voiceHud != null) _voiceHud.Hide();
            RenameVoiceButtonToChat();
            BuildSpecialCardDisplay();
            if (readyButton != null) readyButton.onClick.AddListener(OnReadyClicked);
            if (inviteButton != null) inviteButton.onClick.AddListener(OnInviteClicked);
            if (changeTableButton != null) changeTableButton.onClick.AddListener(OnChangeTableClicked);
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
            TableManager.LastSessionUpdated += OnLastSessionUpdated;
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
            TableManager.LastSessionUpdated -= OnLastSessionUpdated;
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

            UpdateVoiceHud();
            RefreshCountdown();
            RefreshVoteCooldown();
            TickVotePanelGrace();
            TickKickVotePanelGrace();
            TickLocationConfirm();
            TickSeatSoundTexts();

            // 出牌预演结束：应用这段时间里挂起的服务器快照（碰/招/吃取走舍牌、下家摸牌等）。
            // 翻牌摸牌动画播放期间先不应用，动画播完再走一次 RenderRoom（其中可能还要再播翻牌动画）。
            if (_deferredRoom != null && !_drawRevealPlaying && _presentDiscardUntil <= Time.unscaledTime)
            {
                var pending = _deferredRoom;
                _deferredRoom = null;
                _presentDiscardUntil = 0f;
                // 不能在这里清 _presentedDiscardIds：预演过的那张牌要留着做去重标记，
                // 否则重新进 RenderRoom 时会被判成「新打出的牌」，形成无限循环预演。
                RenderRoom(pending);
            }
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

            // 换房间/换局：重建翻牌识别基线，正在播的动画作废（避免旧局状态写回）。
            if (room.RoomId != _drawRevealRoomId || room.RoundIndex != _drawRevealRoundIndex)
            {
                _drawRevealRoomId = room.RoomId;
                _drawRevealRoundIndex = room.RoundIndex;
                _drawRevealSnapshotReady = true;
                _drawRevealPlaying = false;
                _drawRevealVersion++;
                _drawCreditedSeat = -1;
                CaptureDrawRevealSnapshot(room);
            }

            // 自己刚打出的牌还在桌面展示：服务器随后推送的「被碰/招/吃走」快照延后应用，
            // 让「出牌 → 报牌 → 牌被取走 → 碰牌语音」按顺序呈现。
            if (_presentDiscardUntil > Time.unscaledTime &&
                room.RoomId == _presentedRoomId && room.RoundIndex == _presentedRoundIndex)
            {
                _deferredRoom = room;
                return;
            }

            // 摸牌动画播放中：先攒着最新快照，动画结束后统一应用。
            if (_drawRevealPlaying)
            {
                _deferredRoom = room;
                return;
            }

            // 别人的牌一打出就被碰/吃/招走：先把牌打到桌面并报牌，再应用快照。
            if (TryPresentTakenDiscard(room)) return;

            // 任何人出牌前先播摸牌：先看到摸牌到手牌，再看到打出的牌（碰/吃等后续操作再往后排）。
            if (TryTakeDrawEvent(room, out int drawSeat, out var drawFace))
            {
                _deferredRoom = room;
                StartDrawReveal(room, drawSeat, drawFace);
                return;
            }

            ApplyRoomRender(room);
        }

        private void ApplyRoomRender(RoomState room)
        {
            _deferredRoom = null;
            _presentDiscardUntil = 0f;
            _presentedDiscardIds.Clear();
            _presentedDiscardSeat = -1;
            RenderRoomInternal(room);
        }

        private void RenderRoomInternal(RoomState room)
        {
            Debug.Log($"[Table] render state={room.State} gameStarted={_gameStarted} phase={room.Phase} hand={room.MyCards.Count} seats={room.Seats.Count} handView={(handView != null)}");
            // 行牌阶段必须已收到 GameStartEvent；等待/局间则重置，下一局重新等待服务器推送
            if (room.State != 2) _gameStarted = false;

            // 邀请只在“从未开局”的准备阶段显示：换房间时重置，只要开过局（含第一局结束）就不再出现。
            if (room.RoomId != _inviteRoomId)
            {
                _inviteRoomId = room.RoomId;
                _everStarted = false;
            }
            if (room.State == 2 || room.State == 3) _everStarted = true;

            // 读取服务端绝对截止时间，行牌/声明/响应阶段都显示倒计时
            RefreshCountdown();

            if (roomInfoText != null)
            {
                string competition = string.IsNullOrEmpty(room.CompetitionId) ? string.Empty : $" · 比赛 {room.CompetitionId}";
                // 匹配房不展示房间号和局数，只有创建房间（含训练房）展示
                roomInfoText.text = room.Matchmaking
                    ? $"底分 {room.BaseScore}{competition}"
                    : $"房间 {room.RoomId} · 底分 {room.BaseScore} · 第 {room.RoundIndex}/{room.TotalRounds} 局{competition}";
            }
            if (potText != null)
                potText.text = room.WallRemain > 0 ? $"余牌 {room.WallRemain}" : string.Empty;

            // 服务端 players 含全部玩家；显示位固定以自己为 0 号（最下方），其他人按座位顺序环绕。
            int selfSeat = FindSelfSeat(room);
            bool hasActiveSeat = room.State == 2 && (room.Phase == "playing" || room.Phase == "claiming");
            for (int view = 0; view < seatViews.Length; view++)
            {
                if (seatViews[view] == null) continue;
                SeatInfo seat = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, seatViews.Length) == view);
                if (seat != null)
                {
                    seatViews[view].Bind(seat);
                    // 当前操作玩家头像显示呼吸框
                    seatViews[view].SetCurrent(hasActiveSeat && seat.Seat == room.CurrentSeat);
                }
                else
                {
                    seatViews[view].SetEmpty();
                }
            }

            RefreshProfileText(room);

            if (handView != null) handView.ApplyCards(room.MyCards);
            ApplyRecommendation(room);

            if (stateText != null)
                stateText.text = AppendRecommendation(room, BuildStateText(room));

            RefreshReadyButton(room);
            RefreshLastSessionButton(room);
            RefreshInviteButton(room);
            RefreshChangeTableButton(room);
            RefreshVoteButton(room);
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
            UpdateAudioStateDiff(room);
            CaptureDrawRevealSnapshot(room);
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
                HideSeatSoundTexts();
                ResetMeldRevealState();
                CaptureAudioSnapshot(room);
                return;
            }

            bool inGame = room.State == 2 && _gameStarted;
            // 开局后的第一份真正的行牌快照只用来建立基线，响铃交给洗牌/发牌音效。
            bool suppressDiff = inGame && _suppressAudioUntilPlaying;
            bool roundPhase = room.Phase == "playing" || room.Phase == "claiming" || room.Phase == "declaring";

            if (inGame)
            {
                if (!suppressDiff)
                {
                    PlayDrawIfNeeded(room);
                    if (room.TableCards.Count > _audioPrevTableCount)
                    {
                        // 出牌预演时已经播过这张牌的报牌，同一张牌不再重复。
                        if (_suppressDiscardAudioOnce) _suppressDiscardAudioOnce = false;
                        else PlayDiscardAudio(room);
                    }
                    PlayMeldSounds(room);
                }

                PlayTurnIfNeeded(room, suppressDiff && room.Phase == "playing");
                if (suppressDiff && roundPhase) _suppressAudioUntilPlaying = false;
            }

            CaptureAudioSnapshot(room);
            _suppressDiscardAudioOnce = false;
        }

        private void CaptureAudioSnapshot(RoomState room)
        {
            _audioPrevPhase = room.Phase ?? string.Empty;
            _audioPrevCurrentSeat = room.CurrentSeat;
            _audioPrevTableCount = room.TableCards.Count;
            _audioPrevMyCards = room.MyCards.Count;

            _audioPrevHandCounts.Clear();
            _audioPrevMeldCounts.Clear();
            foreach (var seat in room.Seats)
            {
                _audioPrevHandCounts[seat.Seat] = seat.CardCount;
                _audioPrevMeldCounts[seat.Seat] = seat.Melds.Count;
            }
        }

        private void PlayDrawIfNeeded(RoomState room)
        {
            int selfSeat = FindSelfSeat(room);
            bool drew = room.MyCards.Count > _audioPrevMyCards;
            if (drew) ShowSeatSoundText(room, selfSeat, "摸牌");
            foreach (var seat in room.Seats)
            {
                if (_audioPrevHandCounts.TryGetValue(seat.Seat, out int previous) && seat.CardCount > previous)
                {
                    drew = true;
                    if (seat.Seat != selfSeat) ShowSeatSoundText(room, seat.Seat, "摸牌");
                }
            }
            if (drew) GameAudio.PlayDraw();
        }

        /// <summary>出牌音效 + 报牌语音：报牌下标 1~10 为小一~小十、11~20 为大一~大十。</summary>
        private void PlayDiscardAudio(RoomState room)
        {
            int voice = 0;
            string cardText = null;
            if (room.TableCards.Count > 0)
            {
                var card = ChangPaiCard.GetById(room.TableCards[room.TableCards.Count - 1]);
                if (card != null && ChangPaiCard.TryFrom(card, out var model))
                {
                    voice = model.Case == ChangPaiCase.Large ? 10 + (int)model.Rank : (int)model.Rank;
                    cardText = (model.Case == ChangPaiCase.Large ? "打大" : "打小") + model.Text;
                }
            }
            if (cardText != null) ShowSeatSoundText(room, room.LastDiscardSeat, cardText);
            GameAudio.PlayDiscard(voice);
        }

        /// <summary>本回合新增的副露：垅/招/碰/吃分别播放。</summary>
        private void PlayMeldSounds(RoomState room)
        {
            bool zhao = false;
            bool longKan = false;
            bool peng = false;
            bool chi = false;

            foreach (var seat in room.Seats)
            {
                int previous = _audioPrevMeldCounts.TryGetValue(seat.Seat, out int count) ? count : 0;
                if (seat.Melds.Count <= previous) continue;

                for (int i = previous; i < seat.Melds.Count; i++)
                {
                    switch ((Api.MeldKind)seat.Melds[i].Kind)
                    {
                        case Api.MeldKind.MeldZhao:
                            zhao = true;
                            ShowSeatSoundText(room, seat.Seat, "招");
                            break;
                        case Api.MeldKind.MeldLong:
                            longKan = true;
                            ShowSeatSoundText(room, seat.Seat, "垅");
                            break;
                        case Api.MeldKind.MeldPeng:
                            peng = true;
                            ShowSeatSoundText(room, seat.Seat, "碰");
                            break;
                        case Api.MeldKind.MeldChi:
                            chi = true;
                            ShowSeatSoundText(room, seat.Seat, "吃");
                            break;
                    }
                }
            }

            if (longKan) GameAudio.PlayGang(true);
            else if (zhao) GameAudio.PlayGang();
            else if (peng) GameAudio.PlayPeng();
            else if (chi) GameAudio.PlayChi();
        }

        /// <summary>行牌阶段轮到自己时播放提示音；force 用于开局后的第一份快照。</summary>
        private void PlayTurnIfNeeded(RoomState room, bool force)
        {
            if (room.Phase != "playing" || room.CurrentSeat != FindSelfSeat(room)) return;

            bool entered = force || _audioPrevPhase != "playing" || _audioPrevCurrentSeat != room.CurrentSeat;
            if (entered) GameAudio.PlayTurn();
        }

        /// <summary>在座位旁浮出音效文字，方便自测时确认是哪一家在播报。</summary>
        private void ShowSeatSoundText(RoomState room, int seat, string text)
        {
            if (room == null || seat < 0 || string.IsNullOrEmpty(text)) return;
            if (seatSoundTexts == null || seatSoundTexts.Length == 0) return;

            int view = SeatToViewIndex(seat, FindSelfSeat(room), seatSoundTexts.Length);
            if (view < 0 || view >= seatSoundTexts.Length) return;

            var label = seatSoundTexts[view];
            if (label == null) return;

            EnsureSeatSoundHideAt();
            label.text = text;
            label.gameObject.SetActive(true);
            _seatSoundHideAt[view] = Time.unscaledTime + Mathf.Max(0.1f, seatSoundTextSeconds);
        }

        /// <summary>浮字到时后隐藏。</summary>
        private void TickSeatSoundTexts()
        {
            if (seatSoundTexts == null) return;
            EnsureSeatSoundHideAt();

            float now = Time.unscaledTime;
            for (int i = 0; i < seatSoundTexts.Length; i++)
            {
                var label = seatSoundTexts[i];
                if (label == null || !label.gameObject.activeSelf) continue;
                if (now < _seatSoundHideAt[i]) continue;
                label.text = string.Empty;
                label.gameObject.SetActive(false);
            }
        }

        /// <summary>换房间/换局时清空浮字，避免上一局的文字残留。</summary>
        private void HideSeatSoundTexts()
        {
            if (seatSoundTexts == null) return;
            EnsureSeatSoundHideAt();

            for (int i = 0; i < seatSoundTexts.Length; i++)
            {
                var label = seatSoundTexts[i];
                if (label == null) continue;
                label.text = string.Empty;
                label.gameObject.SetActive(false);
                _seatSoundHideAt[i] = 0f;
            }
        }

        private void EnsureSeatSoundHideAt()
        {
            if (_seatSoundHideAt == null || _seatSoundHideAt.Length != seatSoundTexts.Length)
                _seatSoundHideAt = new float[seatSoundTexts.Length];
        }

        /// <summary>副露动作对应的特效贴图名。</summary>
        private static string MeldEffectKey(int kind)
        {
            switch ((Api.MeldKind)kind)
            {
                case Api.MeldKind.MeldPeng: return "peng";
                case Api.MeldKind.MeldChi: return "chi";
                case Api.MeldKind.MeldZhao: return "zhao";
                case Api.MeldKind.MeldLong: return "long";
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

        /// <summary>把特效图放在该座位副露区正中，做一次「弹出 → 停留 → 淡出」，播完隐藏。</summary>
        private IEnumerator SeatEffectRoutine(int view, string key, float seconds)
        {
            if (seatEffectImages == null || view < 0 || view >= seatEffectImages.Length) yield break;

            var image = seatEffectImages[view];
            var sprite = string.IsNullOrEmpty(key) ? null : Resources.Load<Sprite>("Effects/Operate/" + key);
            if (image == null || sprite == null) yield break;

            image.sprite = sprite;
            image.gameObject.SetActive(true);
            var rect = image.rectTransform;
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
        }

        /// <summary>新副露：先播特效，播完再把牌放上桌并做「由大到小」的入场。</summary>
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

            var current = TableManager.Room;
            if (current != null) RenderMelds(current);
            yield return StartCoroutine(PopInMeldColumns(view, from));
        }

        /// <summary>新放上桌的副露列做一次缩放：从大到小落位。</summary>
        private IEnumerator PopInMeldColumns(int view, int fromColumn)
        {
            if (meldRoots == null || view < 0 || view >= meldRoots.Length) yield break;
            var root = meldRoots[view];
            if (root == null) yield break;

            var cards = new List<RectTransform>();
            var bases = new List<Vector3>();
            string prefix = $"Meld_{view}_";
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (!child.name.StartsWith(prefix)) continue;
                var parts = child.name.Split('_');
                if (parts.Length < 4 || !int.TryParse(parts[2], out int column) || column < fromColumn) continue;
                var rect = (RectTransform)child;
                cards.Add(rect);
                bases.Add(rect.localScale);
            }
            if (cards.Count == 0) yield break;

            const float duration = 0.2f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float s = Mathf.Lerp(2.4f, 1f, Mathf.Clamp01(t / duration));
                for (int i = 0; i < cards.Count; i++)
                {
                    if (cards[i] == null) continue;
                    cards[i].localScale = bases[i] * s;
                }
                yield return null;
            }
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] != null) cards[i].localScale = bases[i];
            }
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

        /// <summary>只保留等待响应的牌（最后出牌）展示。</summary>
        private void BuildSpecialCardDisplay()
        {
            var deck = transform.Find("_trDeckRoot") as RectTransform;
            if (deck != null) deck.anchoredPosition = deckPosition;

            if (lastDiscardText != null)
                lastDiscardText.rectTransform.anchoredPosition = lastDiscardTextPosition;
            if (lastDiscardRoot != null)
                lastDiscardRoot.anchoredPosition = lastDiscardCardPosition;
        }

        private string BuildStateText(RoomState room)
        {
            if (room.State == 1) return "等待玩家准备";
            if (room.State == 3) return "本局结束，等待准备下一局";
            if (!_gameStarted) return "等待开局...";

            string phase = room.Phase;
            if (room.Declaring)
            {
                int selfSeat = FindSelfSeat(room);
                var self = room.Seats.Find(s => s.Seat == selfSeat);
                bool canRespond = room.SelfCanDeclareBao && (self == null || !self.DeclareResponded);
                // dealer_bao：庄家首舍后补爆确认，只有庄家本人要表态。
                if (phase == "dealer_bao")
                    return canRespond ? "可以补爆：点「爆牌」，不爆点「过」" : "等待庄家确认补爆";
                if (canRespond)
                    return "可以爆牌：点「爆牌」，不爆点「过」";
                return "等待其他玩家声明爆牌";
            }

            if (phase == "claiming")
            {
                var opts = room.ClaimOptions;
                if (opts != null && opts.MustClaim) return "必须响应：胡/碰/招";
                if (opts != null && opts.Any) return "轮到你响应：胡/碰/招/吃/过";
                return "等待其他玩家响应";
            }
            if (room.DrawAckRequired)
            {
                var opts = room.ClaimOptions;
                if (opts != null && opts.MustClaim) return "必须响应：胡/碰/招";
                if (opts != null && opts.Any) return "翻牌可操作：胡/碰/招/吃/过";
                return "翻牌后请选择操作";
            }
            if (phase == "finished") return "本局结束";

            return room.CurrentSeat == FindSelfSeat(room) ? "轮到你出牌" : "等待其他玩家出牌";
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

        /// <summary>
        /// 服务端座位号 → 牌桌显示位：自己固定在 0（最下方），其他人按 seat 顺序环绕排布。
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
            // 新一局开始：上一局的手牌公示到此为止。
            ClearRevealedHands();

            _gameStarted = true;
            _everStarted = true;
            // 开局后不再允许踢人投票，按钮立刻隐藏，不等下一次房间快照。
            if (voteButton != null) voteButton.gameObject.SetActive(false);
            // 开局后的第一份行牌快照建立音效基线，避免把发牌当成摸牌。
            _suppressAudioUntilPlaying = true;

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
        /// <summary>min 档牌面原始宽高（32×39），显示时 1:1 不缩放。</summary>
        private const float MinCardWidth = 32f;
        private const float MinCardHeight = 39f;
        /// <summary>min 档牌面的高宽比，按它反推牌节点高度，图片不会被拉伸。</summary>
        private const float MinCardAspect = MinCardHeight / MinCardWidth;

        /// <summary>渲染 3 个座位的牌河：清空重绘，按 TableCards + PlayedSeatMap 分组。</summary>
        private void RenderPlayAreas(RoomState room)
        {
            if (room == null || cardPrefab == null) return;

            ClearCards(playAreaRoots);

            var bySeat = new List<int>[playAreaRoots.Length];
            for (int i = 0; i < bySeat.Length; i++) bySeat[i] = new List<int>();

            int selfSeat = FindSelfSeat(room);
            foreach (var cardId in room.TableCards)
            {
                if (cardId <= 0) continue;
                if (room.GetPlayedSeatMap().TryGetValue(cardId, out int seat))
                {
                    int view = SeatToViewIndex(seat, selfSeat, bySeat.Length);
                    if (view >= 0 && view < bySeat.Length) bySeat[view].Add(cardId);
                }
            }

            // 本地预演中的出牌：服务器快照还没应用，先把刚打出的牌放进自己的牌河。
            if (_presentedDiscardIds.Count > 0)
            {
                int view = SeatToViewIndex(_presentedDiscardSeat, selfSeat, bySeat.Length);
                if (view >= 0 && view < bySeat.Length) bySeat[view].AddRange(_presentedDiscardIds);
            }

            for (int seat = 0; seat < playAreaRoots.Length; seat++)
            {
                var root = playAreaRoots[seat];
                if (root == null) continue;
                var ids = bySeat[seat];
                if (ids.Count == 0) continue;

                int count = ids.Count;
                float containerWidth = root.rect.width > 10f ? root.rect.width : 260f;
                float spacing = count <= 1 ? 0f : Mathf.Min(PlayAreaCardMaxSpacing, (containerWidth - MinCardWidth) / (count - 1f));
                float center = (count - 1) * 0.5f;
                // 补偿牌河节点的父级缩放，左右两侧牌面保持完全一致。
                float parentScale = Mathf.Max(0.0001f, Mathf.Abs(root.lossyScale.x));

                for (int i = 0; i < count; i++)
                {
                    var info = ChangPaiCard.GetById(ids[i]);
                    if (info == null) continue;

                    var clone = Instantiate(cardPrefab, root);
                    clone.name = $"PlayedCard_{info.Id}";

                    var rect = clone.Rect;
                    float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);
                    rect.sizeDelta = new Vector2(prefabWidth, prefabWidth * MinCardAspect);
                    float cardScale = MinCardWidth / prefabWidth / parentScale;

                    clone.SetFaceSize(CardView.FaceSize.Min);
                    clone.Bind(info);
                    DisableInteraction(clone);

                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.anchorMin = new Vector2(0.5f, 0.5f);
                    rect.anchorMax = new Vector2(0.5f, 0.5f);
                    rect.anchoredPosition = new Vector2((i - center) * spacing, 0f);
                    rect.localScale = new Vector3(cardScale, cardScale, 1f);
                }
            }
        }

        /// <summary>副露牌宽（min 档原始宽度）。</summary>
        private const float MeldCardWidth = MinCardWidth;
        /// <summary>同一副露内上下两张的间距（略小于牌高，保持叠压）。</summary>
        private const float MeldRowStep = 30f;
        /// <summary>多个副露之间的横向间距。</summary>
        private const float MeldColumnStep = 36f;

        /// <summary>
        /// 渲染每个座位已亮出的副露：竖着摆，每个副露一列、列内自上而下叠牌，多列从左往右。
        /// 垅（暗四张）是「三张牌背 + 最上面一张牌面」，招/碰/吃全部亮牌面。
        /// </summary>
        private void RenderMelds(RoomState room)
        {
            if (room == null || cardPrefab == null) return;
            ClearCards(meldRoots);

            int selfSeat = FindSelfSeat(room);

            // 进入牌桌/新一局后的第一帧记一次基线（这时通常还没有副露），
            // 之后的每一次副露都算新增，都会播特效；中途进桌则不会补播已有副露。
            if (_meldBaselinePending)
            {
                _meldBaselinePending = false;
                for (int view = 0; view < meldRoots.Length; view++)
                {
                    var seat = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, meldRoots.Length) == view);
                    int count = 0;
                    if (seat != null)
                    {
                        foreach (var meld in seat.Melds)
                            if (meld.Cards != null && meld.Cards.Count > 0) count++;
                    }
                    _meldShownCount[view] = count;
                }
            }

            for (int view = 0; view < meldRoots.Length; view++)
            {
                var root = meldRoots[view];
                if (root == null) continue;

                var seatInfo = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, meldRoots.Length) == view);
                if (seatInfo == null || seatInfo.Melds.Count == 0) continue;

                var columns = new List<MeldInfo>();
                foreach (var meld in seatInfo.Melds)
                {
                    if (meld.Cards != null && meld.Cards.Count > 0) columns.Add(meld);
                }
                if (columns.Count == 0) continue;

                // 多出来的副露先播特效，播完再上桌
                if (_meldShownCount[view] > columns.Count) _meldShownCount[view] = columns.Count;
                int shown = Mathf.Clamp(_meldShownCount[view], 0, columns.Count);
                if (columns.Count > shown && !_meldRevealPending[view])
                    StartCoroutine(RevealMeldRoutine(room, view, shown, columns.Count));

                float totalWidth = (columns.Count - 1) * MeldColumnStep + MeldCardWidth;
                float startX = (root.rect.width - totalWidth) * 0.5f;

                for (int column = 0; column < shown; column++)
                {
                    var meld = columns[column];
                    // 垅是暗四张：只亮最上面那张，其余盖牌背。
                    bool concealed = meld.Kind == (int)Api.MeldKind.MeldLong;

                    for (int row = 0; row < meld.Cards.Count; row++)
                    {
                        var clone = Instantiate(cardPrefab, root);
                        clone.name = $"Meld_{view}_{column}_{row}";

                        var rect = clone.Rect;
                        float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);
                        rect.sizeDelta = new Vector2(prefabWidth, prefabWidth * MinCardAspect);

                        clone.SetFaceSize(CardView.FaceSize.Min);
                        clone.Bind(meld.Cards[row]);
                        DisableInteraction(clone);

                        rect.anchorMin = new Vector2(0f, 1f);
                        rect.anchorMax = new Vector2(0f, 1f);
                        rect.pivot = new Vector2(0f, 1f);
                        rect.anchoredPosition = new Vector2(startX + column * MeldColumnStep, -row * MeldRowStep);
                        rect.localScale = Vector3.one * (MeldCardWidth / prefabWidth);

                        if (concealed && row > 0) clone.SetFaceUp(false);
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
                    view.ShowStatic(null);
                    continue;
                }

                var cards = new List<CardInfo>(cached);
                cards.Sort((a, b) => a.Suit != b.Suit ? a.Suit - b.Suit : a.Rank - b.Rank);
                view.ShowStatic(cards);
            }
        }

        /// <summary>清空公示手牌缓存并隐藏摊牌手牌（新一局开始时调用）。</summary>
        private void ClearRevealedHands()
        {
            _revealedHandCache.Clear();
            _revealedHandRoomId = 0;
            HideRevealedHands();
        }

        private void HideRevealedHands()
        {
            if (opponentHandViews == null) return;
            foreach (var view in opponentHandViews)
                if (view != null) view.ShowStatic(null);
        }

        /// <summary>渲染中间最后出牌/翻牌。</summary>
        private void RenderLastDiscard(RoomState room)
        {
            if (room == null || cardPrefab == null || lastDiscardRoot == null) return;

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
                    var player = room.Seats.Find(s => s.Seat == room.LastDiscardSeat);
                    lastDiscardText.text = player != null
                        ? $"最后出牌 · {player.Nickname}"
                        : "最后出牌";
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

        /// <summary>牌堆节点（预制件里的 _trDeckRoot），翻牌动画从它的位置摸牌。</summary>
        private RectTransform DeckRoot
        {
            get
            {
                if (_deckRoot == null) _deckRoot = transform.Find("_trDeckRoot") as RectTransform;
                return _deckRoot;
            }
        }

        /// <summary>last_discard 里的翻牌；没有时返回 null。</summary>
        private static CardInfo LastDiscardCard(RoomState room)
        {
            if (room == null || room.LastDiscard == null || room.LastDiscard.Count == 0) return null;
            return room.LastDiscard[room.LastDiscard.Count - 1];
        }

        /// <summary>
        /// 找出这份快照里「谁刚摸了一张牌」，用于在出牌前先播摸牌动画：
        /// 1) 翻牌：last_discard 是刚摸出的那张牌（牌面可见）；
        /// 2) 手牌数增加：自己或对手摸牌；
        /// 3) 对手牌河多了一张牌：出牌前一定先摸牌，补一次摸牌动作。
        /// </summary>
        private bool TryTakeDrawEvent(RoomState room, out int seat, out CardInfo face)
        {
            seat = -1;
            face = null;
            if (room == null || !_gameStarted || room.State != 2) return false;
            if (!_drawRevealSnapshotReady) return false;
            if (cardPrefab == null || DeckRoot == null) return false;

            // 1) 翻牌：同一张牌的后续快照（响应、碰吃结算）不再重复播。
            if (room.LastCardIsDraw)
            {
                var card = LastDiscardCard(room);
                if (card != null && card.Id != 0 && card.Id != _drawRevealPrevLastDiscardId &&
                    !_presentedDiscardIds.Contains(card.Id))
                {
                    int drawSeat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
                    if (HandTargetOf(room, drawSeat) != null)
                    {
                        seat = drawSeat;
                        face = card;
                        _drawCreditedSeat = drawSeat;
                        return true;
                    }
                }
            }

            // 2) 手牌数增加：摸牌（自己摸牌后也要先看到牌进手牌，再出牌）。
            foreach (var s in room.Seats)
            {
                if (!_drawRevealPrevHandCounts.TryGetValue(s.Seat, out int previous)) continue;
                if (s.CardCount <= previous) continue;
                if (HandTargetOf(room, s.Seat) == null) continue;
                seat = s.Seat;
                _drawCreditedSeat = s.Seat;
                return true;
            }

            // 3) 对手又打出一张牌：自己的出牌另有出牌预演，这里只补对手的摸牌动作。
            int selfSeat = FindSelfSeat(room);
            var counts = new int[3];
            CountSeatDiscards(room, counts);
            for (int i = 0; i < counts.Length; i++)
            {
                if (i == selfSeat) continue;
                if (counts[i] <= _drawRevealPrevDiscards[i]) continue;
                // 这张牌是刚播过摸牌的那次摸出来的，不再重复播摸牌。
                if (i == _drawCreditedSeat)
                {
                    _drawCreditedSeat = -1;
                    continue;
                }
                if (HandTargetOf(room, i) == null) continue;
                seat = i;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 别人刚打出的牌在同一份快照里就被碰/吃/招走了（牌已经不在牌河里）：
        /// 先把这张牌打到牌桌上、播报牌语音，再应用快照让它被取走。
        /// </summary>
        private bool TryPresentTakenDiscard(RoomState room)
        {
            if (room == null || !_gameStarted || room.State != 2) return false;
            if (!_drawRevealSnapshotReady || cardPrefab == null) return false;

            var card = LastDiscardCard(room);
            if (card == null || card.Id == 0) return false;
            // 这张牌此前已经展示过（普通出牌、翻牌或已预演），不重复。
            if (card.Id == _drawRevealPrevLastDiscardId) return false;
            // 已经预演过（比如预演期间又收到同一份快照），不重复播。
            if (_presentedDiscardIds.Contains(card.Id)) return false;
            // 还在牌河里：正常渲染即可，等它被取走时再处理。
            if (room.TableCards.Contains(card.Id)) return false;

            int seat = room.LastDiscardSeat >= 0 ? room.LastDiscardSeat : room.CurrentSeat;
            // 自己的出牌另有本地预演，这里只补别人的。
            if (seat == FindSelfSeat(room)) return false;
            if (HandTargetOf(room, seat) == null) return false;
            if (playAreaRoots == null || playAreaRoots.Length == 0) return false;

            var index = SeatToViewIndex(seat, FindSelfSeat(room), playAreaRoots.Length);
            if (index < 0 || index >= playAreaRoots.Length || playAreaRoots[index] == null) return false;

            _deferredRoom = room;
            PresentOpponentDiscard(room, seat, card);
            return true;
        }

        /// <summary>按座位统计牌河里的出牌数量。</summary>
        private static void CountSeatDiscards(RoomState room, int[] counts)
        {
            for (int i = 0; i < counts.Length; i++) counts[i] = 0;
            if (room == null) return;

            var map = room.GetPlayedSeatMap();
            foreach (var id in room.TableCards)
            {
                if (id <= 0) continue;
                if (map.TryGetValue(id, out int seat) && seat >= 0 && seat < counts.Length) counts[seat]++;
            }
        }

        /// <summary>记录已应用快照的摸牌状态，用作下一次比较的基线。</summary>
        private void CaptureDrawRevealSnapshot(RoomState room)
        {
            var card = LastDiscardCard(room);
            _drawRevealSnapshotReady = room != null;
            _drawRevealPrevLastDiscardId = card != null ? card.Id : 0;

            _drawRevealPrevHandCounts.Clear();
            if (room != null)
            {
                foreach (var seat in room.Seats)
                    _drawRevealPrevHandCounts[seat.Seat] = seat.CardCount;
            }

            CountSeatDiscards(room, _drawRevealPrevDiscards);
        }

        private void StartDrawReveal(RoomState room, int seat, CardInfo face)
        {
            // 先把这份快照记为已处理：快照要等动画播完才应用，不推进基线的话
            // 每帧都会判定成「又摸牌了」，导致动画一直重播。
            CaptureDrawRevealSnapshot(room);

            _drawRevealVersion++;
            _drawRevealPlaying = true;
            StartCoroutine(DrawRevealRoutine(room, seat, face, _drawRevealVersion));
        }

        /// <summary>摸牌动画：一张牌从牌堆飞到摸牌者的手牌区，播完由 Update 应用挂起的快照。</summary>
        private IEnumerator DrawRevealRoutine(RoomState room, int seat, CardInfo face, int version)
        {
            var deck = DeckRoot;
            var target = HandTargetOf(room, seat);

            CardView clone = null;
            float baseScale = 1f;
            if (cardPrefab != null && deck != null && target != null)
            {
                clone = Instantiate(cardPrefab, transform);
                clone.name = "_drawRevealTemp";
                var rect = clone.Rect;
                float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);
                baseScale = MinCardWidth / prefabWidth;
                rect.sizeDelta = new Vector2(prefabWidth, prefabWidth * MinCardAspect);
                clone.SetFaceSize(CardView.FaceSize.Min);
                clone.Bind(face);
                // 普通摸牌对别人是不可见的，只给翻牌看牌面。
                if (face == null) clone.SetFaceUp(false);
                DisableInteraction(clone);

                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.position = deck.position;
                rect.localScale = Vector3.one * (baseScale * 1.2f);
            }

            if (clone == null)
            {
                // 动画没播出来也要把基线推进，否则这份快照会一直被挂起。
                CaptureDrawRevealSnapshot(room);
                if (_drawRevealVersion == version) _drawRevealPlaying = false;
                yield break;
            }

            Vector3 from = deck.position;
            Vector3 to = HandCardPoint(target);
            float duration = Mathf.Max(0.05f, drawRevealSeconds);
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / duration);
                if (_drawRevealVersion != version) break;

                float ease = 1f - (1f - k) * (1f - k);
                var pos = Vector3.LerpUnclamped(from, to, ease);
                // 中途略微抬起，像真的从桌面摸起来
                pos.y += Mathf.Sin(k * Mathf.PI) * 26f;

                var rect = clone.Rect;
                rect.position = pos;
                float scale = baseScale * Mathf.Lerp(1.2f, 0.92f, ease);
                rect.localScale = new Vector3(scale, scale, 1f);
                rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI) * -10f);
                yield return null;
            }

            if (clone != null) Destroy(clone.gameObject);
            if (_drawRevealVersion == version) _drawRevealPlaying = false;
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

        private static string AppendRecommendation(RoomState room, string text)
        {
            var rec = room != null ? room.Recommendation : null;
            if (rec == null || string.IsNullOrEmpty(rec.Action)) return text;

            string label = RecommendationLabel(rec);
            return string.IsNullOrEmpty(label) ? text : text + " · 推荐：" + label;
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

        /// <summary>预制件没有准备按钮时，运行时创建一个（等待开局阶段显示）。</summary>
        private void EnsureReadyButton()
        {
            if (readyButton != null) return;

            var go = new GameObject("_btnReady", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            // 排到 UI 弹窗层之前，避免准备按钮盖在规则/退出等弹窗上面
            var uiRoot = transform.Find("UI");
            if (uiRoot != null) rect.SetSiblingIndex(uiRoot.GetSiblingIndex());
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = inviteButton != null ? new Vector2(175f, -180f) : new Vector2(0f, -180f);
            rect.sizeDelta = new Vector2(320f, 110f);

            var image = go.GetComponent<Image>();
            image.color = new Color32(0xDE, 0xBE, 0x69, 0xFF);
            image.raycastTarget = true;

            readyButton = go.AddComponent<Button>();
            readyButton.targetGraphic = image;
            readyButton.transition = Selectable.Transition.ColorTint;

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var textRect = (RectTransform)textGo.transform;
            textRect.SetParent(rect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            _readyButtonText = textGo.GetComponent<Text>();
            _readyButtonText.font = UiFont.Default;
            _readyButtonText.text = "准备";
            _readyButtonText.fontSize = 40;
            _readyButtonText.fontStyle = FontStyle.Bold;
            _readyButtonText.color = new Color32(0x3A, 0x2E, 0x10, 0xFF);
            _readyButtonText.alignment = TextAnchor.MiddleCenter;
            _readyButtonText.raycastTarget = false;

            go.SetActive(false);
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

        // ============================== 上场战绩 ==============================

        /// <summary>局间/等待阶段在准备按钮旁显示「上场战绩」，回看最近一场场结算。</summary>
        private void EnsureLastSessionButton()
        {
            if (_lastSessionButton != null) return;

            float x = inviteButton != null ? -175f : -300f;
            var button = RuntimeUi.CreateButton("_btnLastSession", transform, "上场战绩", 28,
                new Vector2(260f, 110f), new Vector2(x, -180f), OnLastSessionClicked, RuntimeUi.ButtonColor);

            var rect = (RectTransform)button.transform;
            // 排到 UI 弹窗层之前，避免按钮盖在弹窗上面
            var uiRoot = transform.Find("UI");
            if (uiRoot != null) rect.SetSiblingIndex(uiRoot.GetSiblingIndex());

            button.gameObject.SetActive(false);
            _lastSessionButton = button;
        }

        private void RefreshLastSessionButton(RoomState room)
        {
            if (_lastSessionButton == null) return;
            bool show = room != null && (room.State == 1 || room.State == 3) && TableManager.LastSession != null;
            _lastSessionButton.gameObject.SetActive(show);
        }

        private void OnLastSessionUpdated()
        {
            RefreshLastSessionButton(TableManager.Room);
        }

        private void OnLastSessionClicked()
        {
            ShowSessionResult(TableManager.LastSession);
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

        /// <summary>邀请/准备/换桌/上场战绩同一条居中对齐；3 个及以上时统一缩小。</summary>
        private void LayoutPrepButtons()
        {
            var buttons = new List<Button>(4);
            if (inviteButton != null && inviteButton.gameObject.activeSelf) buttons.Add(inviteButton);
            if (readyButton != null && readyButton.gameObject.activeSelf) buttons.Add(readyButton);
            if (changeTableButton != null && changeTableButton.gameObject.activeSelf) buttons.Add(changeTableButton);
            if (_lastSessionButton != null && _lastSessionButton.gameObject.activeSelf) buttons.Add(_lastSessionButton);

            int count = buttons.Count;
            if (count == 0) return;

            float width, height, gap;
            if (count <= 2)
            {
                width = 320f;
                height = 110f;
                gap = 30f;
            }
            else if (count == 3)
            {
                width = 272f;
                height = 94f;
                gap = 18f;
            }
            else
            {
                width = 240f;
                height = 84f;
                gap = 12f;
            }

            float step = width + gap;
            for (int i = 0; i < count; i++)
            {
                var rect = (RectTransform)buttons[i].transform;
                rect.sizeDelta = new Vector2(width, height);
                rect.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * step, -180f);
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

            PlayResultAudio(result, TableManager.Room);

            if (uiManager == null) return;

            var room = TableManager.Room;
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
                    ShowSeatSoundText(room, result.WinnerSeat, "自摸");
                    PlaySeatEffect(room, result.WinnerSeat, "hu");
                }
                else
                {
                    GameAudio.PlayHu();
                    ShowSeatSoundText(room, result.WinnerSeat, "胡");
                    PlaySeatEffect(room, result.WinnerSeat, "hu");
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

            if (_pendingSession == null || uiManager == null) return;
            if (uiManager.OpenCount > 0) return;

            var pending = _pendingSession;
            _pendingSession = null;
            ShowSessionResult(pending);
        }

        /// <summary>收到场结算：非中断场自动弹窗；已有弹窗时排队，关闭后再弹（与 H5 一致）。</summary>
        private void OnSessionResultReceived(Api.SessionResult result)
        {
            if (result == null) return;
            // 中途终止的场由随后的房间关闭流程统一展示，避免重复弹窗。
            if (result.Aborted) return;
            if (uiManager == null) return;

            if (uiManager.OpenCount > 0)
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
            uiManager.Show<SessionResultPanel>(result);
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

            handView.ArrangeRandomly();
            AppBootstrap.ShowToast("已理牌");
        }

        /// <summary>手牌拖到出牌区松手后出牌。</summary>
        private void OnCardDraggedToPlay(List<CardInfo> cards)
        {
            if (cards == null || cards.Count == 0) return;

            var room = TableManager.Room;
            if (room != null && room.Declaring)
            {
                ShowInvalidOperation("请先完成爆牌声明");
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

            PresentSelfDiscard(room, ids, handAlreadyRemoved);
            TableReq.PlayCards(room, ids, OnActionFailed);
            HideActionBarUntilNextState();
        }

        /// <summary>
        /// 自己出牌时先在本地把牌摆进牌河并播报牌语音：服务端「有碰必碰」会在同一次结算里
        /// 直接把舍牌取走并推送碰牌结果，不预演的话玩家看不到「出牌 → 被碰走」的过程。
        /// 动画与报牌语音都播完之后，才允许后续的被碰/吃快照生效。
        /// </summary>
        private void PresentSelfDiscard(RoomState room, IList<int> ids, bool handAlreadyRemoved)
        {
            if (room == null || cardPrefab == null) return;

            var card = room.MyCards.Find(c => c.Id == ids[0]);
            if (card == null) return;

            _deferredRoom = null;
            _presentedDiscardIds.Clear();
            _presentedDiscardSeat = FindSelfSeat(room);
            _presentedRoomId = room.RoomId;
            _presentedRoundIndex = room.RoundIndex;

            // 点推荐出牌不会经过 HandView 的拖拽流程，这里同步把手牌里的这张牌移除。
            if (!handAlreadyRemoved && handView != null)
            {
                var hand = new List<CardInfo>(room.MyCards);
                hand.RemoveAll(c => c.Id == card.Id);
                handView.ApplyCards(hand);
            }

            int voice = 0;
            string text = null;
            if (ChangPaiCard.TryFrom(card, out var model))
            {
                voice = model.Case == ChangPaiCase.Large ? 10 + (int)model.Rank : (int)model.Rank;
                text = (model.Case == ChangPaiCase.Large ? "打大" : "打小") + model.Text;
            }

            // 拖牌出牌时 HandView 已经把牌送到出牌区；只有点「打牌」按钮出牌才要补一段飞进牌河的动画。
            float flight = handAlreadyRemoved ? 0f : Mathf.Max(0.05f, discardFlySeconds);
            // 报牌语音比动画长时以语音为准，保证被碰/吃走的快照不会盖住报牌。
            float hold = Mathf.Max(discardPresentSeconds, GameAudio.DiscardVoiceSeconds(voice) + 0.15f);
            _presentDiscardUntil = Time.unscaledTime + flight + hold;

            if (!string.IsNullOrEmpty(text)) ShowSeatSoundText(room, _presentedDiscardSeat, text);
            GameAudio.PlayDiscard(voice);
            _suppressDiscardAudioOnce = true;

            if (flight <= 0f)
            {
                // 拖拽出牌：牌已经在出牌区，直接摆进牌河。
                _presentedDiscardIds.Add(card.Id);
                RenderPlayAreas(room);
                return;
            }

            StartCoroutine(PresentDiscardFlight(room, card, _presentedDiscardSeat, flight, -1));
        }

        /// <summary>
        /// 别人的牌被打出后立刻被碰/吃/招走时，服务端一份快照里就直接给了副露：
        /// 这里先把这张牌「打」到那个座位的牌河、播报牌语音，停一会儿再让快照生效（牌被取走）。
        /// </summary>
        private void PresentOpponentDiscard(RoomState room, int seat, CardInfo card)
        {
            _presentedDiscardIds.Clear();
            _presentedDiscardSeat = seat;
            _presentedRoomId = room.RoomId;
            _presentedRoundIndex = room.RoundIndex;
            // 这张牌已经用出牌预演展示过，快照应用后也不会被当成「新出的牌」重复预演。
            _drawRevealPrevLastDiscardId = card.Id;
            // 这次摸牌已经用出牌展示代替，不再单独补摸牌动作。
            _drawCreditedSeat = seat;

            int voice = 0;
            if (ChangPaiCard.TryFrom(card, out var model))
                voice = model.Case == ChangPaiCase.Large ? 10 + (int)model.Rank : (int)model.Rank;

            float flight = Mathf.Max(0.05f, discardFlySeconds);
            float hold = Mathf.Max(discardPresentSeconds, GameAudio.DiscardVoiceSeconds(voice) + 0.15f);
            _presentDiscardUntil = Time.unscaledTime + flight + hold;

            StartCoroutine(PresentDiscardFlight(room, card, seat, flight, voice));
        }

        /// <summary>一张牌从该座位手牌区飞向牌河对应位置，落位后才算「打到桌上」。</summary>
        private IEnumerator PresentDiscardFlight(RoomState room, CardInfo card, int seat, float flight, int voiceOnLand)
        {
            var fly = Instantiate(cardPrefab, transform);
            fly.name = "_discardFlightTemp";
            var rect = fly.Rect;
            float prefabWidth = Mathf.Max(1f, rect.sizeDelta.x);
            fly.SetFaceSize(CardView.FaceSize.Mid);
            fly.Bind(card);
            DisableInteraction(fly);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);

            var handRoot = HandTargetOf(room, seat);
            Vector3 from = handRoot != null ? HandCardPoint(handRoot) : transform.position;
            int view = SeatToViewIndex(seat, FindSelfSeat(room), playAreaRoots != null && playAreaRoots.Length > 0 ? playAreaRoots.Length : 3);
            Vector3 to = PlayAreaSlotPoint(room, view);
            rect.position = from;
            rect.localScale = Vector3.one;

            float t = 0f;
            while (t < flight)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / flight);
                float ease = 1f - (1f - k) * (1f - k);

                var pos = Vector3.LerpUnclamped(from, to, ease);
                pos.y += Mathf.Sin(k * Mathf.PI) * 16f;
                rect.position = pos;

                float scale = Mathf.Lerp(1f, MinCardWidth / prefabWidth, ease);
                rect.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }

            if (fly != null) Destroy(fly.gameObject);

            // 落位后才把牌摆进牌河：这之后才允许被后续的碰/吃快照取走。
            if (!_presentedDiscardIds.Contains(card.Id)) _presentedDiscardIds.Add(card.Id);
            var current = TableManager.Room != null ? TableManager.Room : room;
            RenderPlayAreas(current);

            // 别人的报牌在牌落到桌面后播，保证「打出 → 报牌 → 被碰走」的顺序。
            if (voiceOnLand >= 0)
            {
                if (ChangPaiCard.TryFrom(card, out var model))
                    ShowSeatSoundText(room, seat, (model.Case == ChangPaiCase.Large ? "打大" : "打小") + model.Text);
                GameAudio.PlayDiscard(voiceOnLand);
                _suppressDiscardAudioOnce = true;
            }
        }

        /// <summary>牌河里该座位第 index 张牌的世界位置（与 RenderPlayAreas 的排布公式一致）。</summary>
        private Vector3 PlayAreaSlotPoint(RoomState room, int view)
        {
            if (playAreaRoots == null || view < 0 || view >= playAreaRoots.Length) return transform.position;
            var root = playAreaRoots[view];
            if (root == null) return transform.position;

            int selfSeat = FindSelfSeat(room);
            int count = 1;
            if (room != null)
            {
                foreach (var id in room.TableCards)
                {
                    if (id <= 0) continue;
                    if (room.GetPlayedSeatMap().TryGetValue(id, out int seat) &&
                        SeatToViewIndex(seat, selfSeat, playAreaRoots.Length) == view)
                        count++;
                }
            }

            float containerWidth = root.rect.width > 10f ? root.rect.width : 260f;
            float spacing = count <= 1 ? 0f : Mathf.Min(PlayAreaCardMaxSpacing, (containerWidth - MinCardWidth) / (count - 1f));
            float center = (count - 1) * 0.5f;
            return root.TransformPoint(new Vector3((count - 1 - center) * spacing, 0f, 0f));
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
            var passRoom = TableManager.Room;
            if (passRoom != null) ShowSeatSoundText(passRoom, FindSelfSeat(passRoom), "过");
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

            string label = RecommendationLabel(rec);
            AppBootstrap.ShowToast(string.IsNullOrEmpty(rec.Reason)
                ? $"推荐：{label}"
                : $"推荐：{label}\n{rec.Reason}");
        }

        // ============================== 操作栏（吃/碰/招/胡/提/自摸） ==============================

        /// <summary>预制件没有操作栏时，运行时创建一列上下文按钮（牌桌左侧）。</summary>
        private void EnsureActionBar()
        {
            if (actionBar != null)
            {
                _actionBar = actionBar;
            }
            else
            {
                var go = new GameObject("_trActionBar", typeof(RectTransform));
                _actionBar = (RectTransform)go.transform;
                _actionBar.SetParent(transform, false);
                var uiRoot = transform.Find("UI");
                if (uiRoot != null) _actionBar.SetSiblingIndex(uiRoot.GetSiblingIndex());
            }

            // 操作按钮竖向排列；具体位置由预制件覆盖（横竖屏都贴屏幕最左侧）。
            _actionBar.anchorMin = new Vector2(0f, 0.5f);
            _actionBar.anchorMax = new Vector2(0f, 0.5f);
            _actionBar.pivot = new Vector2(0f, 0.5f);
            _actionBar.anchoredPosition = actionBarPosition;
            _actionBar.sizeDelta = actionBarSize;

            _btnClaimHu = CreateActionButton("_btnClaimHu", "胡", OnClaimHuClicked);
            _btnClaimPeng = CreateActionButton("_btnClaimPeng", "碰", OnClaimPengClicked);
            _btnClaimZhao = CreateActionButton("_btnClaimZhao", "招", OnClaimZhaoClicked);
            _btnClaimChi = CreateActionButton("_btnClaimChi", "吃", OnClaimChiClicked);
            _btnActionPass = CreateActionButton("_btnActionPass", "过", OnPassClicked);
            _btnSelfWin = CreateActionButton("_btnSelfWin", "自摸", OnSelfDrawWinClicked);
            _btnDiscardAction = CreateActionButton("_btnDiscardAction", "打牌", OnDiscardActionClicked);
            _btnDeclareBao = CreateActionButton("_btnDeclareBao", "爆牌", OnDeclareBaoClicked);

            _actionBar.gameObject.SetActive(false);
        }

        private Button CreateActionButton(string name, string label, Action onClick)
        {
            var button = RuntimeUi.CreateButton(name, _actionBar, label, 30,
                new Vector2(176f, 76f), Vector2.zero, onClick, RuntimeUi.ButtonColor);
            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.color = RuntimeUi.TextColor;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 16;
                text.resizeTextMaxSize = 30;
            }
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
            bool myTurn = room != null && room.State == 2 && room.Phase == "playing" &&
                          room.CurrentSeat == FindSelfSeat(room);

            bool visible = claimActing || declaring || myTurn;
            _actionBar.gameObject.SetActive(visible);
            if (!visible) return;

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
                if (button != null) RuntimeUi.Destroy(button.gameObject);
            }
            _quadButtons.Clear();
            _activeActionButtons.Clear();

            var rec = room.Recommendation;
            string recAction = rec != null ? rec.Action : string.Empty;

            if (claimActing)
            {
                if (opts != null && opts.CanHu) ShowAction(_btnClaimHu, "胡", recAction == "claim_hu");
                if (opts != null && opts.CanPeng) ShowAction(_btnClaimPeng, "碰", recAction == "claim_peng");
                if (opts != null && opts.CanZhao) ShowAction(_btnClaimZhao, "招", recAction == "claim_zhao");
                if (opts != null && opts.CanChi) ShowAction(_btnClaimChi, "吃", recAction == "claim_chi");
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
                ShowAction(_btnDiscardAction,
                    discardRecommended ? "打牌：" + CardText(rec.Card) : "打牌",
                    discardRecommended);
            }

            LayoutActionButtons();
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

            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = recommended ? label + " ·荐" : label;
                text.color = recommended ? new Color32(0x3A, 0x2E, 0x10, 0xFF) : RuntimeUi.TextColor;
            }

            var image = button.GetComponent<Image>();
            if (image != null) image.color = recommended ? RuntimeUi.ButtonAccent : RuntimeUi.ButtonColor;
        }

        private void LayoutActionButtons()
        {
            int count = _activeActionButtons.Count;
            if (count == 0) return;

            const float gap = 10f;
            const float width = 150f;
            const float height = 76f;
            float total = count * height + (count - 1) * gap;
            float top = total * 0.5f - height * 0.5f;

            for (int i = 0; i < count; i++)
            {
                var rect = (RectTransform)_activeActionButtons[i].transform;
                rect.sizeDelta = new Vector2(width, height);
                rect.anchoredPosition = new Vector2(0f, top - i * (height + gap));
            }
        }

        /// <summary>发出操作后先收起操作栏，等服务器新状态到达再按需显示，避免已出牌后残留按钮。</summary>
        private void HideActionBarUntilNextState()
        {
            if (_actionBar != null) _actionBar.gameObject.SetActive(false);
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

        /// <summary>点「吃」：单个吃法直接执行；多个吃法先让玩家选择，再按需选择比牌列。</summary>
        private void OnClaimChiClicked()
        {
            var room = TableManager.Room;
            var opts = room != null ? room.ClaimOptions : null;
            if (opts == null || opts.ChiOptions.Count == 0)
            {
                ShowInvalidOperation("当前没有可吃组合");
                return;
            }

            if (opts.ChiOptions.Count == 1 || uiManager == null)
            {
                ChooseChi(room, opts.ChiOptions[0]);
                return;
            }

            var args = new ActionChoicePanel.Args
            {
                Title = "选择吃法",
                Subtitle = "请选择要用手牌中哪两张与桌面牌组成吃",
            };
            for (int i = 0; i < opts.ChiOptions.Count; i++)
            {
                var option = opts.ChiOptions[i];
                args.Items.Add(new ActionChoicePanel.Item
                {
                    Label = $"吃法 {i + 1}：{CardText(option.First)} {CardText(option.Second)}",
                    Detail = option.CompareOptions.Count > 0 ? "可比牌（同面三张）" : "普通吃",
                    Recommended = IsRecommendedChi(room, option),
                });
            }

            var options = opts.ChiOptions;
            args.OnPick = index =>
            {
                if (index >= 0 && index < options.Count) ChooseChi(room, options[index]);
            };
            uiManager.Show<ActionChoicePanel>(args);
        }

        private void ChooseChi(RoomState room, ChiOptionInfo option)
        {
            if (option == null) return;

            var cards = new List<CardInfo> { option.First, option.Second };
            if (option.CompareOptions.Count == 0)
            {
                TableReq.ClaimChi(cards, null, OnActionFailed);
                HideActionBarUntilNextState();
                return;
            }

            if (option.CompareOptions.Count == 1 || uiManager == null)
            {
                TableReq.ClaimChi(cards, option.CompareOptions[0], OnActionFailed);
                HideActionBarUntilNextState();
                return;
            }

            var args = new ActionChoicePanel.Args
            {
                Title = "选择比牌列",
                Subtitle = "手牌中与舍牌同面的牌可组成多列，请选择一列整列移入明牌",
            };
            for (int i = 0; i < option.CompareOptions.Count; i++)
            {
                var compare = option.CompareOptions[i];
                var texts = new List<string>(compare.Count);
                foreach (var card in compare) texts.Add(CardText(card));
                args.Items.Add(new ActionChoicePanel.Item
                {
                    Label = $"比牌 {i + 1}：{string.Join(" ", texts)}",
                    Detail = "整列移入明牌",
                    Recommended = IsRecommendedCompare(room, compare),
                });
            }

            var compares = option.CompareOptions;
            args.OnPick = index =>
            {
                if (index < 0 || index >= compares.Count) return;
                TableReq.ClaimChi(cards, compares[index], OnActionFailed);
                HideActionBarUntilNextState();
            };
            uiManager.Show<ActionChoicePanel>(args);
        }

        private void OnRulesClicked()
        {
            if (uiManager == null) return;
            var room = TableManager.Room;
            uiManager.Show<RulesPanel>(room != null ? room.RulesText : null);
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

            // 出牌被服务端拒绝：撤掉本地预演，按当前房间状态重画（手牌会恢复）。
            CancelDiscardPresentation();

            if (TableManager.Room != null)
                RenderRoom(TableManager.Room);
        }

        /// <summary>撤掉出牌预演，并应用挂起的服务器快照。</summary>
        private void CancelDiscardPresentation()
        {
            _presentDiscardUntil = 0f;
            _presentedDiscardIds.Clear();
            _presentedDiscardSeat = -1;
            _suppressDiscardAudioOnce = false;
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
        private int _replayIndex = -1;
        private bool _replayPlaying;
        private float _replayTimer;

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

            HideReplayControls();

            if (roomInfoText != null) roomInfoText.text = ReplaySession.Title;
            if (stateText != null) stateText.text = string.Empty;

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

        /// <summary>回放推进：按固定间隔切到下一帧，播完停在最后一帧。</summary>
        private void TickReplay()
        {
            if (!_replayPlaying || _replayFrames == null || _replayFrames.Count == 0) return;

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
            RenderReplayFrame(_replayFrames[index]);
        }

        /// <summary>按回放帧重绘牌桌：座位、牌河、副露、中间展示的牌和说明文字。</summary>
        private void RenderReplayFrame(ReplayFrame frame)
        {
            if (frame == null || frame.Room == null) return;

            var room = frame.Room;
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

            // 起手 20 张没有记录，只有胡牌那一帧带赢家整手牌。
            if (handView != null) handView.ShowStatic(ReplayHand(room, selfSeat));

            int viewCount = playAreaRoots != null
                ? playAreaRoots.Length
                : (opponentHandViews != null ? opponentHandViews.Length + 1 : 1);
            if (opponentHandViews != null)
            {
                for (int i = 0; i < opponentHandViews.Length; i++)
                {
                    var view = opponentHandViews[i];
                    if (view == null) continue;

                    var seat = room.Seats.Find(s => SeatToViewIndex(s.Seat, selfSeat, viewCount) == i + 1);
                    var cards = seat != null ? ReplayHand(room, seat.Seat) : null;
                    if (cards != null && cards.Count > 1)
                        cards.Sort((a, b) => a.Suit != b.Suit ? a.Suit - b.Suit : a.Rank - b.Rank);
                    view.ShowStatic(cards);
                }
            }

            RenderPlayAreas(room);
            RenderMelds(room);
            RenderLastDiscard(room);

            if (lastDiscardText != null && !string.IsNullOrEmpty(frame.Note))
                lastDiscardText.text = frame.Note;
            if (stateText != null) stateText.text = frame.Text;
        }

        /// <summary>取该座位当前展示的手牌；未摊牌时返回空集合。</summary>
        private static List<CardInfo> ReplayHand(RoomState room, int seat)
        {
            var info = room.Seats.Find(s => s.Seat == seat);
            return info != null ? new List<CardInfo>(info.Hand) : new List<CardInfo>();
        }
    }
}
