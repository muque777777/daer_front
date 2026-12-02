using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 所有面板的基类：统一处理显示/关闭、遮罩点击、关闭按钮与打开渐显，
    /// 并把 Unity 生命周期与面板生命周期全部开放为 virtual，子类按需重写即可。
    /// 面板关闭后由 UIManager 负责销毁，避免大量隐藏实例堆积。
    /// </summary>
    public abstract class UIPanel : MonoBehaviour
    {
        private CanvasGroup _canvasGroup;
        private Action<UIPanel> _closedCallback;
        private Coroutine _animation;

        public bool IsOpen { get; private set; }

        /// <summary>面板关闭时触发（在 UIManager 销毁实例之前）。</summary>
        public event Action<UIPanel> Closed;

        // ============================== Unity 生命周期（子类可重写） ==============================

        protected virtual void Awake()
        {
            _canvasGroup = GetComponent<CanvasGroup>();
            if (_canvasGroup == null) _canvasGroup = gameObject.AddComponent<CanvasGroup>();

            var closeButton = this.FindComponent<Button>("Panel/CloseButton");
            if (closeButton != null) closeButton.onClick.AddListener(Close);

            var maskButton = this.FindComponent<Button>("Mask");
            if (maskButton != null) maskButton.onClick.AddListener(Close);
        }

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
        }

        protected virtual void Update()
        {
        }

        protected virtual void LateUpdate()
        {
        }

        protected virtual void FixedUpdate()
        {
        }

        protected virtual void OnDisable()
        {
        }

        protected virtual void OnDestroy()
        {
        }

        // ============================== 面板生命周期（子类可重写） ==============================

        public void Open(object args)
        {
            OnPreOpen(args);

            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            IsOpen = true;

            OnOpen(args);
            PlayFadeIn(args);
        }

        public void Close()
        {
            if (!IsOpen) return;

            OnPreClose();
            IsOpen = false;
            OnClose();
            OnClosed();
            Closed?.Invoke(this);
            _closedCallback?.Invoke(this);
        }

        /// <summary>即将打开（节点仍未激活），可在这里准备/校验参数。</summary>
        protected virtual void OnPreOpen(object args)
        {
        }

        /// <summary>打开后（节点已激活并置于最上层），处理数据刷新与按钮绑定。</summary>
        protected virtual void OnOpen(object args)
        {
        }

        /// <summary>打开动画结束时触发；无动画（编辑器或缺少 CanvasGroup）时立即触发。</summary>
        protected virtual void OnOpened(object args)
        {
        }

        /// <summary>即将关闭，此时面板仍然可见。</summary>
        protected virtual void OnPreClose()
        {
        }

        /// <summary>关闭时（IsOpen 已置为 false），可在这里停止协程/计时器。</summary>
        protected virtual void OnClose()
        {
        }

        /// <summary>关闭完成，紧接着 UIManager 会销毁面板实例。</summary>
        protected virtual void OnClosed()
        {
        }

        // ============================== 内部实现 ==============================

        public void BindClosed(Action<UIPanel> callback)
        {
            _closedCallback = callback;
        }

        private void PlayFadeIn(object args)
        {
            if (_canvasGroup == null)
            {
                OnOpened(args);
                return;
            }

            _canvasGroup.alpha = 0f;
            _canvasGroup.blocksRaycasts = true;
            _canvasGroup.interactable = true;

            if (!Application.isPlaying)
            {
                _canvasGroup.alpha = 1f;
                OnOpened(args);
                return;
            }

            if (_animation != null) StopCoroutine(_animation);
            _animation = StartCoroutine(FadeIn(args));
        }

        private IEnumerator FadeIn(object args)
        {
            const float duration = 0.12f;
            float time = 0f;
            while (time < duration)
            {
                time += Time.unscaledDeltaTime;
                _canvasGroup.alpha = Mathf.Clamp01(time / duration);
                yield return null;
            }

            _canvasGroup.alpha = 1f;
            _animation = null;
            OnOpened(args);
        }
    }
}
