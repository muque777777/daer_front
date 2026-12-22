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
    /// 创建房间面板：界面由 Assets/Prefabs/UI/Panel_CreateRoom.prefab 提供，
    /// 下拉列表在运行时生成；选择结果保存在 <see cref="RoomRuleSettings"/>，
    /// 点击「创建房间」后转成 GameRuleConfig 发给服务器。
    /// </summary>
    public sealed class CreateRoomPanel : UIPanel
    {
        private const float ColumnWidth = 380f;
        private const float FieldHeight = 84f;
        private const float DropdownItemHeight = 54f;

        private static readonly Color FieldColor = new Color32(0x06, 0x19, 0x15, 0xFF);
        private static readonly Color ListBgColor = new Color32(0xBF, 0xBF, 0xBF, 0xFF);
        private static readonly Color ListTextColor = new Color32(0x33, 0x33, 0x33, 0xFF);
        private static readonly Color ListSelectedColor = new Color32(0x19, 0x67, 0xD3, 0xFF);
        private static readonly Color CheckFillColor = new Color32(0x0D, 0x2A, 0x21, 0xFF);
        private static readonly Color CheckBorderColor = new Color32(0x5A, 0x73, 0x69, 0xFF);
        private static readonly Color GoldColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);

        private static readonly string[] RoundsLabels = { "3 局", "6 局", "9 局", "12 局" };
        private static readonly string[] CompetitionLabels = { "不归属比赛" };
        private static readonly string[] BaseModeLabels = { "加底", "不加底" };
        private static readonly string[] ScoreCapLabels = { "48", "96", "128", "256", "280" };
        private static readonly string[] QiaLuanLabels = { "恰2 / 乱2", "恰5 / 乱6", "恰8 / 乱8", "恰8 / 乱10" };

        /// <summary>特殊玩法：界面文案与协议枚举一一对应（先左列 6 项，再右列 5 项）。</summary>
        private static readonly Api.SpecialPlay[] SpecialValues =
        {
            Api.SpecialPlay.SpecialThreeLongFourKan,
            Api.SpecialPlay.SpecialThreeZhaoWin,
            Api.SpecialPlay.SpecialAirFly,
            Api.SpecialPlay.SpecialKunFourFan,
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
            public Image Fill;
            public Image Mark;
            public bool Value;
        }

        private RoomRuleSettings _rules;
        private RectTransform _window;
        private Field _baseScoreField;
        private Field _competitionField;
        private string[] _competitionIds = Array.Empty<string>();
        private Field _openField;
        private GameObject _dropdownBlocker;
        private GameObject _dropdownList;

        private static Sprite s_checkMark;

        protected override void Awake()
        {
            base.Awake();

            _rules = new RoomRuleSettings
            {
                BaseMode = Api.BaseMode.Plain,
                BaseScore = 4,
                Rounds = 3,
                ScoreCap = 96,
                QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault,
            };

            _window = transform.Find("Panel") as RectTransform;

            BindSelectors();
            CreateTrainingCheck();
            BindChecks();
            BindCreateButton();

            RefreshBaseScore();
        }

        protected override void Start()
        {
            base.Start();
            LoadCompetitions();
        }

        protected override void OnClose()
        {
            CloseDropdown();
        }

        /// <summary>拉取当前用户可用的比赛（拥有者/成员），填充「比赛归属」下拉。</summary>
        private void LoadCompetitions()
        {
            if (_competitionField == null) return;

            CompetitionReq.List(resp =>
            {
                var ids = new System.Collections.Generic.List<string>();
                var labels = new System.Collections.Generic.List<string> { CompetitionLabels[0] };

                foreach (var item in resp.Competitions)
                {
                    if (item.MyRole != "owner" && item.MyRole != "member") continue;
                    ids.Add(item.CompetitionId);
                    labels.Add($"比赛 {item.CompetitionId}");
                }

                _competitionIds = ids.ToArray();
                _competitionField.Options = labels.ToArray();
                _competitionField.Index = 0;
                if (_competitionField.ValueText != null)
                    _competitionField.ValueText.text = labels[0];
            });
        }

        // ============================== 控件绑定 ==============================

        private void BindSelectors()
        {
            AddField("RoundsField", RoundsLabels, 0,
                index => _rules.Rounds = RoomRuleSettings.RoundsOptions[index]);
            _competitionField = AddField("CompetitionField", CompetitionLabels, 0,
                index => _rules.CompetitionId = index > 0 && index - 1 < _competitionIds.Length
                    ? _competitionIds[index - 1]
                    : string.Empty);
            AddField("BaseModeField", BaseModeLabels, 1, OnBaseModeChanged);
            _baseScoreField = AddField("BaseScoreField", BuildBaseScoreLabels(), 2, OnBaseScoreChanged);
            AddField("ScoreCapField", ScoreCapLabels, 1,
                index => _rules.ScoreCap = RoomRuleSettings.ScoreCapOptions[index]);
            AddField("QiaLuanField", QiaLuanLabels, 0,
                index => _rules.QiaLuanMode = RoomRuleSettings.QiaLuanOptions[index]);
        }

        private Field AddField(string nodeName, string[] options, int index, Action<int> onChanged)
        {
            var image = this.FindComponent<Image>("Panel/Content/" + nodeName);
            if (image == null)
            {
                Debug.LogWarning("[创建房间] 预制件缺少控件: Content/" + nodeName);
                return null;
            }

            index = Mathf.Clamp(index, 0, options.Length - 1);
            var valueText = this.FindComponent<Text>("Panel/Content/" + nodeName + "/Value");
            if (valueText != null) valueText.text = options[index];

            var field = new Field
            {
                Root = image.rectTransform,
                ValueText = valueText,
                Options = options,
                Index = index,
                OnChanged = onChanged,
            };

            var button = image.GetComponent<Button>();
            if (button != null) button.onClick.AddListener(() => OpenDropdown(field));
            return field;
        }

        /// <summary>在「自摸翻倍」右侧复制一个训练房勾选项，避免改动预制件。</summary>
        private void CreateTrainingCheck()
        {
            var source = this.FindComponent<Image>("Panel/Content/SelfDrawCheck");
            if (source == null) return;

            var clone = Instantiate(source.gameObject, source.transform.parent);
            clone.name = "TrainingCheck";

            var rect = (RectTransform)clone.transform;
            rect.anchoredPosition = new Vector2(210f, -20f);
            rect.sizeDelta = new Vector2(360f, 48f);

            var label = clone.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = "训练房（1真人+2机器人）";
                label.fontSize = 22;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
        }

        private void BindChecks()
        {
            AddCheck("SelfDrawCheck", _rules.SelfDrawDouble, value => _rules.SelfDrawDouble = value);
            AddCheck("DiscardPayCheck", _rules.DiscardPayAll, value => _rules.DiscardPayAll = value);
            AddCheck("TrainingCheck", _rules.Training, value => _rules.Training = value);

            for (int i = 0; i < SpecialValues.Length; i++)
            {
                var play = SpecialValues[i];
                AddCheck("Special" + i + "Check", false, value =>
                {
                    if (value) _rules.SpecialPlays.Add(play);
                    else _rules.SpecialPlays.Remove(play);
                });
            }
        }

        private void AddCheck(string nodeName, bool initial, Action<bool> onChanged)
        {            var root = this.FindComponent<Image>("Panel/Content/" + nodeName);
            if (root == null)
            {
                Debug.LogWarning("[创建房间] 预制件缺少控件: Content/" + nodeName);
                return;
            }

            var item = new CheckItem
            {
                Box = this.FindComponent<Image>("Panel/Content/" + nodeName + "/Box"),
                Fill = this.FindComponent<Image>("Panel/Content/" + nodeName + "/Box/Fill"),
                Mark = this.FindComponent<Image>("Panel/Content/" + nodeName + "/Box/Mark"),
                Value = initial,
            };

            if (item.Mark != null) item.Mark.sprite = CheckMark;
            ApplyCheckVisual(item);

            var button = root.GetComponent<Button>();
            if (button == null) return;

            button.onClick.AddListener(() =>
            {
                item.Value = !item.Value;
                ApplyCheckVisual(item);
                onChanged?.Invoke(item.Value);
            });
        }

        private void BindCreateButton()
        {
            var button = this.FindComponent<Button>("Panel/Content/_btnCreate");
            if (button != null) button.onClick.AddListener(OnCreateClicked);
        }

        private static void ApplyCheckVisual(CheckItem item)
        {
            if (item.Box != null) item.Box.color = item.Value ? GoldColor : CheckBorderColor;
            if (item.Fill != null) item.Fill.color = item.Value ? GoldColor : CheckFillColor;
            if (item.Mark != null) item.Mark.gameObject.SetActive(item.Value);
        }

        // ============================== 底分联动 ==============================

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
            RefreshBaseScore();
        }

        private void OnBaseScoreChanged(int index)
        {
            _rules.BaseScore = _rules.CurrentBaseScoreOptions[index];
        }

        /// <summary>底分选项随模式变化，保证当前底分仍然合法。</summary>
        private void RefreshBaseScore()
        {
            if (_baseScoreField == null) return;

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
            if (_baseScoreField.ValueText != null) _baseScoreField.ValueText.text = labels[baseIndex];
        }

        private void OnCreateClicked()
        {
            Close();
            LobbyReq.CreateRoom(_rules, AppBootstrap.ShowToast);
        }

        // ============================== 下拉列表（运行时生成） ==============================

        private void OpenDropdown(Field field)
        {
            CloseDropdown();
            if (field == null || _window == null) return;

            _openField = field;

            // 透明挡板覆盖整屏，点空白处先收起下拉；窗口内容仍在挡板下方，列表在挡板上方
            var blocker = CreateImage("DropdownBlocker", _window, new Color(0f, 0f, 0f, 0f),
                new Vector2(2400f, 2400f), Vector2.zero);
            CreateButton(blocker).onClick.AddListener(CloseDropdown);
            _dropdownBlocker = blocker.gameObject;

            int count = field.Options.Length;
            float height = count * DropdownItemHeight;
            float y = field.Root.anchoredPosition.y - FieldHeight * 0.5f - 6f - height * 0.5f;

            var list = CreateImage("DropdownList", _window, ListBgColor,
                new Vector2(ColumnWidth, height), new Vector2(field.Root.anchoredPosition.x, y));
            _dropdownList = list.gameObject;

            for (int i = 0; i < count; i++)
            {
                int index = i;
                bool selected = i == field.Index;
                var itemImage = CreateImage("Item" + i, list.transform,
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

        private static Image CreateImage(string name, Transform parent, Color color, Vector2 size, Vector2 position)
        {
            var rect = CreateRoot(name, parent, size, position);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Text CreateText(string name, Transform parent, string content, int fontSize, Color color,
            TextAnchor anchor, Vector2 size, Vector2 position)
        {
            var rect = CreateRoot(name, parent, size, position);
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

        private static void DestroyObject(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }

        private static Sprite CheckMark => s_checkMark != null ? s_checkMark : s_checkMark = CreateCheckMarkSprite();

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
