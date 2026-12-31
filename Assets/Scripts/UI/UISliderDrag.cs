using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>横向拖动滑块：用于弹窗里的音效/音乐音量条。</summary>
    public sealed class UISliderDrag : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [SerializeField] private RectTransform handleRect;
        [SerializeField] private Image fillImage;
        [SerializeField, Range(0f, 1f)] private float value = 1f;

        public event Action<float> ValueChanged;

        public float Value => value;

        private void Awake()
        {
            if (handleRect == null) handleRect = transform.Find("Knob") as RectTransform;
            if (fillImage == null)
            {
                var fill = transform.Find("Track/Fill");
                if (fill != null) fillImage = fill.GetComponent<Image>();
            }
            ApplyVisual();
        }

        public void SetValueWithoutNotify(float newValue)
        {
            value = Mathf.Clamp01(newValue);
            ApplyVisual();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            UpdateFromPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            UpdateFromPointer(eventData);
        }

        private void UpdateFromPointer(PointerEventData eventData)
        {
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out var local))
                return;

            float width = rect.rect.width;
            float handleWidth = HandleWidth;
            float usable = Mathf.Max(1f, width - handleWidth);
            float t = Mathf.Clamp01((local.x + width * 0.5f - handleWidth * 0.5f) / usable);
            if (Mathf.Approximately(t, value)) return;

            value = t;
            ApplyVisual();
            ValueChanged?.Invoke(value);
        }

        private float HandleWidth
        {
            get
            {
                if (handleRect == null) return 0f;
                float width = handleRect.rect.width;
                if (width <= 0f) width = handleRect.sizeDelta.x;
                return width;
            }
        }

        private void ApplyVisual()
        {
            var rect = (RectTransform)transform;
            float width = rect.rect.width;
            float handleWidth = HandleWidth;
            if (handleRect != null)
                handleRect.anchoredPosition = new Vector2(handleWidth * 0.5f + value * Mathf.Max(0f, width - handleWidth), 0f);
            if (fillImage != null) fillImage.fillAmount = value;
        }
    }
}
