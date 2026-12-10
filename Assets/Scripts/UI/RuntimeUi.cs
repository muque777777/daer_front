using System;
using ChangPai.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 运行时 UI 构建工具：给没有预制件的新面板提供统一的遮罩、窗口、文本、按钮和滚动列表。
    /// 只服务于代码构建的面板，不参与已有预制件布局。
    /// </summary>
    public static class RuntimeUi
    {
        public static readonly Color PanelColor = new Color32(0x0B, 0x27, 0x21, 0xF2);
        public static readonly Color ButtonColor = new Color32(0x1F, 0x6F, 0x5B, 0xFF);
        public static readonly Color ButtonAccent = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        public static readonly Color TextColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        public static readonly Color MutedColor = new Color32(0x9F, 0xB8, 0xAE, 0xFF);

        public static RectTransform CreateRect(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            rect.localScale = Vector3.one;
            return rect;
        }

        public static Image CreateImage(string name, Transform parent, Color color, Vector2 size, Vector2 position)
        {
            var image = CreateRect(name, parent, size, position).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text CreateText(string name, Transform parent, string content, int fontSize, Color color,
            TextAnchor anchor, Vector2 size, Vector2 position, bool wrap = false)
        {
            var text = CreateRect(name, parent, size, position).gameObject.AddComponent<Text>();
            text.font = UiFont.Default;
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = anchor;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            text.verticalOverflow = wrap ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            return text;
        }

        public static Button CreateButton(string name, Transform parent, string label, int fontSize,
            Vector2 size, Vector2 position, Action onClick, Color? background = null)
        {
            var image = CreateImage(name, parent, background ?? ButtonColor, size, position);
            image.raycastTarget = true;

            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            image.gameObject.AddComponent<ButtonClickAudio>();
            if (onClick != null) button.onClick.AddListener(() => onClick());

            CreateText("Label", image.transform, label ?? string.Empty, fontSize, TextColor,
                TextAnchor.MiddleCenter, size, Vector2.zero);
            return button;
        }

        public static InputField CreateInputField(string name, Transform parent, string placeholder,
            Vector2 size, Vector2 position)
        {
            var image = CreateImage(name, parent, new Color(1f, 1f, 1f, 0.9f), size, position);
            image.raycastTarget = true;

            var field = image.gameObject.AddComponent<InputField>();
            field.targetGraphic = image;
            field.lineType = InputField.LineType.SingleLine;

            var text = CreateText("Text", image.transform, string.Empty, 28, new Color32(0x11, 0x22, 0x1D, 0xFF),
                TextAnchor.MiddleLeft, new Vector2(size.x - 24f, size.y), Vector2.zero);
            var hint = CreateText("Placeholder", image.transform, placeholder, 28, new Color(0.2f, 0.25f, 0.23f, 0.7f),
                TextAnchor.MiddleLeft, new Vector2(size.x - 24f, size.y), Vector2.zero);

            field.textComponent = text;
            field.placeholder = hint;
            return field;
        }

        /// <summary>创建「全屏遮罩 + 居中窗口 + 标题 + 关闭按钮」，返回窗口节点。</summary>
        public static RectTransform BuildModal(UIPanel owner, string title, Vector2 panelSize, out RectTransform content)
        {
            var root = owner.transform;

            var mask = CreateImage("Mask", root, new Color(0f, 0f, 0f, 0.62f), new Vector2(1080f, 1920f), Vector2.zero);
            mask.rectTransform.anchorMin = Vector2.zero;
            mask.rectTransform.anchorMax = Vector2.one;
            mask.rectTransform.offsetMin = Vector2.zero;
            mask.rectTransform.offsetMax = Vector2.zero;
            mask.raycastTarget = true;
            var maskButton = mask.gameObject.AddComponent<Button>();
            maskButton.targetGraphic = mask;
            maskButton.transition = Selectable.Transition.None;
            maskButton.onClick.AddListener(owner.Close);

            var panel = CreateImage("Panel", root, PanelColor, panelSize, Vector2.zero);
            panel.raycastTarget = true;

            CreateText("Title", panel.transform, title, 42, ButtonAccent, TextAnchor.MiddleCenter,
                new Vector2(panelSize.x - 160f, 64f), new Vector2(0f, panelSize.y * 0.5f - 56f));

            var close = CreateButton("CloseButton", panel.transform, "×", 44,
                new Vector2(72f, 72f), new Vector2(panelSize.x * 0.5f - 56f, panelSize.y * 0.5f - 56f),
                owner.Close, new Color32(0x0A, 0x1C, 0x18, 0xFF));

            var contentRect = CreateRect("Content", panel.transform, Vector2.zero, Vector2.zero);
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.pivot = new Vector2(0.5f, 0.5f);
            contentRect.offsetMin = new Vector2(24f, 24f);
            contentRect.offsetMax = new Vector2(-24f, -100f);
            content = contentRect;
            return panel.rectTransform;
        }

        /// <summary>创建纵向滚动列表，返回内容节点（高度由调用方按行数设置）。</summary>
        public static ScrollRect CreateScrollView(string name, Transform parent, Vector2 size, Vector2 position, out RectTransform content)
        {
            var scrollImage = CreateImage(name, parent, new Color(0f, 0f, 0f, 0.16f), size, position);
            scrollImage.raycastTarget = true;

            var scroll = scrollImage.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            // Elastic：保留拖动/滑到头后的回弹手感。
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 32f;

            var viewport = CreateRect("Viewport", scrollImage.transform, size, Vector2.zero);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(8f, 8f);
            viewport.offsetMax = new Vector2(-8f, -8f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var contentRect = CreateRect("Content", viewport, new Vector2(0f, size.y), Vector2.zero);
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, size.y);

            scroll.viewport = viewport;
            scroll.content = contentRect;
            content = contentRect;
            return scroll;
        }

        public static void Destroy(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
