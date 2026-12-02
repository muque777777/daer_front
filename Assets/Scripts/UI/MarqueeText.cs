using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>跑马灯：内容水平循环滚动。需要父节点带 RectMask2D。</summary>
    public class MarqueeText : MonoBehaviour
    {
        [SerializeField] private RectTransform content;
        [SerializeField] private float speed = 80f;
        [SerializeField] private float gap = 160f;

        private float _width;

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
            Measure();
        }

        private void Measure()
        {
            if (content == null) return;
            var text = content.GetComponent<Text>();
            _width = text != null ? text.preferredWidth : content.rect.width;
        }

        protected virtual void Update()
        {
            if (content == null) return;
            if (_width <= 0f) Measure();

            content.anchoredPosition -= new Vector2(speed * Time.unscaledDeltaTime, 0f);
            if (content.anchoredPosition.x < -_width - gap)
                content.anchoredPosition = new Vector2(gap, content.anchoredPosition.y);
        }

        protected virtual void OnDisable()
        {
        }

        protected virtual void OnDestroy()
        {
        }

        public void SetText(string text)
        {
            var label = content != null ? content.GetComponent<Text>() : null;
            if (label != null) label.text = text;
            Measure();
            if (content != null) content.anchoredPosition = new Vector2(gap, content.anchoredPosition.y);
        }
    }
}
