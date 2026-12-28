using ChangPai.Core;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>牌桌座位视图：头像、金币、胡数、剩余手牌数、在线/准备状态。</summary>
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
        [Tooltip("当前操作玩家的呼吸头像框；来自座椅预制件 ActiveFrame 节点")]
        [SerializeField] private Image activeFrame;

        private static readonly Color FramePulse = new Color(1f, 0.84f, 0.33f, 0.6f);
        private static readonly Color GoldTextColor = new Color32(0xF2, 0xC7, 0x5C, 0xFF);
        private static readonly Color HuTextColor = new Color32(0xF0, 0xB0, 0x40, 0xFF);
        private bool _isCurrent;
        private bool _frameChecked;
        private bool _artApplied;
        private Text _idText;
        private Image _coinImage;
        private Image _huImage;
        private Image _bgImage;

        /// <summary>当前是否轮到该座位操作（头像显示呼吸框）。</summary>
        public bool IsCurrent => _isCurrent;

        protected virtual void Awake()
        {
            ApplyArt();
            EnsureRefs();
        }

        protected virtual void OnEnable()
        {
            ApplyArt();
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

        /// <summary>给座位预制件的装饰节点赋图：底板九宫格、头像框、积分币、胡图标。</summary>
        private void ApplyArt()
        {
            if (_artApplied) return;
            _artApplied = true;

            var bg = transform.Find("Bg");
            _bgImage = bg != null ? bg.GetComponent<Image>() : null;
            GameArt.Apply(_bgImage, "SeatPanel", false, true);

            var coin = transform.Find("Coin");
            _coinImage = coin != null ? coin.GetComponent<Image>() : null;
            GameArt.Apply(_coinImage, "ScoreIcon");

            var hu = transform.Find("Hu");
            _huImage = hu != null ? hu.GetComponent<Image>() : null;
            GameArt.Apply(_huImage, "HuIcon");

            if (activeFrame == null)
            {
                var frame = transform.Find("ActiveFrame");
                if (frame != null) activeFrame = frame.GetComponent<Image>();
            }
            if (activeFrame != null)
            {
                GameArt.Apply(activeFrame, "AvatarFrame");
                activeFrame.color = Color.white;
            }

            if (avatarImage != null) avatarImage.color = Color.white;
        }

        private void EnsureRefs()
        {
            if (_idText == null)
            {
                var idNode = transform.Find("Id");
                if (idNode != null) _idText = idNode.GetComponent<Text>();
            }
        }

        /// <summary>右侧座位镜像布局：头像在右、信息区在左。</summary>
        public void SetMirror(bool mirror)
        {
            if (!mirror) return;

            const float width = 344.4f;
            Place("ActiveFrame", new Vector2(0, 1), new Vector2(0, 1), new Vector2(width - 7f - 101f, -7f), new Vector2(101f, 101f));
            Place("Avatar", new Vector2(0, 1), new Vector2(0, 1), new Vector2(width - 9.5f - 96f, -9.5f), new Vector2(96f, 96f));
            Place("Coin", new Vector2(0, 1), new Vector2(0, 1), new Vector2(32.2f, -16f), new Vector2(44f, 45f));
            Place("Score", new Vector2(0, 1), new Vector2(0, 1), new Vector2(73.9f, -10f), new Vector2(180f, 50f), TextAnchor.MiddleLeft);
            Place("Hu", new Vector2(0, 1), new Vector2(0, 1), new Vector2(32.2f, -61f), new Vector2(29f, 35f));
            Place("Gold", new Vector2(0, 1), new Vector2(0, 1), new Vector2(73.9f, -58f), new Vector2(130f, 46f), TextAnchor.MiddleLeft);
            Place("Name", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-7f, 7f), new Vector2(150f, 28f), TextAnchor.MiddleRight);
            Place("Id", new Vector2(0, 0), new Vector2(0, 0), new Vector2(7f, 7f), new Vector2(190f, 26f), TextAnchor.MiddleLeft);
            Place("CardCount", new Vector2(0, 1), new Vector2(0, 1), new Vector2(6f, -6f), new Vector2(90f, 26f), TextAnchor.MiddleLeft);
            Place("State", new Vector2(0, 1), new Vector2(0, 1), new Vector2(6f, -30f), new Vector2(100f, 24f), TextAnchor.MiddleLeft);
        }

        private void Place(string nodeName, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, TextAnchor? align = null)
        {
            var node = transform.Find(nodeName);
            if (node == null) return;
            var rect = node as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = anchor;
                rect.anchorMax = anchor;
                rect.pivot = pivot;
                rect.anchoredPosition = pos;
                rect.sizeDelta = size;
            }
            if (align.HasValue)
            {
                var text = node.GetComponent<Text>();
                if (text != null) text.alignment = align.Value;
            }
        }

        public void Bind(SeatInfo seat)
        {
            if (seat == null)
            {
                SetEmpty();
                return;
            }

            EnsureRefs();
            SetActive(infoRoot, true);
            if (nameText != null) nameText.text = seat.Nickname;
            if (_idText != null)
            {
                long id = seat.PlayerId;
                if (id <= 0 && long.TryParse(seat.UserId, out var uid)) id = uid;
                _idText.text = id > 0 ? $"ID:{id}" : string.Empty;
            }
            if (avatarImage != null)
            {
                if (string.IsNullOrEmpty(seat.AvatarUrl)) SetDefaultAvatar();
                else AvatarLoader.Load(seat.AvatarUrl, avatarImage);
            }
            if (scoreText != null)
            {
                scoreText.text = seat.Gold > 0 ? NumberFormat.Compact(seat.Gold) : "0";
                scoreText.color = GoldTextColor;
            }
            if (goldText != null)
            {
                goldText.text = seat.Score.ToString();
                goldText.color = HuTextColor;
            }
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

        private void SetDefaultAvatar()
        {
            if (avatarImage == null) return;
            var sprite = GameArt.Load("DefaultAvatar");
            if (sprite == null) return;
            avatarImage.sprite = sprite;
            avatarImage.color = Color.white;
        }

        /// <summary>标记当前操作玩家：头像外圈显示呼吸框，非当前玩家保持静态金框。</summary>
        public void SetCurrent(bool active)
        {
            EnsureActiveFrame();
            _isCurrent = active;
            if (activeFrame == null) return;

            activeFrame.gameObject.SetActive(true);
            activeFrame.rectTransform.localScale = Vector3.one;
            activeFrame.color = active ? FramePulse : Color.white;
        }

        /// <summary>复用座椅预制件里 Avatar 背后的金色外框，缺失时只做按名字兜底查找。</summary>
        private void EnsureActiveFrame()
        {
            if (activeFrame != null || _frameChecked) return;
            _frameChecked = true;
            if (avatarImage == null) return;

            var parent = avatarImage.rectTransform.parent;
            if (parent == null) return;

            var existing = parent.Find("ActiveFrame");
            if (existing != null) activeFrame = existing.GetComponent<Image>();
            if (activeFrame == null)
            {
                Debug.LogWarning("[SeatView] 预制件缺少 ActiveFrame 节点");
                return;
            }

            GameArt.Apply(activeFrame, "AvatarFrame");
            activeFrame.color = _isCurrent ? FramePulse : Color.white;
            activeFrame.gameObject.SetActive(true);
        }

        public void SetEmpty(string tip = "等待加入")
        {
            EnsureRefs();
            SetCurrent(false);
            SetActive(infoRoot, true);
            if (nameText != null) nameText.text = tip;
            if (_idText != null) _idText.text = string.Empty;
            if (avatarImage != null) SetDefaultAvatar();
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
