using ChangPai.Core;
using ChangPai.Net;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 大厅界面：只负责玩家信息、跑马灯、玩法入口、底部导航的显示与交互。
    /// 请求通过 LobbyManager 发送，回包与推送由 LobbyManager 处理后以事件通知本界面。
    /// </summary>
    public class LobbyController : MonoBehaviour
    {
        [Header("UIManager")]
        [SerializeField] private UIManager uiManager;

        [Header("玩家信息")]
        [SerializeField] private Text nicknameText;
        [SerializeField] private Text playerIdText;
        [SerializeField] private Text levelText;
        [SerializeField] private Text goldText;
        [SerializeField] private Text diamondText;
        [SerializeField] private Text bannerText;
        [SerializeField] private MarqueeText marquee;

        [Header("玩法入口")]
        [SerializeField] private Button quickStartButton;
        [SerializeField] private Button paoHuZiButton;
        [SerializeField] private Button thirteenButton;
        [SerializeField] private Button matchButton;
        [SerializeField] private Button challengeButton;
        [SerializeField] private Button localButton;

        [Header("顶部功能")]
        [SerializeField] private Button firstRechargeButton;
        [SerializeField] private Button activityButton;
        [SerializeField] private Button dailyTaskButton;
        [SerializeField] private Button noticeButton;

        [Header("底部导航")]
        [SerializeField] private Button bagButton;
        [SerializeField] private Button shopButton;
        [SerializeField] private Button mailButton;
        [SerializeField] private Button rankButton;
        [SerializeField] private Button settingsButton;

        protected virtual void Awake()
        {
            quickStartButton.onClick.AddListener(() => LobbyManager.CreateRoom(1200));
            paoHuZiButton.onClick.AddListener(() => OpenRoomSelect(0));
            thirteenButton.onClick.AddListener(() => OpenRoomSelect(1));
            matchButton.onClick.AddListener(() => AppBootstrap.ShowToast("比赛场开发中"));
            challengeButton.onClick.AddListener(() => AppBootstrap.ShowToast("闯关夺宝开发中"));
            localButton.onClick.AddListener(() => AppBootstrap.ShowToast("同城竞技开发中"));

            firstRechargeButton.onClick.AddListener(() => AppBootstrap.ShowToast("首购好礼开发中"));
            activityButton.onClick.AddListener(() => AppBootstrap.ShowToast("活动中心开发中"));
            dailyTaskButton.onClick.AddListener(() => AppBootstrap.ShowToast("每日任务开发中"));
            noticeButton.onClick.AddListener(OpenNotice);

            bagButton.onClick.AddListener(() => uiManager.Show<BagPanel>());
            shopButton.onClick.AddListener(OpenShop);
            mailButton.onClick.AddListener(() => uiManager.Show<MailPanel>());
            rankButton.onClick.AddListener(() => uiManager.Show<RankPanel>());
            settingsButton.onClick.AddListener(OpenSettings);
        }

        protected virtual void Start()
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

            LobbyManager.RequestLobbyInfo();
        }

        protected virtual void OnDestroy()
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
            LobbyManager.RequestLobbyInfo();
        }

        private void RefreshProfile()
        {
            var info = PlayerData.Info;
            if (info == null) return;

            if (nicknameText != null) nicknameText.text = info.Nickname;
            if (playerIdText != null) playerIdText.text = $"ID:{info.PlayerId}";
            if (levelText != null) levelText.text = $"Lv.{info.Level}";
            if (goldText != null) goldText.text = NumberFormat.Compact(info.Gold);
            if (diamondText != null) diamondText.text = NumberFormat.Compact(info.Diamond);
        }

        private void OnLobbyInfoUpdated(LobbyInfoResp info)
        {
            if (bannerText != null) bannerText.text = info.Notice;
            if (marquee != null) marquee.SetText(info.Marquee);
        }

        private void OnRoomUpdated(RoomState room)
        {
            if (SceneManager.GetActiveScene().name != SceneFlow.LobbyScene) return;
            if (room.State >= 1) SceneFlow.LoadTable();
        }

        private void OnGameStarted(RoomState room)
        {
            if (SceneManager.GetActiveScene().name != SceneFlow.LobbyScene) return;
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
            panel?.SetContent(bannerText != null ? bannerText.text : "欢迎来到长牌！");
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
