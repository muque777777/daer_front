using ChangPai.Core;
using ChangPai.Net;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 大厅界面：只负责玩家信息、跑马灯、玩法入口、底部导航的显示与交互。
    /// 请求通过 LobbyReq 发送，回包与推送由 LobbyManager 处理后以事件通知本界面。
    /// 控件字段与获取代码由 PanelScriptGenerator 按 _btn / _txt / _img 前缀生成，
    /// 放在「自动生成」区域中，可直接用 Inspector 的「刷新组件获取」重新生成。
    /// </summary>
    public class LobbyController : UIPanel
    {
        [Header("UI 管理")]
        [SerializeField] private UIManager uiManager;

        [SerializeField] private MarqueeText marquee;

        #region 自动生成：控件引用（刷新会整体替换）
        /// <summary>控件：_imgBackground（Image），用途：待补充。</summary>
        private Image _backgroundImage;
        /// <summary>控件：_imgTopBar（Image），用途：待补充。</summary>
        private Image _topBarImage;
        /// <summary>控件：_imgTopBar/_imgAvatar（Image），用途：待补充。</summary>
        private Image _avatarImage;
        /// <summary>控件：_imgTopBar/_txtNickname（Text），用途：待补充。</summary>
        private Text _nicknameText;
        /// <summary>控件：_imgTopBar/_txtPlayerId（Text），用途：待补充。</summary>
        private Text _playerIdText;
        /// <summary>控件：_imgTopBar/_txtLevel（Text），用途：待补充。</summary>
        private Text _levelText;
        /// <summary>控件：_imgTopBar/_txtDiamond（Text），用途：待补充。</summary>
        private Text _diamondText;
        /// <summary>控件：_imgTopBar/_txtGold（Text），用途：待补充。</summary>
        private Text _goldText;
        /// <summary>控件：_imgTopBar/_btnFirstRecharge（Button），用途：待补充。</summary>
        private Button _firstRechargeButton;
        /// <summary>控件：_imgTopBar/_btnActivity（Button），用途：待补充。</summary>
        private Button _activityButton;
        /// <summary>控件：_imgTopBar/_btnDailyTask（Button），用途：待补充。</summary>
        private Button _dailyTaskButton;
        /// <summary>控件：_imgTopBar/_btnNotice（Button），用途：待补充。</summary>
        private Button _noticeButton;
        /// <summary>控件：_imgBanner（Image），用途：待补充。</summary>
        private Image _bannerImage;
        /// <summary>控件：_imgBanner/_txtBanner（Text），用途：待补充。</summary>
        private Text _bannerText;
        /// <summary>控件：_imgMarquee（Image），用途：待补充。</summary>
        private Image _marqueeImage;
        /// <summary>控件：_imgMarquee/_txtMarqueeContent（Text），用途：待补充。</summary>
        private Text _marqueeContentText;
        /// <summary>控件：_btnCreateRoom（Button），用途：打开创建房间。</summary>
        private Button _createRoomButton;
        /// <summary>控件：_btnJoinRoom（Button），用途：打开加入房间。</summary>
        private Button _joinRoomButton;
        /// <summary>控件：_btnMatch（Button），用途：比赛场入口。</summary>
        private Button _matchButton;
        /// <summary>控件：_btnMatchmaking（Button），用途：开始 3 人匹配。</summary>
        private Button _matchmakingButton;
        /// <summary>控件：_btnRecord（Button），用途：我的战绩入口。</summary>
        private Button _recordButton;
        /// <summary>控件：_btnNavBag（Button），用途：待补充。</summary>
        private Button _navBagButton;
        /// <summary>控件：_btnNavShop（Button），用途：待补充。</summary>
        private Button _navShopButton;
        /// <summary>控件：_btnNavMail（Button），用途：待补充。</summary>
        private Button _navMailButton;
        /// <summary>控件：_btnNavRank（Button），用途：待补充。</summary>
        private Button _navRankButton;
        /// <summary>控件：_btnNavSettings（Button），用途：待补充。</summary>
        private Button _navSettingsButton;
        #endregion

        // 正在通过分享链接加入的房间号，防止 onShow 重复触发时重复发送加入请求。
        private string _inviteJoinRoomId;

        protected override void Awake()
        {
            base.Awake();

            #region 自动生成：控件获取（刷新会整体替换）
            _backgroundImage = this.FindComponent<Image>("_imgBackground");
            _topBarImage = this.FindComponent<Image>("_imgTopBar");
            _avatarImage = this.FindComponent<Image>("_imgTopBar/_imgAvatar");
            _nicknameText = this.FindComponent<Text>("_imgTopBar/_txtNickname");
            _playerIdText = this.FindComponent<Text>("_imgTopBar/_txtPlayerId");
            _levelText = this.FindComponent<Text>("_imgTopBar/_txtLevel");
            _diamondText = this.FindComponent<Text>("_imgTopBar/_txtDiamond");
            _goldText = this.FindComponent<Text>("_imgTopBar/_txtGold");
            _firstRechargeButton = this.FindComponent<Button>("_imgTopBar/_btnFirstRecharge");
            _activityButton = this.FindComponent<Button>("_imgTopBar/_btnActivity");
            _dailyTaskButton = this.FindComponent<Button>("_imgTopBar/_btnDailyTask");
            _noticeButton = this.FindComponent<Button>("_imgTopBar/_btnNotice");
            _bannerImage = this.FindComponent<Image>("_imgBanner");
            _bannerText = this.FindComponent<Text>("_imgBanner/_txtBanner");
            _marqueeImage = this.FindComponent<Image>("_imgMarquee");
            _marqueeContentText = this.FindComponent<Text>("_imgMarquee/_txtMarqueeContent");
            _createRoomButton = this.FindComponent<Button>("_btnCreateRoom");
            _joinRoomButton = this.FindComponent<Button>("_btnJoinRoom");
            _matchButton = this.FindComponent<Button>("_btnMatch");
            _matchmakingButton = this.FindComponent<Button>("_btnMatchmaking");
            _recordButton = this.FindComponent<Button>("_btnRecord");
            _navBagButton = this.FindComponent<Button>("_btnNavBag");
            _navShopButton = this.FindComponent<Button>("_btnNavShop");
            _navMailButton = this.FindComponent<Button>("_btnNavMail");
            _navRankButton = this.FindComponent<Button>("_btnNavRank");
            _navSettingsButton = this.FindComponent<Button>("_btnNavSettings");
            #endregion

            _createRoomButton.onClick.AddListener(OpenCreateRoom);
            _joinRoomButton.onClick.AddListener(OpenJoinRoom);
            _matchButton.onClick.AddListener(() => uiManager.Show<CompetitionPanel>());
            _matchmakingButton.onClick.AddListener(StartMatchmaking);
            _recordButton.onClick.AddListener(() => uiManager.Show<HistoryPanel>());

            _firstRechargeButton.onClick.AddListener(OpenShop);
            _activityButton.onClick.AddListener(() => AppBootstrap.ShowToast("活动中心开发中"));
            _dailyTaskButton.onClick.AddListener(() => AppBootstrap.ShowToast("每日任务开发中"));
            _noticeButton.onClick.AddListener(OpenNotice);

            _navBagButton.onClick.AddListener(() => uiManager.Show<BagPanel>());
            _navShopButton.onClick.AddListener(OpenShop);
            _navMailButton.onClick.AddListener(() => uiManager.Show<MailPanel>());
            _navRankButton.onClick.AddListener(() => uiManager.Show<RankPanel>());
            _navSettingsButton.onClick.AddListener(OpenSettings);
        }

        protected override void Start()
        {
            PlayerData.Changed += RefreshProfile;
            RefreshProfile();

            LobbyManager.Init();
            LobbyManager.InfoUpdated += OnLobbyInfoUpdated;
            LobbyManager.RoomUpdated += OnRoomUpdated;
            LobbyManager.GameStarted += OnGameStarted;
            LobbyManager.RoomCreated += OnRoomCreated;
            LobbyManager.RoomJoined += OnRoomJoined;
            LobbyManager.RequestFailed += OnRequestFailed;
            AppBootstrap.InviteRoomReceived += OnInviteRoomReceived;

            if (NetworkManager.Exists)
                NetworkManager.Instance.ReconnectFinished += OnReconnectRefresh;

            LobbyReq.RequestLobbyInfo(OnRequestFailed);

            // 服务端仍保留原牌桌时拒绝邀请：提示并恢复原牌桌，避免被拉进新房间。
            RejectInviteWhenInRoom();

            // 重登/断线恢复：登录完成后、房间推送处理器注册好之后再补发 Resume。
            // 分享邀请优先，避免把玩家拉回旧房间。
            if (string.IsNullOrEmpty(PlayerData.PendingInviteRoomId) && NetworkManager.Exists)
                NetworkManager.Instance.ResumePendingRoom();

            TryEnterInviteRoom();
            ShowRoomCloseNotice();
            ShopReq.GetWallet(resp =>
            {
                if (resp.Wallet != null) PlayerData.SetDiamond(resp.Wallet.Diamonds);
            });
        }

        /// <summary>房间解散回大厅后展示本场汇总（与 H5 的 RoomClosed 弹窗一致）。</summary>
        private void ShowRoomCloseNotice()
        {
            var notice = PlayerData.PendingRoomClosed;
            PlayerData.PendingRoomClosed = null;
            if (notice == null) return;

            var summary = notice.Summary;
            if (summary != null && summary.Scores.Count > 0)
            {
                uiManager.Show<RoomClosedPanel>(new RoomClosedPanel.Args { Closed = notice });
                return;
            }
            AppBootstrap.ShowToast(RoomClosedPanel.ReasonText(notice.Reason));
        }

        /// <summary>收到分享链接房间号（含大厅内再次点击分享卡片）：直接尝试加入。</summary>
        private void OnInviteRoomReceived(string roomId)
        {
            if (!SceneFlow.IsLobby) return;
            RejectInviteWhenInRoom();
            TryEnterInviteRoom();
        }

        /// <summary>
        /// 服务端仍保留原牌桌时忽略邀请链接：提示无法进入新牌桌，并恢复原牌桌。
        /// 必须在发送 Join 之前拦截，否则服务端 AlreadyInRoom 会让客户端清掉本地房间状态。
        /// </summary>
        private static void RejectInviteWhenInRoom()
        {
            if (!NetworkManager.Exists) return;

            string inviteRoomId = PlayerData.PendingInviteRoomId;
            if (string.IsNullOrEmpty(inviteRoomId)) return;

            string currentRoomId = NetworkManager.Instance.ServerRoomId;
            if (string.IsNullOrEmpty(currentRoomId)) return;

            PlayerData.PendingInviteRoomId = string.Empty;
            PlayerData.PendingInviteInviterId = string.Empty;
            // 同一个房间的邀请链接无需提示，直接走恢复流程。
            if (inviteRoomId == currentRoomId) return;

            Debug.Log($"[Invite] 已在牌桌 {currentRoomId}，忽略邀请房间 {inviteRoomId}");
            AppBootstrap.ShowToast("您已在牌桌内，无法进入新牌桌");
        }

        /// <summary>分享邀请链接进入大厅后，直接加入邀请房间。</summary>
        private void TryEnterInviteRoom()
        {
            string roomId = PlayerData.PendingInviteRoomId;
            if (string.IsNullOrEmpty(roomId)) return;
            // 已有邀请入房请求在途时忽略 onShow 的重复触发。
            if (!string.IsNullOrEmpty(_inviteJoinRoomId)) return;

            PlayerData.PendingInviteRoomId = string.Empty;
            _inviteJoinRoomId = roomId;
            Debug.Log("[Invite] 加入邀请房间 " + roomId);
            LobbyReq.JoinRoom(roomId, OnInviteJoinFailed);
        }

        private void OnInviteJoinFailed(string message)
        {
            _inviteJoinRoomId = null;
            OnRequestFailed(message);
        }

        protected override void OnDestroy()
        {
            PlayerData.Changed -= RefreshProfile;

            LobbyManager.InfoUpdated -= OnLobbyInfoUpdated;
            LobbyManager.RoomUpdated -= OnRoomUpdated;
            LobbyManager.GameStarted -= OnGameStarted;
            LobbyManager.RoomCreated -= OnRoomCreated;
            LobbyManager.RoomJoined -= OnRoomJoined;
            LobbyManager.RequestFailed -= OnRequestFailed;
            AppBootstrap.InviteRoomReceived -= OnInviteRoomReceived;
            LobbyManager.Dispose();

            if (NetworkManager.Exists)
                NetworkManager.Instance.ReconnectFinished -= OnReconnectRefresh;
        }

        private void OnReconnectRefresh(ReconnectResp _)
        {
            LobbyReq.RequestLobbyInfo(OnRequestFailed);
        }

        private void RefreshProfile()
        {
            var info = PlayerData.Info;
            if (info == null) return;

            if (_nicknameText != null) _nicknameText.text = info.Nickname;
            if (_avatarImage != null) AvatarLoader.Load(info.AvatarUrl, _avatarImage);
            if (_playerIdText != null) _playerIdText.text = $"ID:{info.PlayerId}";
            if (_levelText != null) _levelText.text = $"Lv.{info.Level}";
            if (_goldText != null) _goldText.text = NumberFormat.Compact(info.Gold);
            if (_diamondText != null) _diamondText.text = NumberFormat.Compact(info.Diamond);
        }

        private void OnLobbyInfoUpdated(LobbyInfoResp info)
        {
            if (_bannerText != null) _bannerText.text = info.Notice;
            if (marquee != null) marquee.SetText(info.Marquee);
        }

        private void OnRoomUpdated(RoomState room)
        {
            if (!SceneFlow.IsLobby) return;
            // 登录后补发的 Resume 会推送房间状态（可能还在等待开局，State=0），
            // 只要大厅收到房间状态就说明恢复了房间，直接回到牌桌。
            SceneFlow.LoadTable();
        }

        private void OnGameStarted(RoomState room)
        {
            if (!SceneFlow.IsLobby) return;
            SceneFlow.LoadTable();
        }

        private void OnRoomCreated(RoomState room)
        {
            SceneFlow.LoadTable();
        }

        private void OnRoomJoined(RoomState room)
        {
            _inviteJoinRoomId = null;
            SceneFlow.LoadTable();
        }

        private void OnRequestFailed(string message)
        {
            AppBootstrap.ShowToast(message);
        }

        private void OpenCreateRoom()
        {
            uiManager.Show<CreateRoomPanel>();
        }

        private void OpenJoinRoom()
        {
            uiManager.Show<JoinRoomPanel>();
        }

        /// <summary>直接开始 3 人匹配：不弹界面，匹配满员后由房间推送拉起牌桌。</summary>
        private void StartMatchmaking()
        {
            AppBootstrap.ShowToast("正在匹配…");
            LobbyReq.MatchRoom(OnRequestFailed);
        }

        private void OpenShop()
        {
            uiManager.Show<ShopPanel>();
        }

        private void OpenNotice()
        {
            var panel = uiManager.Show<NoticePanel>();
            panel?.SetContent(_bannerText != null ? _bannerText.text : "欢迎来到长牌！");
        }

        private void OpenSettings()
        {
            var panel = uiManager.Show<SettingsPanel>();
            if (panel == null) return;
            panel.Logout = () =>
            {
                var net = NetworkManager.Instance;
                net?.Disconnect();
                net?.ClearSession();
                SceneFlow.LoadLogin();
            };
        }
    }
}
