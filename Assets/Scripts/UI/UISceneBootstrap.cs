using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 场景 UI 加载器：运行时把 Resources 下指定的 UI 预制件加载到本节点下并铺满，
    /// 加载期间显示进度提示（背景 + 进度条 + 百分比），完成后自动销毁加载层。
    /// </summary>
    public class UISceneBootstrap : MonoBehaviour
    {
        [SerializeField] private string uiPrefabPath;
        [SerializeField] private string loadingTip = "加载中...";

        private GameObject _overlay;
        private Image _progressFill;
        private Text _progressText;
        private Text _tipText;

        /// <summary>Resources 下的 UI 预制件路径，例如 UI/Panel_Lobby。</summary>
        public string UIPrefabPath => uiPrefabPath;

        /// <summary>当前加载进度（0~1）。</summary>
        public float Progress { get; private set; }

        /// <summary>是否正在加载。</summary>
        public bool IsLoading { get; private set; }

        /// <summary>进度变化回调，参数为 0~1。</summary>
        public event Action<float> ProgressChanged;

        protected virtual void Awake()
        {
            CreateLoadingUI();
            IsLoading = true;
            StartCoroutine(LoadRoutine());
        }

        private IEnumerator LoadRoutine()
        {
            if (string.IsNullOrEmpty(uiPrefabPath))
            {
                Fail("UISceneBootstrap 未配置 uiPrefabPath");
                yield break;
            }

            var request = Resources.LoadAsync<GameObject>(uiPrefabPath);
            while (!request.isDone)
            {
                // 预留 10% 给实例化阶段，避免进度条卡在 100% 等实例化
                UpdateProgress(Mathf.Clamp01(request.progress) * 0.9f);
                yield return null;
            }

            var prefab = request.asset as GameObject;
            if (prefab == null)
            {
                Fail($"未找到 UI 预制件：Resources/{uiPrefabPath}");
                yield break;
            }

            UpdateProgress(0.9f);

            var instance = Instantiate(prefab, transform, false);
            instance.name = prefab.name;
            instance.transform.localScale = Vector3.one;

            var rect = instance.transform as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
            }

            UpdateProgress(1f);
            IsLoading = false;

            // 等一帧让进度条刷新到 100%，再移除加载层
            yield return null;
            DestroyOverlay();
        }

        private void UpdateProgress(float value)
        {
            Progress = Mathf.Clamp01(value);

            if (_progressFill != null)
                _progressFill.fillAmount = Progress;
            if (_progressText != null)
                _progressText.text = $"{Mathf.RoundToInt(Progress * 100f)}%";

            ProgressChanged?.Invoke(Progress);
        }

        private void Fail(string message)
        {
            IsLoading = false;
            Debug.LogError($"[UI] {message}");
            if (_tipText != null)
            {
                _tipText.text = "加载失败";
                _tipText.color = new Color32(0xD2, 0x5B, 0x4B, 0xFF);
            }
        }

        private void DestroyOverlay()
        {
            if (_overlay != null)
                Destroy(_overlay);

            _overlay = null;
            _progressFill = null;
            _progressText = null;
            _tipText = null;
        }

        // ============================== 加载层 ==============================

        private void CreateLoadingUI()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _overlay = new GameObject("LoadingOverlay", typeof(RectTransform));
            var overlayRect = (RectTransform)_overlay.transform;
            overlayRect.SetParent(transform, false);
            Stretch(overlayRect);

            var background = CreateImage(_overlay.transform, "Background", new Color32(0x0D, 0x22, 0x20, 0xFF));
            Stretch((RectTransform)background.transform);

            _tipText = CreateText(_overlay.transform, "Tip", string.IsNullOrEmpty(loadingTip) ? "加载中..." : loadingTip,
                40, new Color32(0xF5, 0xF7, 0xF6, 0xFF), font);
            Place((RectTransform)_tipText.transform, new Vector2(0f, 70f), new Vector2(700f, 60f));

            var barBg = CreateImage(_overlay.transform, "ProgressBar", new Color32(0x1B, 0x3A, 0x37, 0xFF));
            var barRect = (RectTransform)barBg.transform;
            Place(barRect, new Vector2(0f, -50f), new Vector2(660f, 22f));

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            var fillRect = (RectTransform)fillGo.transform;
            fillRect.SetParent(barRect, false);
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(1f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            _progressFill = fillGo.GetComponent<Image>();
            _progressFill.color = new Color32(0xF2, 0xC1, 0x4C, 0xFF);
            _progressFill.type = Image.Type.Filled;
            _progressFill.fillMethod = Image.FillMethod.Horizontal;
            _progressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _progressFill.fillAmount = 0f;

            _progressText = CreateText(_overlay.transform, "Percent", "0%", 30, new Color32(0x8A, 0x9C, 0x97, 0xFF), font);
            Place((RectTransform)_progressText.transform, new Vector2(0f, -110f), new Vector2(300f, 44f));

            _overlay.transform.SetAsLastSibling();
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static Text CreateText(Transform parent, string name, string content, int size, Color color, Font font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.text = content;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
