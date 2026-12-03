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
        /// <summary>控件：_btnChallenge（Button），用途：待补充。</summary>
        private Button _challengeButton;
        /// <summary>控件：_btnMatch（Button），用途：待补充。</summary>
        private Button _matchButton;
        /// <summary>控件：_btnLocal（Button），用途：待补充。</summary>
        private Button _localButton;
        /// <summary>控件：_btnPaoHuZi（Button），用途：待补充。</summary>
        private Button _paoHuZiButton;
        /// <summary>控件：_btnThirteen（Button），用途：待补充。</summary>
        private Button _thirteenButton;
        /// <summary>控件：_btnQuickStart（Button），用途：待补充。</summary>
        private Button _quickStartButton;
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
            _challengeButton = this.FindComponent<Button>("_btnChallenge");
            _matchButton = this.FindComponent<Button>("_btnMatch");
            _localButton = this.FindComponent<Button>("_btnLocal");
            _paoHuZiButton = this.FindComponent<Button>("_btnPaoHuZi");
            _thirteenButton = this.FindComponent<Button>("_btnThirteen");
            _quickStartButton = this.FindComponent<Button>("_btnQuickStart");
            _navBagButton = this.FindComponent<Button>("_btnNavBag");
            _navShopButton = this.FindComponent<Button>("_btnNavShop");
            _navMailButton = this.FindComponent<Button>("_btnNavMail");
            _navRankButton = this.FindComponent<Button>("_btnNavRank");
            _navSettingsButton = this.FindComponent<Button>("_btnNavSettings");
            #endregion

            _quickStartButton.onClick.AddListener(() => LobbyReq.CreateRoom(1200, onError: OnRequestFailed));
            _paoHuZiButton.onClick.AddListener(() => OpenRoomSelect(0));
            _thirteenButton.onClick.AddListener(() => OpenRoomSelect(1));
            _matchButton.onClick.AddListener(() => AppBootstrap.ShowToast("比赛场开发中"));
            _challengeButton.onClick.AddListener(() => AppBootstrap.ShowToast("闯关夺宝开发中"));
            _localButton.onClick.AddListener(OpenCreateRoom);

            _firstRechargeButton.onClick.AddListener(() => AppBootstrap.ShowToast("首购好礼开发中"));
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
            LobbyManager.RequestFailed += OnRequestFailed;

            if (NetworkManager.Exists)
                NetworkManager.Instance.ReconnectFinished += OnReconnectRefresh;

            LobbyReq.RequestLobbyInfo(OnRequestFailed);
        }

        protected override void OnDestroy()
        {
            PlayerData.Changed -= RefreshProfile;

            LobbyManager.InfoUpdated -= OnLobbyInfoUpdated;
            LobbyManager.RoomUpdated -= OnRoomUpdated;
            LobbyManager.GameStarted -= OnGameStarted;
            LobbyManager.RoomCreated -= OnRoomCreated;
            LobbyManager.RequestFailed -= OnRequestFailed;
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
            if (room.State >= 1) SceneFlow.LoadTable();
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

        private void OnRequestFailed(string message)
        {
            AppBootstrap.ShowToast(message);
        }

        private void OpenCreateRoom()
        {
            uiManager.Show<CreateRoomPanel>();
        }

        private void OpenRoomSelect(int modeIndex)
        {
            uiManager.Show<RoomSelectPanel>(modeIndex);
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
