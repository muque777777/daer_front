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

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
        }

        protected virtual void Update()
        {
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
                    // 庄 / 爆牌 / 已准备 可同时存在，用「·」拼接展示。
                    string tags = string.Empty;
                    if (seat.IsDealer) tags = "庄";
                    if (seat.Bao) tags = tags.Length == 0 ? "爆" : tags + "·爆";
                    if (tags.Length == 0 && seat.Ready) tags = "已准备";
                    stateText.text = tags;
                }
            }
            if (offlineMask != null) offlineMask.SetActive(!seat.Online);
            SetActive(cardCountText != null ? cardCountText.gameObject : null, seat.CardCount > 0);
        }

        public void SetEmpty(string tip = "等待加入")
        {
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
