using System;
using System.Collections.Generic;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 运行时构建的通用选项面板：用于选择吃法、选择比牌列等需要多选一的场景。
    /// 无预制件时由 UIManager 运行时创建，关闭后自动销毁。
    /// </summary>
    public sealed class ActionChoicePanel : UIPanel
    {
        public sealed class Item
        {
            public string Label = string.Empty;
            public string Detail = string.Empty;
            public bool Recommended;
        }

        public sealed class Args
        {
            public string Title = "请选择";
            public string Subtitle = string.Empty;
            public readonly List<Item> Items = new List<Item>();
            public Action<int> OnPick;
        }

        private RectTransform _content;
        private Text _titleText;
        private Args _args;

        protected override void Awake()
        {
            base.Awake();
            RuntimeUi.BuildModal(this, "请选择", new Vector2(880f, 1100f), out _content);

            var title = transform.Find("Panel/Title");
            if (title != null) _titleText = title.GetComponent<Text>();
        }

        protected override void OnOpen(object args)
        {
            _args = args as Args ?? new Args();
            if (_titleText != null) _titleText.text = string.IsNullOrEmpty(_args.Title) ? "请选择" : _args.Title;
            Rebuild();
        }

        private void Rebuild()
        {
            for (int i = _content.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_content.GetChild(i).gameObject);

            if (!string.IsNullOrEmpty(_args.Subtitle))
            {
                RuntimeUi.CreateText("Subtitle", _content, _args.Subtitle, 24, RuntimeUi.MutedColor,
                    TextAnchor.MiddleCenter, new Vector2(760f, 64f), new Vector2(0f, 432f), true);
            }

            var scroll = RuntimeUi.CreateScrollView("Choices", _content, new Vector2(800f, 800f),
                new Vector2(0f, -50f), out var list);
            scroll.scrollSensitivity = 24f;

            const float itemHeight = 96f;
            const float gap = 8f;
            // 严格按实际排版高度设置，避免内容下方出现大片空白和可拖动的假区间。
            float contentHeight = Mathf.Max(1f, _args.Items.Count * (itemHeight + gap) + gap);
            list.sizeDelta = new Vector2(0f, contentHeight);

            float top = -gap;
            for (int i = 0; i < _args.Items.Count; i++)
            {
                var item = _args.Items[i];
                int index = i;

                Color color = item.Recommended ? RuntimeUi.ButtonAccent : RuntimeUi.ButtonColor;
                var button = RuntimeUi.CreateButton("Choice" + i, list, string.Empty, 28,
                    new Vector2(740f, itemHeight), Vector2.zero, () => Pick(index), color);

                var rect = (RectTransform)button.transform;
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, top);
                top -= itemHeight + gap;

                Color textColor = item.Recommended ? new Color32(0x3A, 0x2E, 0x10, 0xFF) : RuntimeUi.TextColor;
                string label = item.Label + (item.Recommended ? " · 推荐" : string.Empty);
                var nameLabel = RuntimeUi.CreateText("Name", button.transform, label, 28, textColor,
                    TextAnchor.MiddleLeft, new Vector2(700f, 40f), new Vector2(0f, 18f));
                // 固定宽度的文本用 Best Fit 自动缩字号，避免文字溢出被裁掉。
                nameLabel.resizeTextForBestFit = true;
                nameLabel.resizeTextMinSize = 16;
                nameLabel.resizeTextMaxSize = 28;

                if (!string.IsNullOrEmpty(item.Detail))
                {
                    var detailLabel = RuntimeUi.CreateText("Detail", button.transform, item.Detail, 23,
                        item.Recommended ? new Color32(0x4A, 0x3C, 0x16, 0xFF) : RuntimeUi.MutedColor,
                        TextAnchor.MiddleLeft, new Vector2(700f, 34f), new Vector2(0f, -22f));
                    detailLabel.resizeTextForBestFit = true;
                    detailLabel.resizeTextMinSize = 14;
                    detailLabel.resizeTextMaxSize = 23;
                }
            }

            // 打开时回到列表顶部，与战绩列表保持一致。
            scroll.StopMovement();
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void Pick(int index)
        {
            var callback = _args != null ? _args.OnPick : null;
            Close();
            callback?.Invoke(index);
        }
    }
}
