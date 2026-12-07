using System.Collections.Generic;
using System.Text;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>背包弹窗：道具页签读取服务器背包，其余页签保留占位空态。</summary>
    public sealed class BagPanel : UIPanel
    {
        private static readonly string[] EmptyTexts = { "什么都没有哦", "暂无称号", "暂无头像框", "暂无碎片" };

        private readonly Button[] _tabButtons = new Button[EmptyTexts.Length];
        private Text _contentText;
        private int _selected;
        private readonly List<string> _itemLines = new List<string>();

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
            ShopReq.ListInventory(resp =>
            {
                _itemLines.Clear();
                foreach (var item in resp.Items)
                {
                    string line = $"{item.Name} ×{item.Quantity}";
                    if (!string.IsNullOrEmpty(item.Description)) line += $"    {item.Description}";
                    _itemLines.Add(line);
                }
                Render();
            }, message => AppBootstrap.ShowToast(message));
        }

        private void Select(int index)
        {
            _selected = index;
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] == null) continue;
                var image = _tabButtons[i].GetComponent<Image>();
                if (image == null) continue;
                image.color = i == index
                    ? new Color(0.98f, 0.78f, 0.31f, 1f)
                    : new Color(0.36f, 0.62f, 0.58f, 1f);
            }

            Render();
        }

        private void Render()
        {
            if (_contentText == null) return;

            if (_selected != 0 || _itemLines.Count == 0)
            {
                _contentText.text = _selected < EmptyTexts.Length ? EmptyTexts[_selected] : EmptyTexts[0];
                _contentText.alignment = TextAnchor.MiddleCenter;
                return;
            }

            _contentText.alignment = TextAnchor.UpperLeft;
            _contentText.horizontalOverflow = HorizontalWrapMode.Wrap;
            var builder = new StringBuilder();
            for (int i = 0; i < _itemLines.Count; i++)
            {
                if (i > 0) builder.Append('\n');
                builder.Append(_itemLines[i]);
            }
            _contentText.text = builder.ToString();
        }
    }
}
