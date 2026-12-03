using System;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 创建房间面板：按视频样式用代码搭建界面（无预制件），
    /// 选择结果集中保存在 <see cref="RoomRuleSettings"/>，点击「创建房间」后转成 GameRuleConfig 发给服务器。
    /// </summary>
    public sealed class CreateRoomPanel : UIPanel
    {
        private const float WindowWidth = 880f;
        private const float WindowHeight = 1180f;
        private const float ContentPadding = 40f;
        private const float ColumnWidth = 380f;
        private const float FieldHeight = 84f;
        private const float DropdownItemHeight = 54f;

        private static readonly Color PanelColor = new Color32(0x0A, 0x2B, 0x20, 0xFF);
        private static readonly Color PanelBorder = new Color32(0x1F, 0x46, 0x39, 0xFF);
        private static readonly Color FieldColor = new Color32(0x06, 0x19, 0x15, 0xFF);
        private static readonly Color FieldBorder = new Color32(0x2C, 0x4A, 0x40, 0xFF);
        private static readonly Color TitleColor = new Color32(0xEA, 0xF2, 0xEE, 0xFF);
        private static readonly Color LabelColor = new Color32(0x8F, 0xA7, 0x9E, 0xFF);
        private static readonly Color ValueColor = new Color32(0xEC, 0xF3, 0xEF, 0xFF);
        private static readonly Color GoldColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        private static readonly Color GoldButtonColor = new Color32(0xDE, 0xBE, 0x69, 0xFF);
        private static readonly Color GoldButtonText = new Color32(0x3A, 0x2E, 0x10, 0xFF);
        private static readonly Color CheckFillColor = new Color32(0x0D, 0x2A, 0x21, 0xFF);
        private static readonly Color CheckBorderColor = new Color32(0x5A, 0x73, 0x69, 0xFF);
        private static readonly Color CheckMarkColor = new Color32(0x1A, 0x2B, 0x22, 0xFF);
        private static readonly Color ListBgColor = new Color32(0xBF, 0xBF, 0xBF, 0xFF);
        private static readonly Color ListTextColor = new Color32(0x33, 0x33, 0x33, 0xFF);
        private static readonly Color ListSelectedColor = new Color32(0x19, 0x67, 0xD3, 0xFF);

        private static readonly string[] RoundsLabels = { "3 局", "6 局", "9 局", "12 局" };
        private static readonly string[] CompetitionLabels = { "不归属比赛" };
        private static readonly string[] BaseModeLabels = { "加底", "不加底" };
        private static readonly string[] ScoreCapLabels = { "48", "96", "128", "256", "280" };
        private static readonly string[] QiaLuanLabels = { "恰2 / 乱2", "恰5 / 乱6", "恰8 / 乱8", "恰8 / 乱10" };

        /// <summary>特殊玩法：界面文案与协议枚举一一对应（先左列 6 项，再右列 5 项）。</summary>
        private static readonly string[] SpecialLabels =
        {
            "三龙四坎", "三招胡", "飞天", "困归", "堂底归", "血战",
            "归", "圈", "黑开", "红底", "二维码",
        };

        private static readonly Api.SpecialPlay[] SpecialValues =
        {
            Api.SpecialPlay.SpecialThreeLongFourKan,
            Api.SpecialPlay.SpecialThreeZhaoWin,
            Api.SpecialPlay.SpecialAirFly,
            Api.SpecialPlay.SpecialKunGui,
            Api.SpecialPlay.SpecialHallBottomGui,
            Api.SpecialPlay.SpecialBloodBattle,
            Api.SpecialPlay.SpecialGui,
            Api.SpecialPlay.SpecialCircle,
            Api.SpecialPlay.SpecialBlackOpening,
            Api.SpecialPlay.SpecialRedBottom,
            Api.SpecialPlay.SpecialQrCode,
        };

        private sealed class Field
        {
            public RectTransform Root;
            public Text ValueText;
            public string[] Options;
            public int Index;
            public Action<int> OnChanged;
        }

        private sealed class CheckItem
        {
            public Image Box;
            public Image Mark;
            public bool Value;
        }

        private RoomRuleSettings _rules;
        private RectTransform _window;
        private RectTransform _content;
        private Field _baseScoreField;
        private Field _openField;
        private GameObject _dropdownBlocker;
        private GameObject _dropdownList;

        // 运行时生成的圆角/图标贴图（静态缓存，避免每次开面板重复生成）
        private static Sprite s_windowFill;
        private static Sprite s_windowOutline;
        private static Sprite s_fieldFill;
        private static Sprite s_fieldOutline;
        private static Sprite s_buttonFill;
        private static Sprite s_checkOutline;
        private static Sprite s_checkFill;
        private static Sprite s_checkMark;
        private static Sprite s_chevron;

        protected override void Awake()
        {
            Build();
            base.Awake();
        }

        protected override void OnClose()
        {
            CloseDropdown();
        }

        // ============================== 界面搭建 ==============================

        private void Build()
        {
            _rules = new RoomRuleSettings
            {
                BaseMode = Api.BaseMode.Plain,
                BaseScore = 4,
                Rounds = 3,
                ScoreCap = 96,
                QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault,
            };

            var mask = CreateImage("Mask", transform, null, new Color(0f, 0f, 0f, 0.62f), Vector2.zero, Vector2.zero);
            Stretch(mask.rectTransform);
            CreateButton(mask);

            var windowImage = CreateImage("Panel", transform, WindowFill, PanelColor,
                new Vector2(WindowWidth, WindowHeight), Vector2.zero);
            _window = windowImage.rectTransform;

            var border = CreateImage("Border", _window, WindowOutline, PanelBorder, Vector2.zero, Vector2.zero);
            Stretch(border.rectTransform);

            _content = CreateRoot("Content", _window, Vector2.zero, Vector2.zero);
            Stretch(_content, ContentPadding, ContentPadding, ContentPadding, ContentPadding);

            CreateText("Title", _content, "创建房间", 40, TitleColor,
                TextAnchor.MiddleLeft, new Vector2(800f, 60f), new Vector2(0f, 490f), FontStyle.Bold);

            BuildSelectorRows();
            BuildToggles();
            BuildSpecialPlays();
            BuildCreateButton();
        }

        private void BuildSelectorRows()
        {
            AddSelector("一场局数", -210f, 424f, 352f,
                RoundsLabels, 0, index => _rules.Rounds = RoomRuleSettings.RoundsOptions[index]);

            AddSelector("所属比赛", 210f, 424f, 352f,
                CompetitionLabels, 0, index => _rules.CompetitionId = string.Empty);

            AddSelector("底分模式", -210f, 278f, 206f,
                BaseModeLabels, 1, OnBaseModeChanged);

            _baseScoreField = AddSelector("底分", 210f, 278f, 206f,
                BuildBaseScoreLabels(), 2, OnBaseScoreChanged);

            AddSelector("封顶翻数", -210f, 132f, 60f,
                ScoreCapLabels, 1, index => _rules.ScoreCap = RoomRuleSettings.ScoreCapOptions[index]);

            AddSelector("恰乱档", 210f, 132f, 60f,
                QiaLuanLabels, 0, index => _rules.QiaLuanMode = RoomRuleSettings.QiaLuanOptions[index]);
        }

        private Field AddSelector(string title, float x, float labelY, float fieldY,
            string[] options, int index, Action<int> onChanged)
        {
            CreateText(title + "Label", _content, title, 26, LabelColor,
                TextAnchor.MiddleLeft, new Vector2(ColumnWidth, 34f), new Vector2(x, labelY));

            var fieldImage = CreateImage(title + "Field", _content, FieldFill, FieldColor,
                new Vector2(ColumnWidth, FieldHeight), new Vector2(x, fieldY));
            CreateButton(fieldImage);

            var border = CreateImage("Border", fieldImage.transform, FieldOutline, FieldBorder, Vector2.zero, Vector2.zero);
            Stretch(border.rectTransform);

            index = Mathf.Clamp(index, 0, options.Length - 1);
            var valueText = CreateInnerText(fieldImage.transform, "Value", options[index], 30, ValueColor,
                TextAnchor.MiddleLeft, 24f, 64f);

            var chevron = CreateImage("Chevron", fieldImage.transform, Chevron, GoldColor,
                new Vector2(26f, 26f), new Vector2(-34f, 0f));
            chevron.preserveAspect = true;

            var field = new Field
            {
                Root = fieldImage.rectTransform,
                ValueText = valueText,
                Options = options,
                Index = index,
                OnChanged = onChanged,
            };

            fieldImage.GetComponent<Button>().onClick.AddListener(() => OpenDropdown(field));
            return field;
        }

        private string[] BuildBaseScoreLabels()
        {
            int[] options = _rules.CurrentBaseScoreOptions;
            var labels = new string[options.Length];
            for (int i = 0; i < options.Length; i++)
                labels[i] = options[i].ToString();
            return labels;
        }

        private void OnBaseModeChanged(int index)
        {
            _rules.BaseMode = index == 1 ? Api.BaseMode.Plain : Api.BaseMode.Add;

            // 底分选项随模式变化，保证当前底分仍然合法
            int[] options = _rules.CurrentBaseScoreOptions;
            var labels = new string[options.Length];
            for (int i = 0; i < options.Length; i++)
                labels[i] = options[i].ToString();

            int baseIndex = Array.IndexOf(options, _rules.BaseScore);
            if (baseIndex < 0)
            {
                baseIndex = 0;
                _rules.BaseScore = options[0];
            }

            _baseScoreField.Options = labels;
            _baseScoreField.Index = baseIndex;
            _baseScoreField.ValueText.text = labels[baseIndex];
        }

        private void OnBaseScoreChanged(int index)
        {
            _rules.BaseScore = _rules.CurrentBaseScoreOptions[index];
        }

        private void BuildToggles()
        {
            AddCheck("自摸翻倍", -295f, -20f, 210f, _rules.SelfDrawDouble, value => _rules.SelfDrawDouble = value);
            AddCheck("放炮包赔", -75f, -20f, 210f, _rules.DiscardPayAll, value => _rules.DiscardPayAll = value);
        }

        private void BuildSpecialPlays()
        {
            CreateText("SpecialTitle", _content, "特殊玩法", 26, LabelColor,
                TextAnchor.MiddleLeft, new Vector2(760f, 34f), new Vector2(0f, -74f));

            for (int i = 0; i < SpecialLabels.Length; i++)
            {
                bool leftColumn = i < 6;
                float x = leftColumn ? -210f : 210f;
                float y = -128f - (leftColumn ? i : i - 6) * 58f;
                var play = SpecialValues[i];
                AddCheck(SpecialLabels[i], x, y, ColumnWidth, false, value =>
                {
                    if (value) _rules.SpecialPlays.Add(play);
                    else _rules.SpecialPlays.Remove(play);
                });
            }
        }

        private void AddCheck(string label, float x, float y, float width, bool initial, Action<bool> onChanged)
        {
            var root = CreateRoot(label + "Check", _content, new Vector2(width, 48f), new Vector2(x, y));
            var hitImage = root.gameObject.AddComponent<Image>();
            hitImage.color = new Color(0f, 0f, 0f, 0f);
            var button = CreateButton(hitImage);

            float leftEdge = -width * 0.5f;
            var border = CreateImage("Box", root, CheckOutline, CheckBorderColor,
                new Vector2(32f, 32f), new Vector2(leftEdge + 18f, 0f));

            var box = CreateImage("Fill", border.transform, CheckFill, CheckFillColor,
                Vector2.zero, Vector2.zero);
            Stretch(box.rectTransform, 2f, 2f, 2f, 2f);

            var mark = CreateImage("Mark", border.transform, CheckMark, CheckMarkColor,
                new Vector2(20f, 20f), Vector2.zero);
            mark.preserveAspect = true;

            CreateText("Label", root, label, 27, ValueColor, TextAnchor.MiddleLeft,
                new Vector2(width - 56f, 40f), new Vector2(leftEdge + 18f + 16f + (width - 56f) * 0.5f, 0f));

            var item = new CheckItem { Box = box, Mark = mark, Value = initial };
            ApplyCheckVisual(item);

            button.onClick.AddListener(() =>
            {
                item.Value = !item.Value;
                ApplyCheckVisual(item);
                onChanged?.Invoke(item.Value);
            });
        }

        private static void ApplyCheckVisual(CheckItem item)
        {
            if (item.Box != null) item.Box.color = item.Value ? GoldColor : CheckFillColor;
            if (item.Mark != null) item.Mark.gameObject.SetActive(item.Value);
        }

        private void BuildCreateButton()
        {
            var buttonImage = CreateImage("CreateButton", _content, ButtonFill, GoldButtonColor,
                new Vector2(780f, 88f), new Vector2(0f, -506f));
            var button = CreateButton(buttonImage);
            button.onClick.AddListener(OnCreateClicked);

            CreateText("Label", buttonImage.transform, "创建房间", 34, GoldButtonText,
                TextAnchor.MiddleCenter, new Vector2(720f, 70f), Vector2.zero, FontStyle.Bold);
        }

        private void OnCreateClicked()
        {
            Close();
            LobbyReq.CreateRoom(_rules, AppBootstrap.ShowToast);
        }

        // ============================== 下拉列表 ==============================

        private void OpenDropdown(Field field)
        {
            CloseDropdown();
            if (field == null) return;

            _openField = field;

            // 透明挡板覆盖整屏，点空白处先收起下拉；窗口内容仍在挡板下方，列表在挡板上方
            var blocker = CreateImage("DropdownBlocker", _window, null, new Color(0f, 0f, 0f, 0f),
                new Vector2(2400f, 2400f), Vector2.zero);
            var blockerButton = CreateButton(blocker);
            blockerButton.onClick.AddListener(CloseDropdown);
            _dropdownBlocker = blocker.gameObject;

            int count = field.Options.Length;
            float height = count * DropdownItemHeight;
            float y = field.Root.anchoredPosition.y - FieldHeight * 0.5f - 6f - height * 0.5f;
            float minY = -WindowHeight * 0.5f + 16f + height * 0.5f;
            if (y < minY) y = minY;

            var list = CreateImage("DropdownList", _window, FieldFill, ListBgColor,
                new Vector2(ColumnWidth, height), new Vector2(field.Root.anchoredPosition.x, y));
            _dropdownList = list.gameObject;

            for (int i = 0; i < count; i++)
            {
                int index = i;
                bool selected = i == field.Index;
                var itemImage = CreateImage("Item" + i, list.transform, null,
                    selected ? ListSelectedColor : ListBgColor,
                    new Vector2(ColumnWidth - 8f, DropdownItemHeight - 2f),
                    new Vector2(0f, height * 0.5f - DropdownItemHeight * (i + 0.5f)));
                CreateButton(itemImage).onClick.AddListener(() => SelectOption(index));

                CreateText("Text", itemImage.transform, field.Options[i], 30,
                    selected ? Color.white : ListTextColor, TextAnchor.MiddleLeft,
                    new Vector2(ColumnWidth - 60f, DropdownItemHeight), new Vector2(-10f, 0f));
            }
        }

        private void SelectOption(int index)
        {
            var field = _openField;
            CloseDropdown();
            if (field == null || index < 0 || index >= field.Options.Length) return;

            field.Index = index;
            if (field.ValueText != null) field.ValueText.text = field.Options[index];
            field.OnChanged?.Invoke(index);
        }

        private void CloseDropdown()
        {
            if (_dropdownBlocker != null) DestroyObject(_dropdownBlocker);
            if (_dropdownList != null) DestroyObject(_dropdownList);
            _dropdownBlocker = null;
            _dropdownList = null;
            _openField = null;
        }

        // ============================== 运行时 UI 工具 ==============================

        private static RectTransform CreateRoot(string name, Transform parent, Vector2 size, Vector2 position)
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

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color,
            Vector2 size, Vector2 position)
        {
            var rect = CreateRoot(name, parent, size, position);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;
            return image;
        }

        private static Text CreateText(string name, Transform parent, string content, int fontSize, Color color,
            TextAnchor anchor, Vector2 size, Vector2 position, FontStyle style = FontStyle.Normal)
        {
            var rect = CreateRoot(name, parent, size, position);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = UiFont.Default;
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = anchor;
            text.fontStyle = style;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static Text CreateInnerText(Transform parent, string name, string content, int fontSize, Color color,
            TextAnchor anchor, float leftPadding, float rightPadding)
        {
            var rect = CreateRoot(name, parent, Vector2.zero, Vector2.zero);
            Stretch(rect, leftPadding, 0f, rightPadding, 0f);

            var text = rect.gameObject.AddComponent<Text>();
            text.font = UiFont.Default;
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = anchor;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static Button CreateButton(Image image)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            return button;
        }

        private static void Stretch(RectTransform rect)
        {
            Stretch(rect, 0f, 0f, 0f, 0f);
        }

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void DestroyObject(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }

        // ============================== 运行时贴图 ==============================

        private static Sprite WindowFill => s_windowFill != null
            ? s_windowFill
            : s_windowFill = CreateRoundedSprite(96, 24, 0);

        private static Sprite WindowOutline => s_windowOutline != null
            ? s_windowOutline
            : s_windowOutline = CreateRoundedSprite(96, 24, 2);

        private static Sprite FieldFill => s_fieldFill != null
            ? s_fieldFill
            : s_fieldFill = CreateRoundedSprite(64, 16, 0);

        private static Sprite FieldOutline => s_fieldOutline != null
            ? s_fieldOutline
            : s_fieldOutline = CreateRoundedSprite(64, 16, 2);

        private static Sprite ButtonFill => s_buttonFill != null
            ? s_buttonFill
            : s_buttonFill = CreateRoundedSprite(64, 16, 0);

        private static Sprite CheckOutline => s_checkOutline != null
            ? s_checkOutline
            : s_checkOutline = CreateRoundedSprite(32, 8, 2);

        private static Sprite CheckFill => s_checkFill != null
            ? s_checkFill
            : s_checkFill = CreateRoundedSprite(32, 8, 0);

        private static Sprite CheckMark => s_checkMark != null
            ? s_checkMark
            : s_checkMark = CreateCheckMarkSprite();

        private static Sprite Chevron => s_chevron != null
            ? s_chevron
            : s_chevron = CreateChevronSprite();

        private static Sprite CreateRoundedSprite(int size, int radius, int outlineWidth)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "RoundedUI",
            };

            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float halfExtent = half - 0.5f;
            float innerHalf = halfExtent - radius;

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                float qy = Mathf.Abs(py) - innerHalf;

                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float qx = Mathf.Abs(px) - innerHalf;

                    float outside = Mathf.Min(Mathf.Max(qx, qy), 0f)
                                    + Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f)
                                                 + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                    - radius;

                    float alpha;
                    if (outlineWidth > 0)
                        alpha = Mathf.Clamp01(0.5f - outside) * Mathf.Clamp01(0.5f + outside + outlineWidth);
                    else
                        alpha = Mathf.Clamp01(0.5f - outside);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            float borderPixels = Mathf.Min(radius + 2, size * 0.5f - 1f);
            var border = new Vector4(borderPixels, borderPixels, borderPixels, borderPixels);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, border);
        }

        private static Sprite CreateCheckMarkSprite()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UI_CheckMark",
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Min(
                        DistanceToSegment(x, y, 7f, 17f, 13f, 23f),
                        DistanceToSegment(x, y, 13f, 23f, 25f, 8f));

                    float alpha = Mathf.Clamp01(2.6f - distance);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateChevronSprite()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UI_Chevron",
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Min(
                        DistanceToSegment(x, y, 8f, 21f, 16f, 12f),
                        DistanceToSegment(x, y, 16f, 12f, 24f, 21f));

                    float alpha = Mathf.Clamp01(2.4f - distance);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float DistanceToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax;
            float dy = by - ay;
            float lengthSquared = dx * dx + dy * dy;
            float t = lengthSquared > 0f ? Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / lengthSquared) : 0f;
            float cx = ax + dx * t;
            float cy = ay + dy * t;
            return Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
        }
    }
}
