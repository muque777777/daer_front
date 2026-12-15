using System;
using System.Collections.Generic;
using ChangPai.Game;
using ChangPai.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 生成全部 UI 预制件（弹窗 + 登录界面）。
    /// 面板脚本内部使用运行时 Find 获取控件，因此这里只负责搭视觉结构。
    /// </summary>
    public static class PanelFactory
    {
        public static Dictionary<Type, GameObject> BuildAll(string folder)
        {
            var result = new Dictionary<Type, GameObject>
            {
                { typeof(ShopPanel), BuildShop(folder + "/Panel_Shop.prefab") },
                { typeof(MailPanel), BuildMail(folder + "/Panel_Mail.prefab") },
                { typeof(RankPanel), BuildRank(folder + "/Panel_Rank.prefab") },
                { typeof(SettingsPanel), BuildSettings(folder + "/Panel_Settings.prefab") },
                { typeof(BagPanel), BuildBag(folder + "/Panel_Bag.prefab") },
                { typeof(NoticePanel), BuildNotice(folder + "/Panel_Notice.prefab") },
                { typeof(ExitRoomPanel), BuildExitRoom(folder + "/Panel_ExitRoom.prefab") },
                { typeof(PlayerDistancePanel), BuildDistance(folder + "/Panel_Distance.prefab") },
                { typeof(BuyConfirmPanel), BuildBuyConfirm(folder + "/Panel_BuyConfirm.prefab") },
                { typeof(RulesPanel), BuildRules(folder + "/Panel_Rules.prefab") },
                { typeof(JoinRoomPanel), BuildJoinRoom(folder + "/Panel_JoinRoom.prefab") },
                { typeof(CreateRoomPanel), BuildCreateRoom(folder + "/Panel_CreateRoom.prefab") },
                { typeof(LocationConfirmPanel), BuildLocationConfirm(folder + "/Panel_LocationConfirm.prefab") },
                { typeof(VoicePanel), BuildVoice(folder + "/Panel_Voice.prefab") },
                { typeof(ActionChoicePanel), BuildActionChoice(folder + "/Panel_ActionChoice.prefab") },
                { typeof(RoomClosedPanel), BuildRoomClosed(folder + "/Panel_RoomClosed.prefab") },
            };
            return result;
        }

        private static RectTransform CreateContent(RectTransform panel)
        {
            var content = UIKit.Create("Content", panel);
            var rect = (RectTransform)content;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(40f, 40f);
            rect.offsetMax = new Vector2(-40f, -120f);
            return rect;
        }

        // ============================== 登录界面（独立预制件） ==============================

        /// <summary>生成登录界面预制件，放到 Resources 下由登录场景运行时实例化。</summary>
        public static GameObject BuildLogin(string path)
        {
            var root = UIKit.Create("Panel_Login", null);
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(1080f, 1920f);

            var background = UIKit.AddImage(root, "Background", UIKit.BgDark);
            UIKit.Stretch((RectTransform)background.transform);

            var title = UIKit.AddText(root, "Title", "长 牌", 130, UIKit.Gold);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -260f), new Vector2(800f, 170f));

            var subtitle = UIKit.AddText(root, "Subtitle", "常德跑胡子 · 微信小游戏 Demo", 36, UIKit.Gray);
            UIKit.Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -430f), new Vector2(860f, 60f));

            var card = UIKit.AddImage(root, "LoginCard", UIKit.PanelBg);
            UIKit.Place((RectTransform)card.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -540f), new Vector2(780f, 920f));

            // 小游戏只保留微信登录，按钮放在卡片正中。
            var wechatButton = UIKit.AddButton(card.transform, "_btnWechat", "微信登录", UIKit.Blue, 38);
            UIKit.Place((RectTransform)wechatButton.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -400f), new Vector2(660f, 118f));

            var status = UIKit.AddText(card.transform, "_txtStatus", "点击「微信登录」进入游戏", 28, UIKit.Gray);
            UIKit.Place(status.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -560f), new Vector2(660f, 70f));

            // 右上角一键修复：清理本地会话并重启小游戏，处理卡登录/卡房间等异常状态。
            var repairButton = UIKit.AddButton(root, "_btnRepair", "一键修复", UIKit.Gold, 32);
            UIKit.Place((RectTransform)repairButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -36f), new Vector2(240f, 88f));
            repairButton.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            var version = UIKit.AddText(root, "_txtVersion", "v1.0.0  Demo", 26, UIKit.Gray);
            UIKit.Place(version.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 50f), new Vector2(600f, 50f));

            ApplyCjkFont(root.gameObject);

            // 控件引用由 PanelScriptGenerator 生成到 LoginController 的「自动生成」区域，
            // 这里只负责挂组件，节点名保持 _btn / _txt 前缀供生成器识别。
            root.gameObject.AddComponent<LoginController>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private const string CjkFontPath = "Assets/Resources/Fonts/SimHei.ttf";

        /// <summary>生成后统一套用中文字体，避免内置字体在 WebGL/小游戏下中文不显示。</summary>
        private static void ApplyCjkFont(GameObject root)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(CjkFontPath);
            if (font == null)
            {
                Debug.LogWarning("[生成器] 未找到中文字体：" + CjkFontPath);
                return;
            }

            foreach (var text in root.GetComponentsInChildren<Text>(true))
                text.font = font;
        }

        /// <summary>只重建登录界面预制件。</summary>
        //[MenuItem("长牌/重建登录界面", false, 21)]
        //public static void RebuildLoginPanel()
        //{
        //    BuildLogin(ProjectBootstrapper.LoginPrefabFolder + "/Panel_Login.prefab");
        //    AssetDatabase.SaveAssets();
        //    AssetDatabase.Refresh();
        //    Debug.Log("[生成器] Panel_Login.prefab 已重建（控件引用由面板脚本生成器维护）");
        //}

        // ============================== 弹窗 ==============================

        private static GameObject BuildShop(string path)
        {
            var root = UIKit.CreatePopupFrame("商城", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var balance = UIKit.AddText(content, "_txtBalance", "金币 0   钻石 0", 34, UIKit.Gold);
            UIKit.Place((RectTransform)balance.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -10f), new Vector2(760f, 60f));

            // ---- 商品滚动区：ScrollView + RectMask2D 视口 ----
            var scrollRectTransform = UIKit.Create("ScrollView", content);
            UIKit.Place(scrollRectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -80f), new Vector2(800f, 930f));

            var scroll = scrollRectTransform.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = 30f;

            var viewport = UIKit.Create("Viewport", scrollRectTransform);
            UIKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            var viewContent = UIKit.Create("Content", viewport);
            viewContent.anchorMin = new Vector2(0f, 1f);
            viewContent.anchorMax = new Vector2(1f, 1f);
            viewContent.pivot = new Vector2(0.5f, 1f);
            viewContent.anchoredPosition = Vector2.zero;
            viewContent.sizeDelta = Vector2.zero;

            scroll.viewport = viewport;
            scroll.content = viewContent;

            // ---- 基础 item：预制件里只放一个模板，运行时按配置表数量生成/复用 ----
            var item = BuildShopItem(viewContent);

            var panel = root.gameObject.AddComponent<ShopPanel>();
            UIKit.SetRef(panel, "scrollRect", scroll);
            UIKit.SetRef(panel, "viewport", viewport);
            UIKit.SetRef(panel, "content", viewContent);
            UIKit.SetRef(panel, "itemTemplate", item);

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>商城基础商品条目：图标 + 名称 + 价格 + 购买按钮。</summary>
        private static ShopItemView BuildShopItem(Transform parent)
        {
            var card = UIKit.AddImage(parent, "ItemTemplate", UIKit.PanelBgLight);
            UIKit.Place((RectTransform)card.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(248f, 420f));

            var icon = UIKit.AddImage(card.transform, "Icon", new Color(1f, 1f, 1f, 0.14f));
            icon.raycastTarget = false;
            UIKit.Place((RectTransform)icon.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -24f), new Vector2(180f, 180f));

            var nameText = UIKit.AddText(card.transform, "_txtName", "商品", 32, UIKit.White);
            UIKit.Place(nameText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -220f), new Vector2(220f, 50f));

            var priceText = UIKit.AddText(card.transform, "Price", "0 元", 30, UIKit.Gold);
            UIKit.Place(priceText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -270f), new Vector2(220f, 46f));

            var buy = UIKit.AddButton(card.transform, "_btnBuy", "购买", UIKit.Red, 32);
            UIKit.Place((RectTransform)buy.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 20f), new Vector2(190f, 84f));

            var view = card.gameObject.AddComponent<ShopItemView>();
            UIKit.SetRef(view, "icon", icon);
            UIKit.SetRef(view, "nameText", nameText);
            UIKit.SetRef(view, "priceText", priceText);
            UIKit.SetRef(view, "buyButton", buy);

            card.gameObject.SetActive(false);
            return view;
        }

        /// <summary>只重建商城弹窗（ScrollView 循环列表），不影响其他界面。</summary>
        //[MenuItem("长牌/重建商城界面", false, 20)]
        //public static void RebuildShopPanel()
        //{
        //    BuildShop(ProjectBootstrapper.PanelFolder + "/Panel_Shop.prefab");
        //    AssetDatabase.SaveAssets();
        //    AssetDatabase.Refresh();
        //    Debug.Log("[生成器] Panel_Shop.prefab 已重建（ScrollView 循环列表）");
        //}

        /// <summary>二级界面：商城购买确认。</summary>
        private static GameObject BuildBuyConfirm(string path)
        {
            var root = UIKit.CreatePopupFrame("购买确认", new Vector2(760f, 520f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var tip = UIKit.AddText(content, "_txtTip", "确定购买该商品吗？", 34, UIKit.White);
            UIKit.Place((RectTransform)tip.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -40f), new Vector2(640f, 80f));

            var confirm = UIKit.AddButton(content, "_btnConfirm", "确定购买", UIKit.Red, 34);
            UIKit.Place((RectTransform)confirm.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-150f, 30f), new Vector2(260f, 100f));

            var cancel = UIKit.AddButton(content, "_btnCancel", "取消", UIKit.Green, 34);
            UIKit.Place((RectTransform)cancel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(150f, 30f), new Vector2(260f, 100f));

            root.gameObject.AddComponent<BuyConfirmPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>规则弹窗：牌桌「规则」按钮打开，展示本房间规则与基础玩法。</summary>
        public static GameObject BuildRules(string path)
        {
            var root = UIKit.CreatePopupFrame("玩法规则", new Vector2(780f, 1040f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var body = UIKit.AddText(content, "_txtBody", "本房间规则\n默认规则", 26,
                new Color32(0xB9, 0xCB, 0xC3, 0xFF), TextAnchor.UpperLeft);
            UIKit.Stretch((RectTransform)body.transform);
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.15f;

            var hint = UIKit.AddText(content, "_txtHint", "点击空白处或右上角关闭", 22,
                UIKit.Gold, TextAnchor.MiddleCenter);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, -10f), new Vector2(600f, 32f));

            root.gameObject.AddComponent<RulesPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>加入房间弹窗：大厅「加入房间」按钮打开，输入 6 位房间号。</summary>
        public static GameObject BuildJoinRoom(string path)
        {
            var root = UIKit.CreatePopupFrame("加入房间", new Vector2(820f, 900f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var subtitle = UIKit.AddText(content, "_txtSubtitle", "输入房主分享的房间号", 26, UIKit.Gray);
            UIKit.Place(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -10f), new Vector2(660f, 40f));

            var field = UIKit.AddImage(content, "RoomInput", new Color32(0x06, 0x19, 0x15, 0xFF));
            UIKit.Place((RectTransform)field.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -60f), new Vector2(620f, 104f));

            var text = UIKit.AddText(field.transform, "Text", string.Empty, 44, UIKit.White, TextAnchor.MiddleCenter);
            UIKit.Stretch((RectTransform)text.transform, 24f, 6f, 24f, 6f);

            var placeholder = UIKit.AddText(field.transform, "Placeholder", "请输入 6 位房间号", 34,
                new Color32(0x5C, 0x74, 0x6B, 0xFF), TextAnchor.MiddleCenter);
            UIKit.Stretch((RectTransform)placeholder.transform, 24f, 6f, 24f, 6f);

            var input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = field;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 6;
            input.lineType = InputField.LineType.SingleLine;
            input.caretColor = UIKit.Gold;
            input.selectionColor = new Color(0.85f, 0.73f, 0.4f, 0.35f);

            var tip = UIKit.AddText(content, "_txtTip", "输入房主分享的 6 位房间号", 24, UIKit.Gray);
            UIKit.Place(tip.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -180f), new Vector2(660f, 36f));

            var join = UIKit.AddButton(content, "_btnJoin", "加入房间", UIKit.Gold, 38);
            UIKit.Place((RectTransform)join.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -230f), new Vector2(620f, 104f));
            join.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2E, 0x10, 0xFF);

            var divider = UIKit.AddImage(content, "Divider", new Color(1f, 1f, 1f, 0.10f));
            UIKit.Place((RectTransform)divider.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -370f), new Vector2(620f, 2f));

            var recentTitle = UIKit.AddText(content, "_txtRecentTitle", "最近进入的房间", 26, UIKit.Gray,
                TextAnchor.MiddleLeft);
            UIKit.Place(recentTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -400f), new Vector2(620f, 36f));

            var empty = UIKit.AddText(content, "_txtEmpty", "暂无记录", 28,
                new Color32(0x5C, 0x74, 0x6B, 0xFF), TextAnchor.MiddleCenter);
            UIKit.Place(empty.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -450f), new Vector2(620f, 120f));

            root.gameObject.AddComponent<JoinRoomPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        // 创建房间弹窗配色（与运行时面板保持一致）
        private static readonly Color CreateRoomLabelColor = new Color32(0x8F, 0xA7, 0x9E, 0xFF);
        private static readonly Color CreateRoomValueColor = new Color32(0xEC, 0xF3, 0xEF, 0xFF);
        private static readonly Color CreateRoomFieldColor = new Color32(0x06, 0x19, 0x15, 0xFF);
        private static readonly Color CreateRoomCheckFillColor = new Color32(0x0D, 0x2A, 0x21, 0xFF);
        private static readonly Color CreateRoomCheckBorderColor = new Color32(0x5A, 0x73, 0x69, 0xFF);
        private static readonly Color CreateRoomCheckMarkColor = new Color32(0x1A, 0x2B, 0x22, 0xFF);
        private static readonly Color CreateRoomGoldColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        private static readonly Color CreateRoomGoldButtonColor = new Color32(0xDE, 0xBE, 0x69, 0xFF);
        private static readonly Color CreateRoomGoldButtonText = new Color32(0x3A, 0x2E, 0x10, 0xFF);

        private static readonly string[] CreateRoomSpecialLabels =
        {
            "三龙四坎", "三招胡", "飞天", "困归", "堂底归", "血战",
            "归", "圈", "黑开", "红底", "二维码",
        };

        /// <summary>创建房间弹窗：大厅「创建房间」按钮打开，选择规则后提交给服务器。</summary>
        public static GameObject BuildCreateRoom(string path)
        {
            var root = UIKit.CreatePopupFrame("创建房间", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            AddCreateRoomSelector(content, "RoundsField", "一场局数", -210f, 424f, 352f,
                new[] { "3 局", "6 局", "9 局", "12 局" }, 0);
            AddCreateRoomSelector(content, "CompetitionField", "所属比赛", 210f, 424f, 352f,
                new[] { "不归属比赛" }, 0);
            AddCreateRoomSelector(content, "BaseModeField", "底分模式", -210f, 278f, 206f,
                new[] { "加底", "不加底" }, 1);
            // 底分选项与「底分模式」联动，运行时由面板脚本重算，这里只给默认（不加底）的选项。
            AddCreateRoomSelector(content, "BaseScoreField", "底分", 210f, 278f, 206f,
                new[] { "2", "3", "4" }, 2);
            AddCreateRoomSelector(content, "ScoreCapField", "封顶翻数", -210f, 132f, 60f,
                new[] { "48", "96", "128", "256", "280" }, 1);
            AddCreateRoomSelector(content, "QiaLuanField", "恰乱档", 210f, 132f, 60f,
                new[] { "恰2 / 乱2", "恰5 / 乱6", "恰8 / 乱8", "恰8 / 乱10" }, 0);

            AddCreateRoomCheck(content, "SelfDrawCheck", "自摸翻倍", -295f, -20f, 210f, true);
            AddCreateRoomCheck(content, "DiscardPayCheck", "放炮包赔", -75f, -20f, 210f, true);

            var specialTitle = UIKit.AddText(content, "SpecialTitle", "特殊玩法", 26, CreateRoomLabelColor,
                TextAnchor.MiddleLeft);
            UIKit.Place(specialTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -74f), new Vector2(760f, 34f));

            for (int i = 0; i < CreateRoomSpecialLabels.Length; i++)
            {
                bool leftColumn = i < 6;
                float x = leftColumn ? -210f : 210f;
                float y = -128f - (leftColumn ? i : i - 6) * 58f;
                AddCreateRoomCheck(content, "Special" + i + "Check", CreateRoomSpecialLabels[i], x, y, 380f, false);
            }

            var create = UIKit.AddButton(content, "_btnCreate", "创建房间", CreateRoomGoldButtonColor, 34);
            UIKit.Place((RectTransform)create.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -506f), new Vector2(780f, 88f));
            create.GetComponentInChildren<Text>().color = CreateRoomGoldButtonText;

            root.gameObject.AddComponent<CreateRoomPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>创建房间的「标签 + 下拉字段」，节点名固定，运行时按名字取控件。</summary>
        private static void AddCreateRoomSelector(RectTransform content, string name, string title,
            float x, float labelY, float fieldY, string[] options, int index)
        {
            var label = UIKit.AddText(content, name + "Label", title, 26, CreateRoomLabelColor,
                TextAnchor.MiddleLeft);
            UIKit.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(x, labelY), new Vector2(380f, 34f));

            var field = UIKit.AddImage(content, name, CreateRoomFieldColor);
            UIKit.Place((RectTransform)field.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(x, fieldY), new Vector2(380f, 84f));

            var button = field.gameObject.AddComponent<Button>();
            button.targetGraphic = field;
            button.transition = Selectable.Transition.None;

            index = Mathf.Clamp(index, 0, options.Length - 1);
            var value = UIKit.AddText(field.transform, "Value", options[index], 30, CreateRoomValueColor,
                TextAnchor.MiddleLeft);
            UIKit.Stretch((RectTransform)value.transform, 24f, 0f, 64f, 0f);

            var chevron = UIKit.AddText(field.transform, "Chevron", "▼", 24, CreateRoomGoldColor,
                TextAnchor.MiddleRight);
            chevron.raycastTarget = false;
            UIKit.Stretch((RectTransform)chevron.transform, 0f, 0f, 24f, 0f);
        }

        /// <summary>创建房间的勾选项：透明点击区 + 方框 + 对勾 + 文案，节点名固定。</summary>
        private static void AddCreateRoomCheck(RectTransform content, string name, string label,
            float x, float y, float width, bool initial)
        {
            var hit = UIKit.AddImage(content, name, new Color(0f, 0f, 0f, 0f));
            UIKit.Place((RectTransform)hit.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(x, y), new Vector2(width, 48f));

            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;

            float leftEdge = -width * 0.5f;
            var box = UIKit.AddImage(hit.transform, "Box", CreateRoomCheckBorderColor);
            box.raycastTarget = false;
            UIKit.Place((RectTransform)box.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(leftEdge + 18f, 0f), new Vector2(32f, 32f));

            var fill = UIKit.AddImage(box.transform, "Fill", CreateRoomCheckFillColor);
            fill.raycastTarget = false;
            UIKit.Stretch((RectTransform)fill.transform, 2f, 2f, 2f, 2f);

            var mark = UIKit.AddImage(box.transform, "Mark", CreateRoomCheckMarkColor);
            mark.raycastTarget = false;
            UIKit.Place((RectTransform)mark.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(20f, 20f));
            mark.gameObject.SetActive(initial);

            var text = UIKit.AddText(hit.transform, "Label", label, 27, CreateRoomValueColor,
                TextAnchor.MiddleLeft);
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(leftEdge + 34f + (width - 56f) * 0.5f, 0f), new Vector2(width - 56f, 40f));
        }

        private static GameObject BuildMail(string path)
        {
            var root = UIKit.CreatePopupFrame("邮件", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            string[] subjects = { "系统补偿：新手金币", "活动奖励：钻石", "好友赠送：体力" };
            for (int i = 0; i < subjects.Length; i++)
            {
                var row = UIKit.AddImage(content, $"Mail{i}", UIKit.PanelBgLight);
                UIKit.Place((RectTransform)row.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -20f - i * 150f), new Vector2(780f, 130f));

                var title = UIKit.AddText(row.transform, "Title", subjects[i], 32, UIKit.White, TextAnchor.MiddleLeft);
                UIKit.Stretch((RectTransform)title.transform, 28f, 0f, 180f, 0f);

                var state = UIKit.AddText(row.transform, "State", "未领取", 28, UIKit.Gold, TextAnchor.MiddleRight);
                UIKit.Stretch((RectTransform)state.transform, 0f, 0f, 30f, 0f);
            }

            var claim = UIKit.AddButton(content, "_btnClaimAll", "一键领取", UIKit.Gold, 38);
            UIKit.Place((RectTransform)claim.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 30f), new Vector2(420f, 120f));

            root.gameObject.AddComponent<MailPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private static GameObject BuildRank(string path)
        {
            var root = UIKit.CreatePopupFrame("排行榜", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            string[] rows = { "1. 牌神小明   12800", "2. 常德跑王   11200", "3. 一炮双响   9800" };
            for (int i = 0; i < rows.Length; i++)
            {
                var row = UIKit.AddImage(content, $"Rank{i}", UIKit.PanelBgLight);
                UIKit.Place((RectTransform)row.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -20f - i * 140f), new Vector2(780f, 120f));

                var label = UIKit.AddText(row.transform, "Label", rows[i], 32, UIKit.White, TextAnchor.MiddleLeft);
                UIKit.Stretch((RectTransform)label.transform, 30f, 0f, 30f, 0f);
            }

            var myRank = UIKit.AddText(content, "_txtMyRank", "我的排名：第 128 名", 32, UIKit.Gold);
            UIKit.Place((RectTransform)myRank.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 40f), new Vector2(600f, 60f));

            root.gameObject.AddComponent<RankPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private static GameObject BuildSettings(string path)
        {
            var root = UIKit.CreatePopupFrame("设置", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var music = UIKit.AddButton(content, "_btnMusicToggle", "音乐：开", UIKit.PanelBgLight, 36);
            UIKit.Place((RectTransform)music.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -40f), new Vector2(620f, 110f));

            var sound = UIKit.AddButton(content, "_btnSoundToggle", "音效：开", UIKit.PanelBgLight, 36);
            UIKit.Place((RectTransform)sound.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -180f), new Vector2(620f, 110f));

            var logout = UIKit.AddButton(content, "_btnLogout", "退出登录", UIKit.Red, 36);
            UIKit.Place((RectTransform)logout.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -320f), new Vector2(620f, 110f));

            var version = UIKit.AddText(content, "_txtVersion", "版本 v1.0.0 (Demo)", 28, UIKit.Gray);
            UIKit.Place(version.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 40f), new Vector2(600f, 50f));

            root.gameObject.AddComponent<SettingsPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private static GameObject BuildBag(string path)
        {
            var root = UIKit.CreatePopupFrame("背包", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            string[] tabs = { "道具", "称号", "头像框", "碎片" };

            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = UIKit.AddButton(content, $"_btnTab{i}", tabs[i], UIKit.Green, 32);
                UIKit.Place((RectTransform)tab.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(10f, -20f - i * 118f), new Vector2(160f, 100f));
            }

            var bagArea = UIKit.AddImage(content, "BagArea", new Color(1f, 1f, 1f, 0.08f));
            UIKit.Place((RectTransform)bagArea.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-10f, -20f), new Vector2(600f, 880f));

            var empty = UIKit.AddText(bagArea.transform, "_txtEmpty", "什么都没有哦", 34, UIKit.Gray);
            UIKit.Stretch((RectTransform)empty.transform);

            root.gameObject.AddComponent<BagPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private static GameObject BuildNotice(string path)
        {
            var root = UIKit.CreatePopupFrame("公告", new Vector2(880f, 1180f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var body = UIKit.AddText(content, "_txtBody", "暂无公告", 30, UIKit.White, TextAnchor.UpperLeft);
            UIKit.Stretch((RectTransform)body.transform, 20f, 20f, 20f, 20f);

            root.gameObject.AddComponent<NoticePanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private static GameObject BuildExitRoom(string path)
        {
            var root = UIKit.CreatePopupFrame("退出房间", new Vector2(760f, 520f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var tip = UIKit.AddText(content, "_txtTip", "确定要退出当前房间吗？", 34, UIKit.White);
            UIKit.Place((RectTransform)tip.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -40f), new Vector2(640f, 80f));

            var confirm = UIKit.AddButton(content, "_btnConfirm", "确定退出", UIKit.Red, 34);
            UIKit.Place((RectTransform)confirm.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-150f, 30f), new Vector2(260f, 100f));

            var cancel = UIKit.AddButton(content, "_btnCancel", "继续游戏", UIKit.Green, 34);
            UIKit.Place((RectTransform)cancel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(150f, 30f), new Vector2(260f, 100f));

            root.gameObject.AddComponent<ExitRoomPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>玩家距离弹窗：玩家1 左上、玩家2 右上、自己 底部居中，三条连线标注距离。</summary>
        public static GameObject BuildDistance(string path)
        {
            var root = UIKit.CreatePopupFrame("玩家距离", new Vector2(1000f, 1200f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            // 连线先创建，保证渲染在卡片下方（卡片会遮住连线两端）。
            var line12 = AddDistanceLine(content, "_imgLine12");
            var lineSelf1 = AddDistanceLine(content, "_imgLineSelf1");
            var lineSelf2 = AddDistanceLine(content, "_imgLineSelf2");

            BuildDistanceCard(content, "Card1", "玩家1", new Vector2(-230f, 300f), UIKit.Blue);
            BuildDistanceCard(content, "Card2", "玩家2", new Vector2(230f, 300f), UIKit.Blue);
            BuildDistanceCard(content, "CardSelf", "自己", new Vector2(0f, -200f), UIKit.Green);

            AddDistanceLabel(content, "_txtDist12", "10米", new Vector2(0f, 334f));
            AddDistanceLabel(content, "_txtDistSelf1", "50公里", new Vector2(-284f, 50f));
            AddDistanceLabel(content, "_txtDistSelf2", "50公里", new Vector2(284f, 50f));

            var tip = UIKit.AddText(content, "_txtTip", "距离由各玩家上报的定位坐标在本地计算，仅供参考", 26, UIKit.Gray);
            UIKit.Place((RectTransform)tip.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(880f, 46f));

            root.gameObject.AddComponent<PlayerDistancePanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>位置相近提醒弹窗：冲突说明 + 确认继续 / 退出房间。</summary>
        public static GameObject BuildLocationConfirm(string path)
        {
            var root = UIKit.CreatePopupFrame("位置相近提醒", new Vector2(900f, 780f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            var warning = UIKit.AddText(content, "_txtWarning",
                "检测到以下玩家与你的位置相近（100 米内）：", 32, UIKit.White, TextAnchor.UpperLeft);
            UIKit.Place((RectTransform)warning.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -10f), new Vector2(760f, 430f));

            var confirm = UIKit.AddButton(content, "_btnConfirm", "确认继续", UIKit.Green, 36);
            UIKit.Place((RectTransform)confirm.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-180f, 40f), new Vector2(300f, 110f));

            var leave = UIKit.AddButton(content, "_btnLeave", "退出房间", UIKit.Red, 36);
            UIKit.Place((RectTransform)leave.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(180f, 40f), new Vector2(300f, 110f));

            root.gameObject.AddComponent<LocationConfirmPanel>();
            ApplyCjkFont(root.gameObject);

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>快捷语音弹窗：8 条预设语音按钮。</summary>
        public static GameObject BuildVoice(string path)
        {
            var root = UIKit.CreatePopupFrame("快捷语音", new Vector2(1000f, 980f),
                out _, out _, out _, out var panelRect);
            var content = CreateContent(panelRect);

            for (int i = 0; i < VoicePanel.Presets.Length; i++)
            {
                int row = i / 2;
                int column = i % 2;
                var button = UIKit.AddButton(content, "_btnVoice" + (i + 1), VoicePanel.Presets[i],
                    UIKit.PanelBgLight, 28);
                UIKit.Place((RectTransform)button.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(column == 0 ? -240f : 240f, -20f - row * 150f), new Vector2(440f, 120f));
            }

            root.gameObject.AddComponent<VoicePanel>();
            ApplyCjkFont(root.gameObject);

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>通用选项弹窗：标题 + 可选副标题 + 可滚动选项列表（模板节点由脚本按数据克隆）。</summary>
        public static GameObject BuildActionChoice(string path)
        {
            var root = UIKit.CreatePopupFrame("请选择", new Vector2(880f, 1100f),
                out _, out _, out _, out var panelRect);
            root.name = "Panel_ActionChoice";

            // 与运行时布局一致：四周 24，顶部预留标题栏高度 100。
            var content = UIKit.Create("Content", panelRect);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.offsetMin = new Vector2(24f, 24f);
            content.offsetMax = new Vector2(-24f, -100f);

            var subtitle = UIKit.AddText(content, "Subtitle", string.Empty, 24, UIKit.Gray);
            UIKit.Place(subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 432f), new Vector2(760f, 64f));
            subtitle.gameObject.SetActive(false);

            var scrollImage = UIKit.AddImage(content, "Choices", new Color(0f, 0f, 0f, 0.16f));
            var scrollRect = (RectTransform)scrollImage.transform;
            UIKit.Place(scrollRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -50f), new Vector2(800f, 800f));
            scrollImage.raycastTarget = true;

            var scroll = scrollImage.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 24f;

            var viewport = UIKit.Create("Viewport", scrollImage.transform);
            UIKit.Stretch(viewport, 8f, 8f, 8f, 8f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var list = UIKit.Create("Content", viewport);
            list.anchorMin = new Vector2(0f, 1f);
            list.anchorMax = new Vector2(1f, 1f);
            list.pivot = new Vector2(0.5f, 1f);
            list.anchoredPosition = Vector2.zero;
            list.sizeDelta = new Vector2(0f, 800f);

            scroll.viewport = viewport;
            scroll.content = list;

            // 选项模板：默认隐藏，脚本按选项数量克隆并排版。
            var template = UIKit.AddButton(list, "ChoiceTemplate", string.Empty, UIKit.Green, 28);
            var templateRect = (RectTransform)template.transform;
            templateRect.anchorMin = new Vector2(0.5f, 1f);
            templateRect.anchorMax = new Vector2(0.5f, 1f);
            templateRect.pivot = new Vector2(0.5f, 1f);
            templateRect.anchoredPosition = Vector2.zero;
            templateRect.sizeDelta = new Vector2(740f, 96f);

            // 模板按钮自带的 Label 与 Name/Detail 重叠，移除。
            var templateLabel = template.transform.Find("Label");
            if (templateLabel != null) UnityEngine.Object.DestroyImmediate(templateLabel.gameObject);

            var nameText = UIKit.AddText(template.transform, "Name", string.Empty, 28, UIKit.White,
                TextAnchor.MiddleLeft);
            UIKit.Place(nameText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 18f), new Vector2(700f, 40f));
            nameText.raycastTarget = false;
            nameText.resizeTextForBestFit = true;
            nameText.resizeTextMinSize = 16;
            nameText.resizeTextMaxSize = 28;

            var detailText = UIKit.AddText(template.transform, "Detail", string.Empty, 23, UIKit.Gray,
                TextAnchor.MiddleLeft);
            UIKit.Place(detailText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -22f), new Vector2(700f, 34f));
            detailText.raycastTarget = false;
            detailText.resizeTextForBestFit = true;
            detailText.resizeTextMinSize = 14;
            detailText.resizeTextMaxSize = 23;

            template.gameObject.SetActive(false);

            root.gameObject.AddComponent<ActionChoicePanel>();
            ApplyCjkFont(root.gameObject);

            return UIKit.SavePrefab(root.gameObject, path);
        }

        /// <summary>房间解散结算：标题 + 原因 + 局数 + 按座位排列的得分行（模板由脚本克隆）。</summary>
        public static GameObject BuildRoomClosed(string path)
        {
            var root = UIKit.CreatePopupFrame("房间已解散", new Vector2(880f, 1200f),
                out _, out _, out _, out var panelRect);
            root.name = "Panel_RoomClosed";

            var content = UIKit.Create("Content", panelRect);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.offsetMin = new Vector2(24f, 24f);
            content.offsetMax = new Vector2(-24f, -100f);

            var reason = UIKit.AddText(content, "Reason", string.Empty, 28, UIKit.Gray);
            UIKit.Place(reason.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 400f), new Vector2(760f, 60f));
            reason.raycastTarget = false;
            reason.gameObject.SetActive(false);

            var rounds = UIKit.AddText(content, "Rounds", string.Empty, 26, UIKit.Gray);
            UIKit.Place(rounds.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 320f), new Vector2(760f, 50f));
            rounds.raycastTarget = false;
            rounds.gameObject.SetActive(false);

            var empty = UIKit.AddText(content, "Empty", "暂无战绩", 30, UIKit.Gray);
            UIKit.Place(empty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 280f), new Vector2(700f, 60f));
            empty.raycastTarget = false;
            empty.gameObject.SetActive(false);

            // 得分行模板：脚本按玩家数量克隆并纵向排列。
            var row = UIKit.AddImage(content, "ScoreRowTemplate", new Color(1f, 1f, 1f, 0.07f));
            var rowRect = (RectTransform)row.transform;
            UIKit.Place(rowRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 240f), new Vector2(760f, 104f));
            row.raycastTarget = false;

            var nameText = UIKit.AddText(row.transform, "Name", string.Empty, 30, UIKit.White,
                TextAnchor.MiddleLeft);
            UIKit.Place(nameText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-100f, 0f), new Vector2(520f, 48f));
            nameText.raycastTarget = false;
            nameText.resizeTextForBestFit = true;
            nameText.resizeTextMinSize = 18;
            nameText.resizeTextMaxSize = 30;

            var deltaText = UIKit.AddText(row.transform, "Delta", string.Empty, 32, UIKit.Green,
                TextAnchor.MiddleRight);
            UIKit.Place(deltaText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(270f, 0f), new Vector2(220f, 48f));
            deltaText.raycastTarget = false;
            deltaText.resizeTextForBestFit = true;
            deltaText.resizeTextMinSize = 18;
            deltaText.resizeTextMaxSize = 32;

            row.gameObject.SetActive(false);

            var closeButton = UIKit.AddButton(content, "BtnClose", "返回大厅", UIKit.Gold, 30);
            UIKit.Place((RectTransform)closeButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -460f), new Vector2(300f, 76f));

            root.gameObject.AddComponent<RoomClosedPanel>();
            ApplyCjkFont(root.gameObject);

            return UIKit.SavePrefab(root.gameObject, path);
        }

        private static Image AddDistanceLine(Transform parent, string name)
        {
            var image = UIKit.AddImage(parent, name, new Color(1f, 1f, 1f, 0.35f));
            image.raycastTarget = false;
            var rect = (RectTransform)image.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(100f, 4f);
            return image;
        }

        private static void BuildDistanceCard(Transform parent, string name, string role, Vector2 position, Color color)
        {
            var card = UIKit.AddImage(parent, name, color);
            UIKit.Place((RectTransform)card.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                position, new Vector2(250f, 150f));

            var roleText = UIKit.AddText(card.transform, "_txtRole", role, 26, new Color(1f, 1f, 1f, 0.75f));
            UIKit.Place(roleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -12f), new Vector2(230f, 36f));

            var nameText = UIKit.AddText(card.transform, "_txtName", role, 36, UIKit.White);
            UIKit.Place(nameText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -8f), new Vector2(230f, 52f));
        }

        private static void AddDistanceLabel(Transform parent, string name, string text, Vector2 position)
        {
            var label = UIKit.AddText(parent, name, text, 32, UIKit.Gold);
            UIKit.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                position, new Vector2(300f, 46f));
        }
    }
}
