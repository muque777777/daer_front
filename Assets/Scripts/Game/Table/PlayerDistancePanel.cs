using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 玩家距离弹窗：按示意图展示两名玩家与自己的位置关系，
    /// 三条连线中点上标注客户端计算好的直线距离。
    /// </summary>
    public sealed class PlayerDistancePanel : UIPanel
    {
        /// <summary>打开面板时传入的数据（名称与三条边的距离文案）。</summary>
        public sealed class Args
        {
            public string Player1Name = "玩家1";
            public string Player2Name = "玩家2";
            public string SelfName = "自己";
            public string Distance12 = "未知";    // 玩家1 <-> 玩家2
            public string DistanceSelf1 = "未知"; // 自己 <-> 玩家1
            public string DistanceSelf2 = "未知"; // 自己 <-> 玩家2
        }

        private RectTransform _card1;
        private RectTransform _card2;
        private RectTransform _cardSelf;

        private Text _name1;
        private Text _name2;
        private Text _nameSelf;

        private Text _distance12;
        private Text _distanceSelf1;
        private Text _distanceSelf2;

        private Image _line12;
        private Image _lineSelf1;
        private Image _lineSelf2;

        protected override void Awake()
        {
            base.Awake();

            _card1 = this.FindComponent<RectTransform>("Panel/Content/Card1");
            _card2 = this.FindComponent<RectTransform>("Panel/Content/Card2");
            _cardSelf = this.FindComponent<RectTransform>("Panel/Content/CardSelf");

            _name1 = this.FindComponent<Text>("Panel/Content/Card1/_txtName");
            _name2 = this.FindComponent<Text>("Panel/Content/Card2/_txtName");
            _nameSelf = this.FindComponent<Text>("Panel/Content/CardSelf/_txtName");

            _distance12 = this.FindComponent<Text>("Panel/Content/_txtDist12");
            _distanceSelf1 = this.FindComponent<Text>("Panel/Content/_txtDistSelf1");
            _distanceSelf2 = this.FindComponent<Text>("Panel/Content/_txtDistSelf2");

            _line12 = this.FindComponent<Image>("Panel/Content/_imgLine12");
            _lineSelf1 = this.FindComponent<Image>("Panel/Content/_imgLineSelf1");
            _lineSelf2 = this.FindComponent<Image>("Panel/Content/_imgLineSelf2");
        }

        protected override void OnOpen(object args)
        {
            var data = args as Args ?? new Args();

            if (_name1 != null) _name1.text = data.Player1Name;
            if (_name2 != null) _name2.text = data.Player2Name;
            if (_nameSelf != null) _nameSelf.text = data.SelfName;

            if (_distance12 != null) _distance12.text = data.Distance12;
            if (_distanceSelf1 != null) _distanceSelf1.text = data.DistanceSelf1;
            if (_distanceSelf2 != null) _distanceSelf2.text = data.DistanceSelf2;

            DrawLine(_line12, _card1, _card2);
            DrawLine(_lineSelf1, _card1, _cardSelf);
            DrawLine(_lineSelf2, _card2, _cardSelf);

            PlaceLabel(_distance12, _card1, _card2, new Vector2(0f, 34f));
            PlaceLabel(_distanceSelf1, _card1, _cardSelf, new Vector2(-54f, 0f));
            PlaceLabel(_distanceSelf2, _card2, _cardSelf, new Vector2(54f, 0f));
        }

        /// <summary>把细线拉伸并旋转到两个卡片中心之间。</summary>
        private static void DrawLine(Image line, RectTransform from, RectTransform to)
        {
            if (line == null || from == null || to == null) return;

            Vector2 start = from.anchoredPosition;
            Vector2 end = to.anchoredPosition;
            Vector2 direction = end - start;

            var rect = line.rectTransform;
            rect.anchoredPosition = (start + end) * 0.5f;
            rect.sizeDelta = new Vector2(direction.magnitude, rect.sizeDelta.y);
            rect.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }

        /// <summary>把距离文本放到两个卡片中心连线的中点并做偏移。</summary>
        private static void PlaceLabel(Text label, RectTransform from, RectTransform to, Vector2 offset)
        {
            if (label == null || from == null || to == null) return;
            label.rectTransform.anchoredPosition = (from.anchoredPosition + to.anchoredPosition) * 0.5f + offset;
        }
    }
}
