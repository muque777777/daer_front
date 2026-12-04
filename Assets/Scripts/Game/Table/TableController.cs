using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using LocationService = ChangPai.Core.LocationService;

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
        [SerializeField] private SeatView[] seatViews = new SeatView[3];
        [SerializeField] private RectTransform[] playAreaRoots = new RectTransform[3];
        [SerializeField] private RectTransform[] meldRoots = new RectTransform[3];
        [SerializeField] private RectTransform lastDiscardRoot;
        [SerializeField] private CardView cardPrefab;

        [Header("按钮")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button passButton;
        [SerializeField] private Button hintButton;
        [SerializeField] private Button sortButton;
        [SerializeField] private Button distanceButton;
        [SerializeField] private Button exitButton;
        [SerializeField] private Button rulesButton;

        [Header("准备")]
        [Tooltip("可选；预制件未配置时会在运行时自动创建")]
        [SerializeField] private Button readyButton;
        private Text _readyButtonText;

        [Header("文本")]
        [SerializeField] private Text roomInfoText;
        [SerializeField] private Text potText;
        [SerializeField] private Text countdownText;
        [SerializeField] private Text stateText;
        [SerializeField] private Text myScoreText;
        [SerializeField] private Text myHandCountText;
        [SerializeField] private Text exposedText;
        [SerializeField] private Text circleText;
        [SerializeField] private Text lastDiscardText;

        private float _countdownSeconds;
        private bool _gameStarted;

        protected virtual void Awake()
        {
            if (playButton != null) playButton.onClick.AddListener(OnPlayClicked);
            if (passButton != null) passButton.onClick.AddListener(OnPassClicked);
            if (hintButton != null) hintButton.onClick.AddListener(OnHintClicked);
            if (exitButton != null) exitButton.onClick.AddListener(OnExitClicked);
            if (sortButton != null) sortButton.onClick.AddListener(OnSortClicked);
            if (distanceButton != null) distanceButton.onClick.AddListener(OnDistanceClicked);
            if (rulesButton != null) rulesButton.onClick.AddListener(OnRulesClicked);

            EnsureReadyButton();
            if (readyButton != null) readyButton.onClick.AddListener(OnReadyClicked);
        }

        protected virtual void Start()
        {
            TableManager.Init();
            TableManager.RoomUpdated += RenderRoom;
            TableManager.GameStarted += OnGameStarted;
            TableManager.ActionFailed += OnActionFailed;
            TableManager.LeftRoom += BackToLobby;

            if (handView != null) handView.PlayRequested += OnCardDraggedToPlay;

            var room = PlayerData.PendingRoom;
            if (room != null)
            {
                TableManager.SetRoom(room);
                RequestRoomSync(room);
            }
            // 没有房间数据时保持空牌桌，等待服务端推送
        }

        protected virtual void OnDestroy()
        {
            if (handView != null) handView.PlayRequested -= OnCardDraggedToPlay;

            TableManager.RoomUpdated -= RenderRoom;
            TableManager.GameStarted -= OnGameStarted;
            TableManager.ActionFailed -= OnActionFailed;
            TableManager.LeftRoom -= BackToLobby;
            TableManager.Dispose();
        }

        protected virtual void Update()
        {
            if (_countdownSeconds <= 0f) return;
            _countdownSeconds -= Time.deltaTime;
            if (countdownText != null)
                countdownText.text = Mathf.Max(0, Mathf.CeilToInt(_countdownSeconds)).ToString();
        }

        // ============================== 渲染 ==============================

        /// <summary>断线重连后由 AppBootstrap 调用，刷新牌局数据。</summary>
        public void ApplyRoom(RoomState room)
        {
            TableManager.SetRoom(room);
        }

        private void RenderRoom(RoomState room)
        {
            RenderRoomInternal(room);
        }

        private void RenderRoomInternal(RoomState room)
        {
            Debug.Log($"[Table] render state={room.State} gameStarted={_gameStarted} phase={room.Phase} hand={room.MyCards.Count} seats={room.Seats.Count} handView={(handView != null)}");
            // 行牌阶段必须已收到 GameStartEvent；等待/局间则重置，下一局重新等待服务器推送
            if (room.State != 2) _gameStarted = false;

            // 只有行牌阶段才倒计时；等待准备/局间不显示读秒
            _countdownSeconds = room.State == 2 ? room.CountdownMs / 1000f : 0f;
            if (countdownText != null)
                countdownText.text = _countdownSeconds > 0f
                    ? Mathf.CeilToInt(_countdownSeconds).ToString()
                    : string.Empty;

            if (roomInfoText != null)
                roomInfoText.text = $"房间 {room.RoomId} · 底分 {room.BaseScore} · 第 {room.RoundIndex}/{room.TotalRounds} 局";
            if (potText != null)
                potText.text = room.WallRemain > 0 ? $"余牌 {room.WallRemain}" : string.Empty;

            for (int i = 0; i < seatViews.Length; i++)
            {
                if (seatViews[i] == null) continue;
                SeatInfo seat = null;
                foreach (var item in room.Seats)
                {
                    if (item.Seat == i)
                    {
                        seat = item;
                        break;
                    }
                }
                if (seat != null) seatViews[i].Bind(seat);
                else seatViews[i].SetEmpty();
            }

            RefreshProfileText(room);

            if (handView != null) handView.ApplyCards(room.MyCards);

            if (stateText != null)
                stateText.text = BuildStateText(room);

            if (exposedText != null)
                exposedText.text = room.ExposedCard != null ? $"翻墙  {CardText(room.ExposedCard)}" : "翻墙  —";
            if (circleText != null)
                circleText.text = room.CircleCard != null ? $"圈牌  {CardText(room.CircleCard)}" : "圈牌  —";

            RefreshReadyButton(room);

            RenderPlayAreas(room);
            RenderMelds(room);
            RenderLastDiscard(room);
        }

        private string BuildStateText(RoomState room)
        {
            if (room.State == 1) return "等待玩家准备";
            if (room.State == 3) return "本局结束，等待准备下一局";
            if (!_gameStarted) return "等待开局...";

            string phase = room.Phase;
            if (phase == "claiming") return "等待回应";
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

        /// <summary>收到服务器推送的 GameStartEvent 后，才进入本局行牌阶段。</summary>
        private void OnGameStarted(RoomState room)
        {
            _gameStarted = true;
        }

        private const float PlayAreaCardWidth = 128f;
        private const float PlayAreaCardMaxSpacing = 64f;

        /// <summary>渲染 3 个座位的牌河：清空重绘，按 TableCards + PlayedSeatMap 分组。</summary>
        private void RenderPlayAreas(RoomState room)
        {
            if (room == null || cardPrefab == null) return;

            ClearCards(playAreaRoots);

            var bySeat = new List<int>[playAreaRoots.Length];
            for (int i = 0; i < bySeat.Length; i++) bySeat[i] = new List<int>();

            foreach (var cardId in room.TableCards)
            {
                if (cardId <= 0) continue;
                if (room.GetPlayedSeatMap().TryGetValue(cardId, out int seat) && seat >= 0 && seat < bySeat.Length)
                    bySeat[seat].Add(cardId);
            }

            for (int seat = 0; seat < playAreaRoots.Length; seat++)
            {
                var root = playAreaRoots[seat];
                if (root == null) continue;
                var ids = bySeat[seat];
                if (ids.Count == 0) continue;

                int count = ids.Count;
                float containerWidth = root.rect.width > 10f ? root.rect.width : 260f;
                float spacing = count <= 1 ? 0f : Mathf.Min(PlayAreaCardMaxSpacing, (containerWidth - PlayAreaCardWidth) / (count - 1f));
                float center = (count - 1) * 0.5f;

                for (int i = 0; i < count; i++)
                {
                    var info = ChangPaiCard.GetById(ids[i]);
                    if (info == null) continue;

                    var clone = Instantiate(cardPrefab, root);
                    clone.name = $"PlayedCard_{info.Id}";
                    clone.Bind(info);
                    DisableInteraction(clone);

                    var rect = clone.Rect;
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.anchorMin = new Vector2(0.5f, 0.5f);
                    rect.anchorMax = new Vector2(0.5f, 0.5f);
                    rect.anchoredPosition = new Vector2((i - center) * spacing, 0f);
                }
            }
        }

        /// <summary>渲染每个座位已亮出的副露，缩小的牌面横向排列。</summary>
        private void RenderMelds(RoomState room)
        {
            if (room == null || cardPrefab == null) return;
            ClearCards(meldRoots);

            for (int seat = 0; seat < meldRoots.Length; seat++)
            {
                var root = meldRoots[seat];
                if (root == null) continue;

                var seatInfo = room.Seats.Find(s => s.Seat == seat);
                if (seatInfo == null || seatInfo.Melds.Count == 0) continue;

                var cards = new List<CardInfo>();
                foreach (var meld in seatInfo.Melds)
                    cards.AddRange(meld.Cards);
                if (cards.Count == 0) continue;

                float containerWidth = root.rect.width > 10f ? root.rect.width : 380f;
                float spacing = cards.Count <= 1
                    ? 0f
                    : Mathf.Min(50f, (containerWidth - 46f) / (cards.Count - 1f));
                float totalWidth = (cards.Count - 1) * spacing;
                float startX = -totalWidth * 0.5f;

                for (int i = 0; i < cards.Count; i++)
                {
                    var clone = Instantiate(cardPrefab, root);
                    clone.name = $"MeldCard_{seat}_{i}";
                    clone.Bind(cards[i]);
                    DisableInteraction(clone);

                    var rect = clone.Rect;
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.anchorMin = new Vector2(0.5f, 0.5f);
                    rect.anchorMax = new Vector2(0.5f, 0.5f);
                    rect.anchoredPosition = new Vector2(startX + i * spacing, 0f);
                    rect.localScale = Vector3.one * 0.36f;
                }
            }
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

            const float spacing = 74f;
            float totalWidth = (cards.Count - 1) * spacing;
            float startX = -totalWidth * 0.5f;

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] == null) continue;
                var clone = Instantiate(cardPrefab, lastDiscardRoot);
                clone.name = $"LastDiscard_{i}";
                clone.Bind(cards[i]);
                DisableInteraction(clone);

                var rect = clone.Rect;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(startX + i * spacing, 0f);
                rect.localScale = Vector3.one * 0.55f;
            }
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
            rect.anchoredPosition = new Vector2(0f, -180f);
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

            handView.SortCards();
            AppBootstrap.ShowToast("已理牌");
        }

        private void OnPlayClicked()
        {
            AppBootstrap.ShowToast("请拖拽牌过线出牌");
        }

        /// <summary>手牌拖到出牌区松手后出牌。</summary>
        private void OnCardDraggedToPlay(List<CardInfo> cards)
        {
            if (cards == null || cards.Count == 0) return;
            var ids = new List<int>(cards.Count);
            foreach (var c in cards) if (c != null) ids.Add(c.Id);
            PlayCards(ids);
        }

        private void PlayCards(IList<int> ids)
        {
            if (ids == null || ids.Count == 0) return;

            if (!GameNet.IsConnected || TableManager.Room == null)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }

            TableReq.PlayCards(TableManager.Room, ids, OnActionFailed);
        }

        private void OnPassClicked()
        {
            if (!GameNet.IsConnected)
            {
                AppBootstrap.ShowToast("未连接服务器");
                return;
            }

            TableReq.Pass(OnActionFailed);
            AppBootstrap.ShowToast("已过牌");
        }

        private void OnHintClicked()
        {
            AppBootstrap.ShowToast("开发中，尽情期待");
        }

        private void OnRulesClicked()
        {
            if (uiManager == null) return;
            var room = TableManager.Room;
            uiManager.Show<RulesPanel>(room != null ? room.RulesText : null);
        }

        /// <summary>点击「距离」：用房内下发的经纬度本地计算并弹出距离示意图。</summary>
        private void OnDistanceClicked()
        {
            if (uiManager == null) return;

            var room = TableManager.Room;
            if (room == null || room.Seats.Count == 0)
            {
                AppBootstrap.ShowToast("暂无玩家位置信息");
                return;
            }

            var seats = new List<SeatInfo>(room.Seats);
            seats.Sort((a, b) => a.Seat.CompareTo(b.Seat));

            long myId = PlayerData.Info != null ? PlayerData.Info.PlayerId : 0;
            var self = seats.Find(s => myId != 0 && s.PlayerId == myId);
            if (self == null) self = seats[0];

            var others = seats.FindAll(s => s != self);
            var player1 = others.Count > 0 ? others[0] : null;
            var player2 = others.Count > 1 ? others[1] : null;

            var args = new PlayerDistancePanel.Args
            {
                Player1Name = player1 != null ? player1.Nickname : "玩家1",
                Player2Name = player2 != null ? player2.Nickname : "玩家2",
                SelfName = self.Nickname,
                Distance12 = FormatDistance(player1, player2),
                DistanceSelf1 = FormatDistance(self, player1),
                DistanceSelf2 = FormatDistance(self, player2),
            };

            uiManager.Show<PlayerDistancePanel>(args);
        }

        private static string FormatDistance(SeatInfo from, SeatInfo to)
        {
            if (from == null || to == null) return "未知";
            if (!LocationService.IsValid(from.Latitude, from.Longitude)) return "定位未知";
            if (!LocationService.IsValid(to.Latitude, to.Longitude)) return "定位未知";

            double meters = LocationService.DistanceMeters(
                from.Latitude, from.Longitude, to.Latitude, to.Longitude);
            return LocationService.FormatDistance(meters);
        }

        private void OnExitClicked()
        {
            if (uiManager == null) return;
            uiManager.Show<ExitRoomPanel>();
        }

        private void OnActionFailed(string message)
        {
            AppBootstrap.ShowToast(message);

            if (TableManager.Room != null)
                RenderRoom(TableManager.Room);
        }

        private void BackToLobby()
        {
            PlayerData.PendingRoom = null;
            SceneFlow.LoadLobby();
        }
    }
}
