using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>背包弹窗：道具/称号/头像框/碎片 四个页签（占位空态）。控件运行时按层级查找。</summary>
    public sealed class BagPanel : UIPanel
    {
        private static readonly string[] EmptyTexts = { "什么都没有哦", "暂无称号", "暂无头像框", "暂无碎片" };

        private readonly Button[] _tabButtons = new Button[EmptyTexts.Length];
        private Text _contentText;

        protected override void Awake()
        {
            base.Awake();

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                _tabButtons[i] = this.FindComponent<Button>($"Panel/Content/_btnTab{i}");
                if (_tabButtons[i] == null) continue;

                int index = i;
                _tabButtons[i].onClick.AddListener(() => Select(index));
            }

            _contentText = this.FindComponent<Text>("Panel/Content/BagArea/_txtEmpty");
        }

        protected override void OnOpen(object args)
        {
            Select(0);
        }

        private void Select(int index)
        {
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] == null) continue;
                var image = _tabButtons[i].GetComponent<Image>();
                if (image == null) continue;
                image.color = i == index
                    ? new Color(0.98f, 0.78f, 0.31f, 1f)
                    : new Color(0.36f, 0.62f, 0.58f, 1f);
            }

            if (_contentText != null)
                _contentText.text = index < EmptyTexts.Length ? EmptyTexts[index] : "什么都没有哦";
        }
    }
}
