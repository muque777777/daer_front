using System;
using System.Collections.Generic;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 通用选项弹窗：用于选择吃法、选择比牌列等需要多选一的场景。
    /// 界面结构全部来自 Panel_ActionChoice.prefab，这里只负责按数据填充选项与控制显隐。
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

        private const string ContentPath = "Panel/Content/";
        private const string ListPath = ContentPath + "Choices/Viewport/Content";
        private const float ItemHeight = 96f;
        private const float ItemGap = 8f;

        private static readonly Color RecommendedTextColor = new Color32(0x3A, 0x2E, 0x10, 0xFF);
        private static readonly Color RecommendedDetailColor = new Color32(0x4A, 0x3C, 0x16, 0xFF);
        private static readonly Color ButtonColor = new Color32(0x1F, 0x6F, 0x5B, 0xFF);
        private static readonly Color ButtonAccent = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        private static readonly Color TextColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        private static readonly Color MutedColor = new Color32(0x9F, 0xB8, 0xAE, 0xFF);

        private Text _titleText;
        private Text _subtitleText;
        private ScrollRect _scroll;
        private RectTransform _list;
        private RectTransform _template;
        private Args _args;
        private readonly List<GameObject> _items = new List<GameObject>();

        protected override void Awake()
        {
            base.Awake();

            _titleText = this.FindComponent<Text>("Panel/TitleBar/Title");
            _subtitleText = this.FindComponent<Text>(ContentPath + "Subtitle");
            _scroll = this.FindComponent<ScrollRect>(ContentPath + "Choices");
            _list = this.FindComponent<RectTransform>(ListPath);
            _template = this.FindComponent<RectTransform>(ListPath + "/ChoiceTemplate");

            if (_template != null) _template.gameObject.SetActive(false);
            if (_subtitleText != null) _subtitleText.gameObject.SetActive(false);
        }

        protected override void OnOpen(object args)
        {
            _args = args as Args ?? new Args();
            if (_titleText != null) _titleText.text = string.IsNullOrEmpty(_args.Title) ? "请选择" : _args.Title;
            Rebuild();
        }

        private void Rebuild()
        {
            ClearItems();
            if (_list == null || _template == null) return;

            if (_subtitleText != null)
            {
                bool showSubtitle = !string.IsNullOrEmpty(_args.Subtitle);
                _subtitleText.gameObject.SetActive(showSubtitle);
                if (showSubtitle) _subtitleText.text = _args.Subtitle;
            }

            // 严格按实际排版高度设置，避免内容下方出现大片空白和可拖动的假区间。
            float contentHeight = Mathf.Max(1f, _args.Items.Count * (ItemHeight + ItemGap) + ItemGap);
            _list.sizeDelta = new Vector2(0f, contentHeight);

            float top = -ItemGap;
            for (int i = 0; i < _args.Items.Count; i++)
            {
                var item = _args.Items[i];
                int index = i;

                var rect = Instantiate(_template, _list);
                rect.gameObject.SetActive(true);
                rect.name = "Choice" + i;
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, top);
                top -= ItemHeight + ItemGap;
                _items.Add(rect.gameObject);

                var background = rect.GetComponent<Image>();
                if (background != null)
                    background.color = item.Recommended ? ButtonAccent : ButtonColor;

                var button = rect.GetComponent<Button>();
                if (button != null)
                {
                    button.targetGraphic = background;
                    button.onClick.AddListener(() => Pick(index));
                }

                var nameText = FindText(rect, "Name");
                if (nameText != null)
                {
                    nameText.text = item.Label + (item.Recommended ? " · 推荐" : string.Empty);
                    nameText.color = item.Recommended ? RecommendedTextColor : TextColor;
                    nameText.resizeTextForBestFit = true;
                    nameText.resizeTextMinSize = 16;
                    nameText.resizeTextMaxSize = 28;
                }

                var detailText = FindText(rect, "Detail");
                if (detailText != null)
                {
                    bool showDetail = !string.IsNullOrEmpty(item.Detail);
                    detailText.gameObject.SetActive(showDetail);
                    if (showDetail)
                    {
                        detailText.text = item.Detail;
                        detailText.color = item.Recommended ? RecommendedDetailColor : MutedColor;
                        detailText.resizeTextForBestFit = true;
                        detailText.resizeTextMinSize = 14;
                        detailText.resizeTextMaxSize = 23;
                    }
                }
            }

            // 打开时回到列表顶部，与战绩列表保持一致。
            if (_scroll != null)
            {
                _scroll.StopMovement();
                Canvas.ForceUpdateCanvases();
                _scroll.verticalNormalizedPosition = 1f;
            }
        }

        private static Text FindText(Transform root, string name)
        {
            var child = root.Find(name);
            return child != null ? child.GetComponent<Text>() : null;
        }

        private void ClearItems()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i] != null) Destroy(_items[i]);
            }
            _items.Clear();
        }

        private void Pick(int index)
        {
            var callback = _args != null ? _args.OnPick : null;
            Close();
            callback?.Invoke(index);
        }
    }
}
