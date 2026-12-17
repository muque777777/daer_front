using ChangPai.Core;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>牌桌座位视图：昵称、金币、分数、剩余手牌数、在线/准备状态。</summary>
    public class SeatView : MonoBehaviour
    {
        [SerializeField] private Text nameText;
        [SerializeField] private Text goldText;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text cardCountText;
        [SerializeField] private Text stateText;
        [SerializeField] private Image avatarImage;
        [SerializeField] private GameObject offlineMask;
        [SerializeField] private GameObject infoRoot;
        [Tooltip("当前操作玩家的呼吸头像框；未配置时运行时自动创建")]
        [SerializeField] private Image activeFrame;

        private static readonly Color FramePulse = new Color(1f, 0.84f, 0.33f, 0.6f);
        private bool _isCurrent;
        private bool _frameChecked;

        /// <summary>当前是否轮到该座位操作（头像显示呼吸框）。</summary>
        public bool IsCurrent => _isCurrent;

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
        }

        protected virtual void Update()
        {
            if (!_isCurrent || activeFrame == null) return;

            // 呼吸式脉冲：透明度与轻微缩放循环变化，标记当前操作玩家。
            float pulse = (Mathf.Sin(Time.unscaledTime * 4.2f) + 1f) * 0.5f;
            var color = FramePulse;
            color.a = Mathf.Lerp(0.22f, 0.95f, pulse);
            activeFrame.color = color;

            float scale = Mathf.Lerp(0.98f, 1.05f, pulse);
            activeFrame.rectTransform.localScale = new Vector3(scale, scale, 1f);
        }

        protected virtual void OnDisable()
        {
        }

        protected virtual void OnDestroy()
        {
        }

        public void Bind(SeatInfo seat)
        {
            if (seat == null)
            {
                SetEmpty();
                return;
            }

            SetActive(infoRoot, true);
            if (nameText != null) nameText.text = seat.Nickname;
            if (avatarImage != null) AvatarLoader.Load(seat.AvatarUrl, avatarImage);
            if (goldText != null) goldText.text = seat.Gold > 0 ? $"金币 {NumberFormat.Compact(seat.Gold)}" : string.Empty;
            if (scoreText != null) scoreText.text = $"累计 {seat.Score:+#;-#;0}";
            if (cardCountText != null) cardCountText.text = seat.CardCount > 0 ? $"{seat.CardCount} 张" : string.Empty;
            if (stateText != null)
            {
                if (!seat.Online) stateText.text = "离线";
                else if (seat.Out) stateText.text = "已胡";
                else
                {
                    // 庄 / 爆牌 / 托管 / 已准备 可同时存在，用「·」拼接展示。
                    string tags = string.Empty;
                    if (seat.IsDealer) tags = "庄";
                    if (seat.Bao) tags = tags.Length == 0 ? "爆" : tags + "·爆";
                    // 已离开的玩家由服务端托管代打，标签只显示「已离开」，避免和「托管」重复。
                    if (seat.Trustee && !seat.Left) tags = tags.Length == 0 ? "托管" : tags + "·托管";
                    if (seat.Left) tags = tags.Length == 0 ? "已离开" : tags + "·已离开";
                    if (tags.Length == 0 && seat.Ready) tags = "已准备";
                    stateText.text = tags;
                }
            }
            if (offlineMask != null) offlineMask.SetActive(!seat.Online);
            SetActive(cardCountText != null ? cardCountText.gameObject : null, seat.CardCount > 0);
        }

        /// <summary>标记当前操作玩家：头像外圈显示呼吸框。</summary>
        public void SetCurrent(bool active)
        {
            EnsureActiveFrame();
            _isCurrent = active;
            if (activeFrame == null) return;

            activeFrame.gameObject.SetActive(active);
            activeFrame.rectTransform.localScale = Vector3.one;
            if (active) activeFrame.color = FramePulse;
        }

        /// <summary>首次需要时在 Avatar 背后创建略大的金色外框（预制件未配置时兜底）。</summary>
        private void EnsureActiveFrame()
        {
            if (activeFrame != null || _frameChecked) return;
            _frameChecked = true;
            if (avatarImage == null) return;

            var avatarRect = avatarImage.rectTransform;
            var parent = avatarRect.parent;
            if (parent == null) return;

            var existing = parent.Find("ActiveFrame");
            if (existing != null) activeFrame = existing.GetComponent<Image>();
            if (activeFrame == null)
            {
                var go = new GameObject("ActiveFrame", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)go.transform;
                rect.SetParent(parent, false);
                rect.anchorMin = avatarRect.anchorMin;
                rect.anchorMax = avatarRect.anchorMax;
                rect.pivot = avatarRect.pivot;
                rect.localScale = Vector3.one;

                Vector2 grow = new Vector2(16f, 16f);
                rect.sizeDelta = avatarRect.sizeDelta + grow;
                // 以 Avatar 中心为基准四周外扩，保持边框均匀。
                rect.anchoredPosition = avatarRect.anchoredPosition
                    + new Vector2((avatarRect.pivot.x - 0.5f) * grow.x, (avatarRect.pivot.y - 0.5f) * grow.y);
                rect.SetSiblingIndex(avatarRect.GetSiblingIndex());

                activeFrame = go.GetComponent<Image>();
                activeFrame.raycastTarget = false;
            }

            activeFrame.color = FramePulse;
            activeFrame.gameObject.SetActive(_isCurrent);
        }

        public void SetEmpty(string tip = "等待加入")
        {
            SetCurrent(false);
            SetActive(infoRoot, true);
            if (nameText != null) nameText.text = tip;
            if (avatarImage != null) AvatarLoader.Load(string.Empty, avatarImage);
            if (goldText != null) goldText.text = string.Empty;
            if (scoreText != null) scoreText.text = string.Empty;
            if (cardCountText != null) cardCountText.text = string.Empty;
            if (stateText != null) stateText.text = string.Empty;
            if (offlineMask != null) offlineMask.SetActive(false);
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null) target.SetActive(active);
        }
    }
}
