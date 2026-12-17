using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 单场景界面加载器：运行时把 Assets/Prefabs/UI 下的界面预制件加载到本节点下并铺满。
    /// 切换界面时销毁旧界面并显示加载层，加载完成后自动移除加载层。
    /// </summary>
    public class UISceneBootstrap : MonoBehaviour
    {
        [SerializeField] private string uiPrefabPath;
        [SerializeField] private List<GameObject> uiPrefabs = new List<GameObject>();
        [SerializeField] private string loadingTip = "加载中...";

        /// <summary>当前场景唯一的界面加载器。</summary>
        public static UISceneBootstrap Instance { get; private set; }

        private GameObject _instance;
        private Coroutine _switchRoutine;
        private int _swapFrame = -1;
        private GameObject _overlay;
        private Image _progressFill;
        private Text _progressText;
        private Text _tipText;

        /// <summary>界面预制件标识，例如 UI/Panel_Lobby（按预制件名匹配）。</summary>
        public string UIPrefabPath => uiPrefabPath;

        /// <summary>当前已显示的界面预制件路径。</summary>
        public string CurrentPath { get; private set; }

        /// <summary>当前加载进度（0~1）。</summary>
        public float Progress { get; private set; }

        /// <summary>是否正在加载。</summary>
        public bool IsLoading { get; private set; }

        /// <summary>进度变化回调，参数为 0~1。</summary>
        public event Action<float> ProgressChanged;

        protected virtual void Awake()
        {
            Instance = this;

            if (!string.IsNullOrEmpty(uiPrefabPath))
                Show(uiPrefabPath);
        }

        protected virtual void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>切换到指定界面预制件（按预制件名匹配，例如 UI/Panel_Lobby）。</summary>
        public void Show(string prefabPath)
        {
            if (string.IsNullOrEmpty(prefabPath))
            {
                Fail("UISceneBootstrap 未配置界面路径");
                return;
            }

            if (_switchRoutine != null)
                StopCoroutine(_switchRoutine);

            _switchRoutine = StartCoroutine(SwitchRoutine(prefabPath));
        }

        private IEnumerator SwitchRoutine(string prefabPath)
        {
            IsLoading = true;
            DestroyOverlay();
            CreateLoadingUI();
            UpdateProgress(0f);

            if (_instance != null)
            {
                Destroy(_instance);
                _instance = null;
                CurrentPath = null;

                // 等一帧，确保旧界面的 OnDestroy（注销网络监听）先于新界面 Start 执行
                yield return null;
            }

            var prefab = FindPrefab(prefabPath);
            if (prefab == null)
            {
                // 兼容旧工程：未在列表里配置时仍尝试从 Resources 读取
                var request = Resources.LoadAsync<GameObject>(prefabPath);
                while (!request.isDone)
                {
                    // 预留 10% 给实例化阶段，避免进度条卡在 100% 等实例化
                    UpdateProgress(Mathf.Clamp01(request.progress) * 0.9f);
                    yield return null;
                }

                prefab = request.asset as GameObject;
            }

            if (prefab == null)
            {
                Fail($"未找到界面预制件：{prefabPath}（请把预制件加入 UISceneBootstrap.uiPrefabs）");
                yield break;
            }

            UpdateProgress(0.9f);

            _instance = Instantiate(prefab, transform, false);
            _instance.name = prefab.name;
            _instance.transform.localScale = Vector3.one;
            UiFont.ApplyAll(_instance);

            var rect = _instance.transform as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
            }

            CurrentPath = prefabPath;
            SceneFlow.NotifyShown(prefabPath);

            UpdateProgress(1f);
            IsLoading = false;

            // 等一帧让进度条刷新到 100%，再移除加载层
            yield return null;
            DestroyOverlay();
            _switchRoutine = null;
        }

        /// <summary>是否已有可用的界面预制件（列表配置或 Resources 目录）。</summary>
        public bool HasPrefab(string prefabPath)
        {
            if (string.IsNullOrEmpty(prefabPath)) return false;
            return FindPrefab(prefabPath) != null || Resources.Load<GameObject>(prefabPath) != null;
        }

        /// <summary>
        /// 静默替换当前界面（不显示加载层），用于牌桌横竖屏切换等需要保持状态的场景。
        /// 新界面先实例化再销毁旧界面，避免出现空帧。
        /// </summary>
        public bool Swap(string prefabPath)
        {
            if (string.IsNullOrEmpty(prefabPath)) return false;
            if (_switchRoutine != null) return false;
            if (_swapFrame == Time.frameCount) return false;

            var prefab = FindPrefab(prefabPath);
            if (prefab == null) prefab = Resources.Load<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[UI] 未找到界面预制件：{prefabPath}");
                return false;
            }

            _swapFrame = Time.frameCount;

            var next = Instantiate(prefab, transform, false);
            next.name = prefab.name;
            next.transform.localScale = Vector3.one;
            UiFont.ApplyAll(next);

            var rect = next.transform as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
            }

            var old = _instance;
            _instance = next;
            CurrentPath = prefabPath;
            SceneFlow.NotifyShown(prefabPath);

            if (old != null) Destroy(old);
            return true;
        }

        /// <summary>按预制件名（路径最后一段）在 uiPrefabs 中查找。</summary>
        private GameObject FindPrefab(string prefabPath)
        {
            if (uiPrefabs == null || uiPrefabs.Count == 0) return null;

            string name = prefabPath;
            int slash = name.LastIndexOf('/');
            if (slash >= 0) name = name.Substring(slash + 1);

            for (int i = 0; i < uiPrefabs.Count; i++)
            {
                var prefab = uiPrefabs[i];
                if (prefab != null && prefab.name == name) return prefab;
            }
            return null;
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
            var font = UiFont.Default;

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
