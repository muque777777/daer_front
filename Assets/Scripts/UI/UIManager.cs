using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 场景内 UI 管理器：按面板类型懒加载面板，维护打开栈。
    /// - 同时最多存在 5 个面板，超过上限时直接销毁最底层的面板；
    /// - 面板关闭后立即销毁，不做“全部隐藏”式缓存；
    /// - 上层面板打开时下层面板保持显示，关闭上层即可回到下层（一级/二级界面逐层返回）。
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        /// <summary>同时显示的面板上限，超出后直接删掉最底层的。</summary>
        public const int MaxVisiblePanels = 5;

        public static UIManager Instance { get; private set; }

        [SerializeField] private RectTransform panelRoot;
        [SerializeField] private List<UIPanel> panelPrefabs = new List<UIPanel>();

        private readonly Dictionary<Type, UIPanel> _cache = new Dictionary<Type, UIPanel>();
        private readonly List<UIPanel> _openStack = new List<UIPanel>();

        /// <summary>当前打开的面板数量（自测用）。</summary>
        public int OpenCount => _openStack.Count;

        /// <summary>任意面板关闭后触发（用于场结算等需要等待弹窗关闭再展示的场景）。</summary>
        public event Action<UIPanel> PanelClosed;

        protected virtual void Awake()
        {
            Instance = this;
            if (panelRoot == null) panelRoot = transform as RectTransform;
        }

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
        }

        protected virtual void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        protected virtual void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) HideTop();
#endif
        }

        protected virtual void OnDisable()
        {
        }

        /// <summary>按面板类型打开面板，例如 <c>Show&lt;MailPanel&gt;()</c>。</summary>
        public T Show<T>(object args = null) where T : UIPanel
        {
            return Show(typeof(T), args) as T;
        }

        public UIPanel Show(Type panelType, object args = null)
        {
            var panel = GetOrCreate(panelType);
            if (panel == null) return null;

            if (_openStack.Contains(panel))
            {
                panel.transform.SetAsLastSibling();
                return panel;
            }

            // 超过上限：最底层的面板直接删掉，保证同时最多 5 个
            while (_openStack.Count >= MaxVisiblePanels)
                DestroyOldest();

            _openStack.Add(panel);
            panel.BindClosed(OnPanelClosed);
            panel.Open(args);
            return panel;
        }

        public void Hide<T>() where T : UIPanel
        {
            Hide(typeof(T));
        }

        public void Hide(Type panelType)
        {
            if (_cache.TryGetValue(panelType, out var panel) && panel != null && panel.IsOpen)
                panel.Close();
        }

        public void HideTop()
        {
            for (int i = _openStack.Count - 1; i >= 0; i--)
            {
                var panel = _openStack[i];
                if (panel == null)
                {
                    _openStack.RemoveAt(i);
                    continue;
                }

                if (!panel.IsOpen) continue;
                panel.Close();
                return;
            }
        }

        public void HideAll()
        {
            var snapshot = _openStack.ToArray();
            for (int i = snapshot.Length - 1; i >= 0; i--)
            {
                var panel = snapshot[i];
                if (panel != null && panel.IsOpen) panel.Close();
            }
            _openStack.Clear();
        }

        public bool IsOpen<T>() where T : UIPanel
        {
            return IsOpen(typeof(T));
        }

        public bool IsOpen(Type panelType)
        {
            return _cache.TryGetValue(panelType, out var panel) && panel != null && panel.IsOpen;
        }

        private void OnPanelClosed(UIPanel panel)
        {
            _openStack.Remove(panel);
            if (panel == null) return;

            PanelClosed?.Invoke(panel);
            RemoveCached(panel);
            DestroyPanel(panel.gameObject);
        }

        private void DestroyOldest()
        {
            if (_openStack.Count == 0) return;

            var oldest = _openStack[0];
            _openStack.RemoveAt(0);
            if (oldest == null) return;

            RemoveCached(oldest);
            DestroyPanel(oldest.gameObject);
        }

        private void RemoveCached(UIPanel panel)
        {
            if (_cache.TryGetValue(panel.GetType(), out var cached) && cached == panel)
                _cache.Remove(panel.GetType());
        }

        private static void DestroyPanel(GameObject panelObject)
        {
            if (panelObject == null) return;

            if (Application.isPlaying) Destroy(panelObject);
            else DestroyImmediate(panelObject);
        }

        private UIPanel GetOrCreate(Type panelType)
        {
            if (_cache.TryGetValue(panelType, out var cached) && cached != null)
                return cached;

            UIPanel prefab = null;
            for (int i = 0; i < panelPrefabs.Count; i++)
            {
                var candidate = panelPrefabs[i];
                if (candidate != null && candidate.GetType() == panelType)
                {
                    prefab = candidate;
                    break;
                }
            }

            if (prefab == null)
            {
                // 兼容旧工程：预制件没挂到面板列表时按约定到 Resources 下找（新预制件统一挂在 panelPrefabs）
                string typeName = panelType.Name;
                string shortName = typeName.EndsWith("Panel") ? typeName.Substring(0, typeName.Length - 5) : typeName;
                prefab = Resources.Load<UIPanel>("UI/Panel_" + shortName);
            }

            if (prefab == null)
            {
                // 代码构建的面板（如创建房间）没有预制件：运行时创建空节点，由面板自行搭建界面
                var runtimePanel = CreateRuntimePanel(panelType);
                if (runtimePanel == null) return null;

                ApplyFullScreen(runtimePanel.transform as RectTransform);
                _cache[panelType] = runtimePanel;
                return runtimePanel;
            }

            var instance = Instantiate(prefab, panelRoot);
            instance.name = prefab.name;
            UiFont.ApplyAll(instance.gameObject);
            ApplyFullScreen(instance.transform as RectTransform);

            _cache[panelType] = instance;
            return instance;
        }

        private UIPanel CreateRuntimePanel(Type panelType)
        {
            var go = new GameObject(panelType.Name, typeof(RectTransform));
            go.transform.SetParent(panelRoot, false);
            var panel = go.AddComponent(panelType) as UIPanel;
            if (panel != null) return panel;

            Debug.LogError($"[UI] 面板类型必须继承 UIPanel: {panelType.Name}");
            DestroyPanel(go);
            return null;
        }

        private static void ApplyFullScreen(RectTransform rect)
        {
            if (rect == null) return;

            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
        }
    }
}
