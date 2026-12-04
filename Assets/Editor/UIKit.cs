using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>编辑器侧 UI 搭建工具：全部使用组件 + 文字占位，方便后期替换美术资源。</summary>
    public static class UIKit
    {
        public static readonly Color BgDark = new Color32(0x0D, 0x22, 0x20, 0xFF);
        public static readonly Color PanelBg = new Color32(0x1B, 0x3A, 0x37, 0xFF);
        public static readonly Color PanelBgLight = new Color32(0x27, 0x4C, 0x47, 0xFF);
        public static readonly Color Gold = new Color32(0xF2, 0xC1, 0x4C, 0xFF);
        public static readonly Color Blue = new Color32(0x3E, 0x8E, 0xD8, 0xFF);
        public static readonly Color Green = new Color32(0x4C, 0xA9, 0x8B, 0xFF);
        public static readonly Color Red = new Color32(0xD2, 0x5B, 0x4B, 0xFF);
        public static readonly Color Gray = new Color32(0x8A, 0x9C, 0x97, 0xFF);
        public static readonly Color White = new Color32(0xF5, 0xF7, 0xF6, 0xFF);

        private const string CjkFontPath = "Assets/Resources/Fonts/SimHei.ttf";

        /// <summary>
        /// 统一使用带中文字形的字体。内置 LegacyRuntime/Arial 没有中文字形，
        /// WebGL / 微信小游戏没有系统字体回退，中文会整段消失。
        /// </summary>
        public static Font Font
        {
            get
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(CjkFontPath);
                if (font == null) font = Resources.Load<Font>("Fonts/SimHei");
                return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
        }

        public static RectTransform Create(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            if (parent != null) rect.SetParent(parent, false);
            return rect;
        }

        public static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        public static Image AddImage(Transform parent, string name, Color color)
        {
            var rect = Create(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        public static Text AddText(Transform parent, string name, string content, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var rect = Create(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.text = content;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static Button AddButton(Transform parent, string name, string label, Color background, int fontSize = 36)
        {
            var image = AddImage(parent, name, background);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            button.colors = colors;

            var text = AddText(image.transform, "Label", label, fontSize, White);
            Stretch((RectTransform)text.transform, 10f, 6f, 10f, 6f);
            return button;
        }

        public static InputField AddInput(Transform parent, string name, string placeholder, bool password)
        {
            var image = AddImage(parent, name, new Color(1f, 1f, 1f, 0.95f));
            var field = image.gameObject.AddComponent<InputField>();

            var text = AddText(image.transform, "Text", string.Empty, 32, Color.black, TextAnchor.MiddleLeft);
            Stretch((RectTransform)text.transform, 24f, 6f, 24f, 6f);

            var hint = AddText(image.transform, "Placeholder", placeholder, 32, new Color(0.45f, 0.45f, 0.45f), TextAnchor.MiddleLeft);
            Stretch((RectTransform)hint.transform, 24f, 6f, 24f, 6f);

            field.textComponent = text;
            field.placeholder = hint;
            if (password) field.contentType = InputField.ContentType.Password;
            return field;
        }

        public static void SetRef(Component target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[生成器] 字段不存在: {target.GetType().Name}.{field}");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetInt(Component target, string field, int value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[生成器] 字段不存在: {target.GetType().Name}.{field}");
                return;
            }
            prop.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetString(Component target, string field, string value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[生成器] 字段不存在: {target.GetType().Name}.{field}");
                return;
            }
            prop.stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetRefArray(Component target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[生成器] 字段不存在: {target.GetType().Name}.{field}");
                return;
            }
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetIntArray(Component target, string field, int[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[生成器] 字段不存在: {target.GetType().Name}.{field}");
                return;
            }
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).intValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void EnsureFolder(string assetPath)
        {
            var parts = assetPath.Replace('\\', '/').Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length - 1; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        public static GameObject SavePrefab(GameObject root, string path)
        {
            EnsureFolder(path);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>创建弹窗通用框架：遮罩 + 面板 + 标题 + 关闭按钮。</summary>
        public static RectTransform CreatePopupFrame(string title, Vector2 size,
            out CanvasGroup canvasGroup, out Button closeButton, out Button maskButton, out RectTransform panel)
        {
            var root = Create(title + "Root", null);
            root.sizeDelta = new Vector2(1080f, 1920f);
            canvasGroup = root.gameObject.AddComponent<CanvasGroup>();

            var maskImage = AddImage(root, "Mask", new Color(0f, 0f, 0f, 0.68f));
            Stretch((RectTransform)maskImage.transform);
            maskButton = maskImage.gameObject.AddComponent<Button>();
            maskButton.targetGraphic = maskImage;
            maskButton.transition = Selectable.Transition.None;

            var panelImage = AddImage(root, "Panel", PanelBg);
            panel = (RectTransform)panelImage.transform;
            Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);

            var titleBar = AddImage(panel, "TitleBar", Gold);
            var titleRect = (RectTransform)titleBar.transform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = Vector2.zero;
            titleRect.sizeDelta = new Vector2(0f, 100f);

            var titleText = AddText(titleBar.transform, "Title", title, 42, new Color32(0x3A, 0x2A, 0x10, 0xFF));
            Stretch((RectTransform)titleText.transform, 0f, 0f, 0f, 0f);

            closeButton = AddButton(panel, "CloseButton", "X", Red, 40);
            Place((RectTransform)closeButton.transform, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(-52f, -52f), new Vector2(72f, 72f));

            return root;
        }
    }
}
