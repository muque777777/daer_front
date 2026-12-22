using System;
using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 创建房间面板：界面节点全部来自 Assets/Prefabs/UI/Panel_CreateRoom.prefab，
    /// 选项、默认值与联动规则与 H5 客户端保持一致：
    ///   地区玩法 / 一场局数 / 所属比赛 / 底分模式 / 底分 / 封顶颗数 / 恰乱档 / 底牌翻开。
    /// 下拉列表与勾选结果只做临时浮层和状态，不改动预制件结构。
    /// </summary>
    public sealed class CreateRoomPanel : UIPanel
    {
        private const float ColumnWidth = 250f;
        private const float FieldHeight = 84f;
        private const float DropdownItemHeight = 54f;
        private const int SpecialCheckCount = 11;

        private static readonly Color FieldColor = new Color32(0x06, 0x19, 0x15, 0xFF);
        private static readonly Color ListBgColor = new Color32(0xBF, 0xBF, 0xBF, 0xFF);
        private static readonly Color ListTextColor = new Color32(0x33, 0x33, 0x33, 0xFF);
        private static readonly Color ListSelectedColor = new Color32(0x19, 0x67, 0xD3, 0xFF);
        private static readonly Color CheckFillColor = new Color32(0x0D, 0x2A, 0x21, 0xFF);
        private static readonly Color CheckBorderColor = new Color32(0x5A, 0x73, 0x69, 0xFF);
        private static readonly Color GoldColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);

        private static readonly string[] RegionLabels = { "泸州大贰", "兴文大贰" };
        private static readonly string[] BaseModeLabels = { "不加底", "加底" };
        private static readonly string[] BottomRevealLabels = { "开局翻", "结束翻" };

        /// <summary>特殊玩法选项：文案与协议枚举一一对应，按地区切换。</summary>
        private sealed class SpecialOption
        {
            public Api.SpecialPlay Value;
            public string Label;

            public SpecialOption(Api.SpecialPlay value, string label)
            {
                Value = value;
                Label = label;
            }
        }

        private static readonly SpecialOption[] LuzhouSpecials =
        {
            new SpecialOption(Api.SpecialPlay.SpecialThreeLongFourKan, "三拢四坎"),
            new SpecialOption(Api.SpecialPlay.SpecialGui, "归"),
            new SpecialOption(Api.SpecialPlay.SpecialThreeZhaoWin, "三招胡"),
            new SpecialOption(Api.SpecialPlay.SpecialCircle, "圈"),
            new SpecialOption(Api.SpecialPlay.SpecialAirFly, "空中飞"),
            new SpecialOption(Api.SpecialPlay.SpecialBlackOpening, "黑摆"),
            new SpecialOption(Api.SpecialPlay.SpecialKunFourFan, "昆四番"),
            new SpecialOption(Api.SpecialPlay.SpecialRedBottom, "红底"),
            new SpecialOption(Api.SpecialPlay.SpecialHallBottomGui, "堂底归"),
            new SpecialOption(Api.SpecialPlay.SpecialQrCode, "二维码"),
            new SpecialOption(Api.SpecialPlay.SpecialBloodBattle, "血战"),
        };

        private static readonly SpecialOption[] XingwenSpecials =
        {
            new SpecialOption(Api.SpecialPlay.SpecialGui, "归"),
            new SpecialOption(Api.SpecialPlay.SpecialCircle, "圈"),
            new SpecialOption(Api.SpecialPlay.SpecialAirFly, "空中飞／水上漂／海底捞／海底炮"),
            new SpecialOption(Api.SpecialPlay.SpecialWholeHuDouble, "整胡翻倍"),
            new SpecialOption(Api.SpecialPlay.SpecialCheckReady, "查叫"),
        };

        private sealed class Field
        {
            public RectTransform Root;
            public GameObject LabelObject;
            public Text ValueText;
            public string[] Options;
            public int Index;
            public bool Interactable = true;
            public Action<int> OnChanged;
        }

        private sealed class CheckItem
        {
            public RectTransform Root;
            public Text Label;
            public Image Box;
            public Image Fill;
            public Image Mark;
            public bool Value;
        }

        private RoomRuleSettings _rules;
        private RectTransform _window;

        private Field _regionField;
        private Field _roundsField;
        private Field _competitionField;
        private Field _baseModeField;
        private Field _baseScoreField;
        private Field _scoreCapField;
        private Field _qiaLuanField;
        private Field _bottomRevealField;

        private Text _baseScoreHint;

        private string[] _competitionIds = Array.Empty<string>();

        private readonly CheckItem[] _specialChecks = new CheckItem[SpecialCheckCount];
        private SpecialOption[] _specialOptions = LuzhouSpecials;

        private Field _openField;
        private GameObject _dropdownBlocker;
        private GameObject _dropdownList;

        private static Sprite s_checkMark;

        protected override void Awake()
        {
            base.Awake();

            _rules = new RoomRuleSettings();
            _window = transform.Find("Panel") as RectTransform;
            _baseScoreHint = this.FindComponent<Text>("Panel/Content/BaseScoreHint");

            BindSelectors();
            BindChecks();
            BindCreateButton();

            SyncRulesForm(true);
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

        /// <summary>拉取当前用户可用的比赛（拥有者/成员），填充「所属比赛」下拉。</summary>
        private void LoadCompetitions()
        {
            if (_competitionField == null) return;

            CompetitionReq.List(resp =>
            {
                var ids = new List<string>();
                var labels = new List<string> { "不归属比赛" };

                foreach (var item in resp.Competitions)
                {
                    if (item.MyRole != "owner" && item.MyRole != "member") continue;
                    ids.Add(item.CompetitionId);
                    labels.Add($"比赛 {item.CompetitionId}");
                }

                _competitionIds = ids.ToArray();
                _competitionField.Options = labels.ToArray();
                _competitionField.Index = 0;
                SetFieldText(_competitionField, 0);
            });
        }

        // ============================== 控件绑定 ==============================

        private void BindSelectors()
        {
            _regionField = AddField("RegionField", RegionLabels, 0, OnRegionChanged);
            _roundsField = AddField("RoundsField", BuildLabels(RoomRuleSettings.RoundsOptions, " 局"), 0,
                index => _rules.Rounds = RoomRuleSettings.RoundsOptions[index]);
            _competitionField = AddField("CompetitionField", new[] { "不归属比赛" }, 0,
                index => _rules.CompetitionId = index > 0 && index - 1 < _competitionIds.Length
                    ? _competitionIds[index - 1]
                    : string.Empty);
            _baseModeField = AddField("BaseModeField", BaseModeLabels, 0, OnBaseModeChanged);
            _baseScoreField = AddField("BaseScoreField", new[] { "2" }, 0, OnBaseScoreChanged);
            _scoreCapField = AddField("ScoreCapField", new[] { "32" }, 0,
                index => _rules.ScoreCap = _rules.CurrentScoreCapOptions[
                    Mathf.Clamp(index, 0, _rules.CurrentScoreCapOptions.Length - 1)]);
            _qiaLuanField = AddField("QiaLuanField", RoomRuleSettings.QiaLuanLabels, 0,
                index => _rules.QiaLuanMode = RoomRuleSettings.QiaLuanOptions[index]);
            _bottomRevealField = AddField("BottomRevealField", BottomRevealLabels, 0,
                index => _rules.BottomReveal = index == 1 ? Api.BottomReveal.End : Api.BottomReveal.Start);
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
            var label = transform.Find("Panel/Content/" + nodeName + "Label");

            var field = new Field
            {
                Root = image.rectTransform,
                LabelObject = label != null ? label.gameObject : null,
                ValueText = valueText,
                Options = options,
                Index = index,
                OnChanged = onChanged,
            };
            if (valueText != null) valueText.text = options[index];

            var button = image.GetComponent<Button>();
            if (button != null) button.onClick.AddListener(() => OpenDropdown(field));
            return field;
        }

        private void BindChecks()
        {
            AddCheck("SelfDrawCheck", _rules.SelfDrawDouble, value => _rules.SelfDrawDouble = value);
            AddCheck("DiscardPayCheck", _rules.DiscardPayAll, value => _rules.DiscardPayAll = value);
            AddCheck("TrainingCheck", _rules.Training, value => _rules.Training = value);

            for (int i = 0; i < SpecialCheckCount; i++)
            {
                int index = i;
                _specialChecks[i] = AddCheck("Special" + i + "Check", false,
                    value => OnSpecialCheckChanged(index, value));
            }
        }

        private CheckItem AddCheck(string nodeName, bool initial, Action<bool> onChanged)
        {
            var root = this.FindComponent<Image>("Panel/Content/" + nodeName);
            if (root == null)
            {
                Debug.LogWarning("[创建房间] 预制件缺少控件: Content/" + nodeName);
                return null;
            }

            var item = new CheckItem
            {
                Root = root.rectTransform,
                Label = this.FindComponent<Text>("Panel/Content/" + nodeName + "/Label"),
                Box = this.FindComponent<Image>("Panel/Content/" + nodeName + "/Box"),
                Fill = this.FindComponent<Image>("Panel/Content/" + nodeName + "/Box/Fill"),
                Mark = this.FindComponent<Image>("Panel/Content/" + nodeName + "/Box/Mark"),
                Value = initial,
            };

            if (item.Mark != null) item.Mark.sprite = CheckMark;
            ApplyCheckVisual(item);

            var button = root.GetComponent<Button>();
            if (button == null) return item;

            button.onClick.AddListener(() =>
            {
                item.Value = !item.Value;
                ApplyCheckVisual(item);
                onChanged?.Invoke(item.Value);
            });
            return item;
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

        // ============================== 地区 / 底分联动 ==============================

        private void OnRegionChanged(int index)
        {
            _rules.Region = index == 1 ? Api.Region.Xingwen : Api.Region.Luzhou;
            // H5：切换地区后整张表单回到该地区最小档，特殊玩法全部取消勾选。
            SyncRulesForm(true);
        }

        private void OnBaseModeChanged(int index)
        {
            _rules.BaseMode = index == 1 ? Api.BaseMode.Add : Api.BaseMode.Plain;
            SyncRulesForm(true);
        }

        private void OnBaseScoreChanged(int index)
        {
            if (!_rules.IsXingwen) return;
            _rules.BaseScore = RoomRuleSettings.XingwenBaseScoreOptions[
                Mathf.Clamp(index, 0, RoomRuleSettings.XingwenBaseScoreOptions.Length - 1)];
            RefreshXingwenScoreCap();
        }

        /// <summary>兴文：封顶颗数由底分决定（80 / 140 / 400），界面上不可选。</summary>
        private void RefreshXingwenScoreCap()
        {
            if (_scoreCapField == null) return;

            int index = Mathf.Max(0, Array.IndexOf(RoomRuleSettings.XingwenBaseScoreOptions, _rules.BaseScore));
            _rules.ScoreCap = RoomRuleSettings.XingwenScoreCapOptions[index];
            _scoreCapField.Options = BuildLabels(RoomRuleSettings.XingwenScoreCapOptions);
            _scoreCapField.Index = index;
            SetFieldText(_scoreCapField, index);
        }

        /// <summary>按 H5 的 syncRulesForm 同步整张表单；reset 表示回到当前地区最小档默认值。</summary>
        private void SyncRulesForm(bool reset)
        {
            bool isXingwen = _rules.IsXingwen;

            ShowField(_baseModeField, !isXingwen);
            ShowField(_qiaLuanField, !isXingwen);

            if (isXingwen)
            {
                // 兴文不区分加底，底分直接选 2/5/10。
                _rules.BaseMode = Api.BaseMode.Plain;
                if (_baseModeField != null)
                {
                    _baseModeField.Index = 0;
                    SetFieldText(_baseModeField, 0);
                }

                ShowField(_baseScoreField, true);
                if (_baseScoreField != null)
                {
                    _baseScoreField.Options = RoomRuleSettings.XingwenBaseScoreLabels;
                    _baseScoreField.Interactable = true;
                    int index = reset
                        ? 0
                        : Mathf.Max(0, Array.IndexOf(RoomRuleSettings.XingwenBaseScoreOptions, _rules.BaseScore));
                    _baseScoreField.Index = index;
                    _rules.BaseScore = RoomRuleSettings.XingwenBaseScoreOptions[index];
                    SetFieldText(_baseScoreField, index);
                }

                if (_baseScoreHint != null) _baseScoreHint.gameObject.SetActive(false);

                ShowField(_scoreCapField, true);
                if (_scoreCapField != null) _scoreCapField.Interactable = false;
                RefreshXingwenScoreCap();

                if (reset)
                {
                    _rules.QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault;
                    if (_qiaLuanField != null)
                    {
                        _qiaLuanField.Index = 0;
                        SetFieldText(_qiaLuanField, 0);
                    }
                }
            }
            else
            {
                // 泸州底分阶梯由底分模式固定：不加底 2、加底 3，之后每 10 胡 +1。
                ShowField(_baseScoreField, false);

                if (_baseModeField != null)
                {
                    // 底分模式取用户当前选择；reset 只重置封顶/恰乱/特殊玩法这些从属项。
                    int modeIndex = _rules.BaseMode == Api.BaseMode.Add ? 1 : 0;
                    _baseModeField.Index = modeIndex;
                    SetFieldText(_baseModeField, modeIndex);
                }
                _rules.BaseScore = _rules.LuzhouBaseScore;

                if (_baseScoreHint != null)
                {
                    _baseScoreHint.gameObject.SetActive(true);
                    int start = _rules.LuzhouBaseScore;
                    _baseScoreHint.text = $"10段{start} / 20段{start + 1} / 30段{start + 2}…";
                }

                ShowField(_scoreCapField, true);
                if (_scoreCapField != null)
                {
                    int[] caps = _rules.CurrentScoreCapOptions;
                    _scoreCapField.Options = BuildLabels(caps);
                    _scoreCapField.Interactable = true;
                    int index = reset ? 0 : Mathf.Max(0, Array.IndexOf(caps, _rules.ScoreCap));
                    _scoreCapField.Index = index;
                    _rules.ScoreCap = caps[index];
                    SetFieldText(_scoreCapField, index);
                }

                ShowField(_qiaLuanField, true);
                if (reset)
                {
                    _rules.QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault;
                    if (_qiaLuanField != null)
                    {
                        _qiaLuanField.Index = 0;
                        SetFieldText(_qiaLuanField, 0);
                    }
                }
            }

            BuildSpecialChecks(reset);
        }

        /// <summary>按地区重建特殊玩法勾选项；切换地区时全部取消勾选。</summary>
        private void BuildSpecialChecks(bool reset)
        {
            _specialOptions = _rules.IsXingwen ? XingwenSpecials : LuzhouSpecials;

            if (reset) _rules.SpecialPlays.Clear();

            for (int i = 0; i < _specialChecks.Length; i++)
            {
                var item = _specialChecks[i];
                if (item == null) continue;

                bool used = i < _specialOptions.Length;
                if (item.Root != null) item.Root.gameObject.SetActive(used);
                if (!used) continue;

                if (item.Label != null) item.Label.text = _specialOptions[i].Label;
                if (reset)
                {
                    item.Value = false;
                    ApplyCheckVisual(item);
                }
            }

            UpdateBottomRevealField();
        }

        private void OnSpecialCheckChanged(int index, bool value)
        {
            if (index < 0 || index >= _specialOptions.Length) return;

            var play = _specialOptions[index].Value;
            if (value) _rules.SpecialPlays.Add(play);
            else _rules.SpecialPlays.Remove(play);

            UpdateBottomRevealField();
        }

        /// <summary>红底 / 堂底归勾选后才出现「底牌翻开」；取消勾选时回到开局翻。</summary>
        private void UpdateBottomRevealField()
        {
            bool hasBottom = !_rules.IsXingwen &&
                             (_rules.SpecialPlays.Contains(Api.SpecialPlay.SpecialRedBottom) ||
                              _rules.SpecialPlays.Contains(Api.SpecialPlay.SpecialHallBottomGui));

            ShowField(_bottomRevealField, hasBottom);
            if (_bottomRevealField == null) return;

            if (!hasBottom)
            {
                _rules.BottomReveal = Api.BottomReveal.Unspecified;
                _bottomRevealField.Index = 0;
                SetFieldText(_bottomRevealField, 0);
                return;
            }

            int index = _rules.BottomReveal == Api.BottomReveal.End ? 1 : 0;
            _rules.BottomReveal = index == 1 ? Api.BottomReveal.End : Api.BottomReveal.Start;
            _bottomRevealField.Index = index;
            SetFieldText(_bottomRevealField, index);
        }

        private void OnCreateClicked()
        {
            Close();
            LobbyReq.CreateRoom(_rules, AppBootstrap.ShowToast);
        }

        // ============================== 下拉列表（临时浮层） ==============================

        private void OpenDropdown(Field field)
        {
            CloseDropdown();
            if (field == null || _window == null || !field.Interactable) return;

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

                CreateText("Text", itemImage.transform, field.Options[i], 26,
                    selected ? Color.white : ListTextColor, TextAnchor.MiddleLeft,
                    new Vector2(ColumnWidth - 30f, DropdownItemHeight), new Vector2(-8f, 0f));
            }
        }

        private void SelectOption(int index)
        {
            var field = _openField;
            CloseDropdown();
            if (field == null || index < 0 || index >= field.Options.Length) return;

            field.Index = index;
            SetFieldText(field, index);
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

        // ============================== 工具 ==============================

        private static string[] BuildLabels(int[] values, string suffix = "")
        {
            var labels = new string[values.Length];
            for (int i = 0; i < values.Length; i++) labels[i] = values[i] + suffix;
            return labels;
        }

        private static void SetFieldText(Field field, int index)
        {
            if (field == null || field.ValueText == null) return;
            if (index < 0 || index >= field.Options.Length) return;
            field.ValueText.text = field.Options[index];
            // 不可选的字段（兴文封顶）文字压暗，和 H5 的 disabled 观感一致。
            var color = field.ValueText.color;
            field.ValueText.color = new Color(color.r, color.g, color.b, field.Interactable ? 1f : 0.45f);
        }

        private static void ShowField(Field field, bool visible)
        {
            if (field == null) return;
            if (field.Root != null) field.Root.gameObject.SetActive(visible);
            if (field.LabelObject != null) field.LabelObject.SetActive(visible);
        }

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
