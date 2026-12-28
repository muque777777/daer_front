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
        [SerializeField] private GameObject loadingOverlayPrefab;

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

        /// <summary>是否已有可用的界面预制件（在 UISceneBootstrap.uiPrefabs 中查找）。</summary>
        public bool HasPrefab(string prefabPath)
        {
            if (string.IsNullOrEmpty(prefabPath)) return false;
            return FindPrefab(prefabPath) != null;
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
            if (loadingOverlayPrefab == null)
            {
                Debug.LogError("[UI] 未配置加载界面预制件 loadingOverlayPrefab（Assets/Prefabs/UI/Panel_LoadingOverlay.prefab）");
                return;
            }

            _overlay = Instantiate(loadingOverlayPrefab, transform, false);
            _overlay.name = loadingOverlayPrefab.name;
            _overlay.transform.localScale = Vector3.one;

            var overlayRect = _overlay.transform as RectTransform;
            if (overlayRect != null)
            {
                overlayRect.anchorMin = Vector2.zero;
                overlayRect.anchorMax = Vector2.one;
                overlayRect.offsetMin = Vector2.zero;
                overlayRect.offsetMax = Vector2.zero;
                overlayRect.pivot = new Vector2(0.5f, 0.5f);
            }

            _tipText = _overlay.transform.Find("Tip")?.GetComponent<Text>();
            if (_tipText != null)
                _tipText.text = string.IsNullOrEmpty(loadingTip) ? "加载中..." : loadingTip;

            _progressFill = _overlay.transform.Find("ProgressBar/Fill")?.GetComponent<Image>();
            _progressText = _overlay.transform.Find("Percent")?.GetComponent<Text>();

            _overlay.transform.SetAsLastSibling();
        }
    }
}
