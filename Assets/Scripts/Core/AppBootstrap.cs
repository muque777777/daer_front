using System.Collections;
using ChangPai.Game;
using ChangPai.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
        private Coroutine _toastRoutine;
        private Coroutine _statusHideRoutine;
        private ConnectionState _lastState = ConnectionState.Disconnected;

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            DontDestroyOnLoad(gameObject);

            if (!NetworkManager.Exists)
                new GameObject("NetworkManager").AddComponent<NetworkManager>();

            EnsureEventSystem();
            BuildOverlay();
            HookNetwork();
        }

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

            // 已经停留在目标场景时不重新加载，直接刷新该场景的牌局数据
            var key = (resp.Scene ?? string.Empty).ToLowerInvariant();
            var active = SceneManager.GetActiveScene().name;
            if (key == "table" && active == SceneFlow.TableScene)
            {
                var table = Object.FindObjectOfType<TableController>();
                if (table != null)
                {
                    table.ApplyRoom(resp.Room);
                    return;
                }
            }

            if (key != "table" && key != "login" && active == SceneFlow.LobbyScene)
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

            // 底部提示
            var toastBg = CreateRect("Toast", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 240f), new Vector2(760f, 96f));
            var toastImage = toastBg.gameObject.AddComponent<Image>();
            toastImage.color = new Color(0f, 0f, 0f, 0.75f);
            toastImage.raycastTarget = false;
            _toastGroup = toastBg.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;
            _toastText = CreateText(toastBg, "Text", string.Empty, 32, Color.white);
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
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            Instance?.PlayToast(message);
        }

        private void PlayToast(string message)
        {
            if (_toastText == null || _toastGroup == null) return;
            _toastText.text = message;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine());
        }

        private IEnumerator ToastRoutine()
        {
            float time = 0f;
            const float fade = 0.15f;
            while (time < fade)
            {
                time += Time.unscaledDeltaTime;
                _toastGroup.alpha = Mathf.Lerp(_toastGroup.alpha, 1f, time / fade);
                yield return null;
            }
            _toastGroup.alpha = 1f;

            yield return new WaitForSecondsRealtime(1.6f);

            time = 0f;
            while (time < 0.25f)
            {
                time += Time.unscaledDeltaTime;
                _toastGroup.alpha = Mathf.Lerp(1f, 0f, time / 0.25f);
                yield return null;
            }
            _toastGroup.alpha = 0f;
        }
    }
}
