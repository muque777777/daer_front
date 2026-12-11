using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 按住说话按钮：按下开始、松开结束，手指上滑超过阈值视为取消。
    /// 不使用 Button.onClick，配合录音逻辑使用。
    /// </summary>
    public sealed class HoldToTalkButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        /// <summary>上滑取消的判定距离（屏幕像素）。</summary>
        private const float CancelDistance = 90f;

        /// <summary>按下时回调。</summary>
        public event Action Pressed;

        /// <summary>松开时回调；参数 true 表示上滑取消。</summary>
        public event Action<bool> Released;

        /// <summary>取消状态变化时回调。</summary>
        public event Action<bool> CancelChanged;

        private Selectable _selectable;
        private int _pointerId = -1;
        private Vector2 _startPosition;
        private bool _cancelled;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != -1) return;
            if (_selectable != null && !_selectable.interactable) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;

            _pointerId = eventData.pointerId;
            _startPosition = eventData.position;
            _cancelled = false;
            Pressed?.Invoke();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;

            bool cancelled = eventData.position.y - _startPosition.y > CancelDistance;
            if (cancelled == _cancelled) return;

            _cancelled = cancelled;
            CancelChanged?.Invoke(_cancelled);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;

            bool cancelled = _cancelled;
            _pointerId = -1;
            _cancelled = false;
            CancelChanged?.Invoke(false);
            Released?.Invoke(cancelled);
        }
    }
}
