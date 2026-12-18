using System.Collections;
using System.Collections.Generic;
using ChangPai.Game;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Core
{
    /// <summary>
    /// 全局启动器：保证 NetworkManager 存在、生成跨场景的常驻 UI（网络状态条 + Toast），
    /// 并把网络层的重连/被踢事件转成场景跳转与提示。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AppBootstrap : MonoBehaviour
    {
        private static AppBootstrap s_instance;
        public static AppBootstrap Instance => s_instance;

        private Text _netStatusText;
        private CanvasGroup _netStatusGroup;
        private Text _toastText;
        private CanvasGroup _toastGroup;
        private RectTransform _toastRect;
        private Coroutine _toastRoutine;
        private Coroutine _statusHideRoutine;
        private ConnectionState _lastState = ConnectionState.Disconnected;

        private const string HealthAdviceBody =
            "抵制不良游戏，拒绝盗版游戏。\n" +
            "注意自我保护，谨防受骗上当。\n" +
            "适度游戏益脑，沉迷游戏伤身。\n" +
            "合理安排时间，享受健康生活。";

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            DontDestroyOnLoad(gameObject);

            // 失焦（切到后台/编辑器切窗口）时继续跑网络与倒计时，避免断线重连。
            Application.runInBackground = true;

            // 读取音效/音乐开关并尝试播放背景音乐。
            GameAudio.Init();

            // 同一个 GameRoot 上可能已经挂了 NetworkManager，只是它的 Awake 还没执行到
            // （Unity 不保证同一物体上组件的 Awake 顺序）。此时不能再新建一个，
            // 否则先 Awake 的那个会被后来者判定为重复实例，连带把整个 GameRoot 销毁。
            if (!NetworkManager.Exists && GetComponent<NetworkManager>() == null)
                new GameObject("NetworkManager").AddComponent<NetworkManager>();

            EnsureEventSystem();
            BuildOverlay();
            BuildHealthSplash();
            CaptureInviteLaunch();
            HookNetwork();
        }

        /// <summary>收到分享卡片进入参数（含冷启动与从微信后台唤起）时触发，参数为房间号。</summary>
        public static event System.Action<string> InviteRoomReceived;

        /// <summary>读取分享卡片启动参数里的房间号，登录后由大厅消费并直接进房。</summary>
        private void CaptureInviteLaunch()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                // 冷启动：读取本次进入小游戏的参数。
                HandleInviteQuery(WX.GetEnterOptionsSync()?.query);

                // 小游戏已在后台时，再次点击分享卡片只会触发 onShow，启动参数不会刷新，
                // 必须在 onShow 里重新读取，否则退出房间后再点同一个链接无法再次进房。
                WX.OnShow(result => HandleInviteQuery(result?.query));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Invite] 解析启动参数失败: " + e.Message);
            }
#endif
        }

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        private static void HandleInviteQuery(Dictionary<string, string> query)
        {
            if (query == null || !query.TryGetValue("room", out string roomId) ||
                string.IsNullOrEmpty(roomId))
                return;

            // 已在牌桌时不打断当前对局：未开局的牌桌提示无法进入新牌桌，并保留原牌桌。
            if (SceneFlow.IsTable)
            {
                var current = TableManager.Room;
                bool sameRoom = current != null && roomId == current.RoomId.ToString();
                if (!sameRoom && current != null && current.State == 1)
                    ShowToast("您已在牌桌内，无法进入新牌桌");
                return;
            }

            PlayerData.PendingInviteRoomId = roomId;

            string inviterId = string.Empty;
            if (query.TryGetValue("inviter", out string inviter))
            {
                inviterId = inviter?.Trim() ?? string.Empty;
            }
            PlayerData.PendingInviteInviterId = inviterId;

            Debug.Log("[Invite] 分享参数房间号=" + roomId + " 邀请人=" + (inviterId.Length == 0 ? "无" : inviterId));
            InviteRoomReceived?.Invoke(roomId);
        }
#endif

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER && (UNITY_EDITOR || DEVELOPMENT_BUILD)
            // 测试用：按 R 模拟断线，观察重连提示与恢复流程
            if (Input.GetKeyDown(KeyCode.R) && NetworkManager.Exists)
                NetworkManager.Instance.SimulateConnectionLoss();
#endif
        }

        private void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        private void HookNetwork()
        {
            var net = NetworkManager.Instance;
            if (net == null) return;

            net.StateChanged += OnStateChanged;
            net.ReconnectFinished += OnReconnectFinished;
            net.FatalError += OnFatalError;
        }

        private void OnStateChanged(ConnectionState state)
        {
            var net = NetworkManager.Instance;
            switch (state)
            {
                case ConnectionState.Connecting:
                    ShowStatus("正在连接服务器...");
                    break;
                case ConnectionState.Reconnecting:
                    ShowStatus($"网络重连中(第{net?.ReconnectAttempt ?? 1}次)...");
                    break;
                case ConnectionState.Connected:
                    if (_lastState == ConnectionState.Reconnecting) ShowToast("网络已恢复");
                    HideStatus();
                    break;
                default:
                    HideStatus();
                    break;
            }

            _lastState = state;
        }

        private void OnReconnectFinished(ChangPai.Proto.ReconnectResp resp)
        {
            PlayerData.Apply(resp.Player);
            if (resp.Room != null) PlayerData.PendingRoom = resp.Room;

            // 已经停留在目标界面时不重建，直接刷新该界面的牌局数据
            var key = (resp.Scene ?? string.Empty).ToLowerInvariant();
            if (key == SceneFlow.TableKey && SceneFlow.IsTable)
            {
                var table = Object.FindObjectOfType<TableController>();
                if (table != null)
                {
                    table.ApplyRoom(resp.Room);
                    return;
                }
            }

            if (key != SceneFlow.TableKey && key != SceneFlow.LoginKey && SceneFlow.IsLobby)
                return;

            SceneFlow.LoadByKey(resp.Scene);
        }

        private void OnFatalError(string message)
        {
            ShowToast(message);
            var net = NetworkManager.Instance;
            if (net != null)
            {
                net.Disconnect();
                net.ClearSession();
            }
            SceneFlow.LoadLogin();
        }

        // ============================== 常驻 UI ==============================

        private void BuildOverlay()
        {
            var canvasGo = new GameObject("AppOverlayCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;

            var root = (RectTransform)canvasGo.transform;

            // 顶部网络状态条
            var statusBg = CreateRect("NetStatus", root, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(0f, 90f));
            var statusImage = statusBg.gameObject.AddComponent<Image>();
            statusImage.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);
            statusImage.raycastTarget = false;
            _netStatusGroup = statusBg.gameObject.AddComponent<CanvasGroup>();
            _netStatusGroup.blocksRaycasts = false;
            _netStatusText = CreateText(statusBg, "Text", "网络连接中...", 34, Color.white);
            _netStatusGroup.alpha = 0f;

            // 屏幕中央提示，出现后向上漂移淡出
            var toastBg = CreateRect("Toast", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 96f));
            _toastRect = toastBg;
            var toastImage = toastBg.gameObject.AddComponent<Image>();
            toastImage.color = new Color(0f, 0f, 0f, 0.75f);
            toastImage.raycastTarget = false;
            _toastGroup = toastBg.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;
            _toastText = CreateText(toastBg, "Text", string.Empty, 32, Color.white);
        }

        // ============================== 启动忠告页 ==============================

        /// <summary>启动闪屏：白底黑字的「健康游戏忠告」，淡入后停留再淡出。</summary>
        private void BuildHealthSplash()
        {
            var canvasGo = new GameObject("HealthSplashCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;

            var root = (RectTransform)canvasGo.transform;
            var bg = canvasGo.AddComponent<Image>();
            bg.color = Color.white;
            bg.raycastTarget = true;

            // 居中的标题 + 分割线 + 忠告正文
            var content = CreateRect("Content", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(900f, 720f));

            var titleRect = CreateRect("Title", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(900f, 110f));
            var title = CreateText(titleRect, "TitleText", "健康游戏忠告", 72, Color.black);
            title.fontStyle = FontStyle.Bold;

            var dividerRect = CreateRect("Divider", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -128f), new Vector2(160f, 4f));
            var divider = dividerRect.gameObject.AddComponent<Image>();
            divider.color = new Color(0f, 0f, 0f, 0.85f);
            divider.raycastTarget = false;

            var bodyRect = CreateRect("Body", content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -180f), new Vector2(860f, 420f));
            var body = CreateText(bodyRect, "BodyText", HealthAdviceBody, 44, Color.black);
            body.alignment = TextAnchor.UpperCenter;
            body.lineSpacing = 1.7f;

            // 底部产品名，增强闪屏观感
            var footerRect = CreateRect("Footer", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(600f, 60f));
            var footer = CreateText(footerRect, "FooterText", "长牌小游戏", 32, new Color(0.45f, 0.45f, 0.45f));
            footer.alignment = TextAnchor.MiddleCenter;

            StartCoroutine(PlayHealthSplash(canvasGo));
        }

        private IEnumerator PlayHealthSplash(GameObject canvasGo)
        {
            var group = canvasGo.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            const float fadeIn = 0.35f;
            float time = 0f;
            while (time < fadeIn)
            {
                time += Time.unscaledDeltaTime;
                group.alpha = Mathf.Clamp01(time / fadeIn);
                yield return null;
            }
            group.alpha = 1f;

            yield return new WaitForSecondsRealtime(1.8f);

            const float fadeOut = 0.5f;
            time = 0f;
            while (time < fadeOut)
            {
                time += Time.unscaledDeltaTime;
                group.alpha = 1f - Mathf.Clamp01(time / fadeOut);
                yield return null;
            }

            Destroy(canvasGo);
        }

        private static RectTransform CreateRect(string name, RectTransform parent, Vector2 anchorMin,
            Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            return rect;
        }

        private static Text CreateText(RectTransform parent, string name, string content, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var text = go.GetComponent<Text>();
            text.font = UiFont.Default;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }

        private void ShowStatus(string message)
        {
            if (_netStatusText == null) return;
            _netStatusText.text = message;
            if (_statusHideRoutine != null) StopCoroutine(_statusHideRoutine);
            _statusHideRoutine = StartCoroutine(FadeCanvasGroup(_netStatusGroup, 1f, 0.15f));
        }

        private void HideStatus()
        {
            if (_netStatusGroup == null) return;
            if (_statusHideRoutine != null) StopCoroutine(_statusHideRoutine);
            _statusHideRoutine = StartCoroutine(FadeCanvasGroup(_netStatusGroup, 0f, 0.15f));
        }

        private IEnumerator FadeCanvasGroup(CanvasGroup group, float target, float duration)
        {
            float start = group.alpha;
            float time = 0f;
            while (time < duration)
            {
                time += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(start, target, time / duration);
                yield return null;
            }
            group.alpha = target;
        }

        public static void ShowToast(string message)
        {
            // 注意：不能写成 Instance?.PlayToast(...)。
            // 编辑器在 Play 模式下热重载脚本时静态引用可能指向已销毁对象，
            // ?. 只判断引用是否为 null，不会走 Unity 的“已销毁”判空，容易抛 MissingReference。
            if (Instance == null)
            {
                Debug.LogWarning("[Toast] AppBootstrap 尚未初始化，提示未显示：" + message);
                return;
            }

            Instance.PlayToast(message);
        }

        private void PlayToast(string message)
        {
            if (_toastText == null || _toastGroup == null) return;
            _toastText.text = message;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            // 连续提示时回到屏幕中央重新开始
            if (_toastRect != null) _toastRect.anchoredPosition = Vector2.zero;
            _toastRoutine = StartCoroutine(ToastRoutine());
        }

        private IEnumerator ToastRoutine()
        {
            // 先完整显示一段时间，最后 30% 再向上漂移淡出，避免文字一闪而过
            const float duration = 2.4f;
            const float fadeRatio = 0.3f;
            const float distance = 140f;
            Vector2 start = _toastRect != null ? _toastRect.anchoredPosition : Vector2.zero;
            _toastGroup.alpha = 1f;

            float time = 0f;
            while (time < duration)
            {
                time += Time.unscaledDeltaTime;
                float fadeStart = duration * (1f - fadeRatio);
                float t = time <= fadeStart ? 0f : Mathf.Clamp01((time - fadeStart) / (duration - fadeStart));
                _toastGroup.alpha = 1f - t;
                if (_toastRect != null)
                    _toastRect.anchoredPosition = start + new Vector2(0f, distance * t);
                yield return null;
            }
            _toastGroup.alpha = 0f;
            if (_toastRect != null) _toastRect.anchoredPosition = start;
        }
    }
}
