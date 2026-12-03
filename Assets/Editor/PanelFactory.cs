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
                { typeof(RoomSelectPanel), BuildRoomSelect(folder + "/Panel_RoomSelect.prefab") },
                { typeof(ShopPanel), BuildShop(folder + "/Panel_Shop.prefab") },
                { typeof(MailPanel), BuildMail(folder + "/Panel_Mail.prefab") },
                { typeof(RankPanel), BuildRank(folder + "/Panel_Rank.prefab") },
                { typeof(SettingsPanel), BuildSettings(folder + "/Panel_Settings.prefab") },
                { typeof(BagPanel), BuildBag(folder + "/Panel_Bag.prefab") },
                { typeof(NoticePanel), BuildNotice(folder + "/Panel_Notice.prefab") },
                { typeof(ExitRoomPanel), BuildExitRoom(folder + "/Panel_ExitRoom.prefab") },
                { typeof(PlayerDistancePanel), BuildDistance(folder + "/Panel_Distance.prefab") },
                { typeof(BuyConfirmPanel), BuildBuyConfirm(folder + "/Panel_BuyConfirm.prefab") },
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

            var account = UIKit.AddInput(card.transform, "_inputAccount", "请输入账号（可留空游客登录）", false);
            UIKit.Place((RectTransform)account.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -40f), new Vector2(660f, 110f));

            var password = UIKit.AddInput(card.transform, "_inputPassword", "请输入密码", true);
            UIKit.Place((RectTransform)password.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -180f), new Vector2(660f, 110f));

            var loginButton = UIKit.AddButton(card.transform, "_btnLogin", "登 录", UIKit.Gold, 40);
            UIKit.Place((RectTransform)loginButton.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -340f), new Vector2(660f, 120f));
            loginButton.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            var guestButton = UIKit.AddButton(card.transform, "_btnGuest", "游客登录", UIKit.Green, 38);
            UIKit.Place((RectTransform)guestButton.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -490f), new Vector2(660f, 118f));

            var wechatButton = UIKit.AddButton(card.transform, "_btnWechat", "微信登录", UIKit.Blue, 38);
            UIKit.Place((RectTransform)wechatButton.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -638f), new Vector2(660f, 118f));

            var status = UIKit.AddText(card.transform, "_txtStatus", "输入账号或直接游客登录", 28, UIKit.Gray);
            UIKit.Place(status.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -790f), new Vector2(660f, 70f));

            var version = UIKit.AddText(root, "_txtVersion", "v1.0.0  Demo", 26, UIKit.Gray);
            UIKit.Place(version.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 50f), new Vector2(600f, 50f));

            ApplyCjkFont(root.gameObject);

            // 控件引用由 PanelScriptGenerator 生成到 LoginController 的「自动生成」区域，
            // 这里只负责挂组件，节点名保持 _inputAccount / _btnLogin 等前缀供生成器识别。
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
        [MenuItem("长牌/重建登录界面", false, 21)]
        public static void RebuildLoginPanel()
        {
            BuildLogin(ProjectBootstrapper.LoginPrefabFolder + "/Panel_Login.prefab");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[生成器] Panel_Login.prefab 已重建（控件引用由面板脚本生成器维护）");
        }

        // ============================== 弹窗 ==============================

        /// <summary>选场界面：左侧玩法选择，右侧场次选择，底部快速开始。</summary>
        public static GameObject BuildRoomSelect(string path)
        {
            var root = UIKit.CreatePopupFrame("选择玩法与场次", new Vector2(1080f, 1920f),
                out _, out _, out _, out var panelRect);

            var panelImage = panelRect.GetComponent<Image>();
            if (panelImage != null) panelImage.color = new Color32(0xC9, 0xE6, 0xE1, 0xFF);

            var content = CreateContent(panelRect);

            // ---- 左侧玩法栏 ----
            var rail = UIKit.AddImage(content, "ModeRail", new Color32(0xF8, 0xF0, 0xDD, 0xFF));
            rail.raycastTarget = false;
            UIKit.Place((RectTransform)rail.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(300f, 1220f));

            string[] modes = { "常德跑胡子", "十三张", "抓二游", "天地大贰" };
            for (int i = 0; i < modes.Length; i++)
            {
                var modeButton = UIKit.AddButton(rail.transform, $"_btnMode{i}", modes[i], UIKit.PanelBgLight, 44);
                UIKit.Place((RectTransform)modeButton.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -20f - i * 190f), new Vector2(260f, 160f));
                modeButton.GetComponentInChildren<Text>().color = new Color32(0x2F, 0x6E, 0x63, 0xFF);

                if (i == 2)
                {
                    var badge = UIKit.AddImage(modeButton.transform, "Badge", new Color32(0xF2, 0x6B, 0x5A, 0xFF));
                    badge.raycastTarget = false;
                    UIKit.Place((RectTransform)badge.transform, new Vector2(1f, 1f), new Vector2(1f, 0f),
                        new Vector2(-6f, -2f), new Vector2(96f, 38f));

                    var badgeText = UIKit.AddText(badge.transform, "BadgeText", "新玩法", 20, Color.white);
                    UIKit.Stretch((RectTransform)badgeText.transform);
                }
            }

            var promo = UIKit.AddImage(rail.transform, "Promo", new Color32(0x9F, 0xD8, 0x8E, 0xFF));
            promo.raycastTarget = false;
            UIKit.Place((RectTransform)promo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -820f), new Vector2(260f, 190f));
            var promoText = UIKit.AddText(promo.transform, "Label", "雀行有礼", 34, Color.white);
            UIKit.Stretch((RectTransform)promoText.transform);

            var city = UIKit.AddImage(rail.transform, "City", new Color32(0x6F, 0xB8, 0xE8, 0xFF));
            city.raycastTarget = false;
            UIKit.Place((RectTransform)city.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -1050f), new Vector2(260f, 130f));
            var cityText = UIKit.AddText(city.transform, "Label", "同城竞技", 32, Color.white);
            UIKit.Stretch((RectTransform)cityText.transform);

            // ---- 右侧场次列表 ----
            var roomList = UIKit.Create("RoomList", content);
            UIKit.Stretch(roomList);

            string[] names = { "初级场", "中级场", "高级场", "专家场" };
            string[] scores = { "200", "500", "1000", "2000" };
            string[] players = { "39200", "15402", "11202", "8032" };
            string[] ranges = { "1千~2万", "5千~5万", "2万~20万", "5万~50万" };
            Color[] cardColors =
            {
                new Color32(0x6C, 0xC7, 0xDC, 0xFF),
                new Color32(0x77, 0xC0, 0x6F, 0xFF),
                new Color32(0x6F, 0x9F, 0xDE, 0xFF),
                new Color32(0x9B, 0x8C, 0xE0, 0xFF),
            };

            for (int i = 0; i < names.Length; i++)
            {
                var card = UIKit.AddImage(roomList, $"_btnRoom{i}", cardColors[i]);
                var cardButton = card.gameObject.AddComponent<Button>();
                cardButton.targetGraphic = card;
                cardButton.transition = Selectable.Transition.None;
                UIKit.Place((RectTransform)card.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -10f - i * 330f), new Vector2(660f, 300f));

                var nameText = UIKit.AddText(card.transform, "_txtName", names[i], 64, Color.white, TextAnchor.MiddleLeft);
                UIKit.Place(nameText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(32f, 55f), new Vector2(300f, 90f));

                var baseText = UIKit.AddText(card.transform, "_txtBase", "底分", 28,
                    new Color32(0xEA, 0xF7, 0xF6, 0xFF), TextAnchor.MiddleRight);
                UIKit.Place(baseText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(-150f, 70f), new Vector2(100f, 40f));

                var scoreText = UIKit.AddText(card.transform, "_txtScore", scores[i], 80, Color.white, TextAnchor.MiddleRight);
                UIKit.Place(scoreText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(-32f, 10f), new Vector2(210f, 110f));

                var playersText = UIKit.AddText(card.transform, "_txtPlayers", $"人数 {players[i]}", 28,
                    new Color32(0xE8, 0xF7, 0xF6, 0xFF), TextAnchor.MiddleLeft);
                UIKit.Place(playersText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(32f, 28f), new Vector2(260f, 44f));

                var rangeText = UIKit.AddText(card.transform, "_txtRange", ranges[i], 28,
                    new Color32(0xE8, 0xF7, 0xF6, 0xFF), TextAnchor.MiddleRight);
                UIKit.Place(rangeText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-32f, 28f), new Vector2(260f, 44f));

                var chosen = UIKit.AddText(card.transform, "_txtChosen", "已选择", 26,
                    new Color32(0xFF, 0xE8, 0xA8, 0xFF), TextAnchor.MiddleRight);
                UIKit.Place(chosen.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-30f, -10f), new Vector2(160f, 40f));
            }

            var tip = UIKit.AddText(content, "_txtTip", "当前选择：常德跑胡子 · 初级场    底分 200", 30,
                new Color32(0x2F, 0x6E, 0x63, 0xFF));
            UIKit.Place(tip.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 190f), new Vector2(940f, 50f));

            var startButton = UIKit.AddButton(content, "_btnStart", "快速开始\n常德跑胡子 · 初级场", UIKit.Gold, 44);
            UIKit.Place((RectTransform)startButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 20f), new Vector2(560f, 150f));
            startButton.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            root.gameObject.AddComponent<RoomSelectPanel>();

            return UIKit.SavePrefab(root.gameObject, path);
        }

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
        [MenuItem("长牌/重建商城界面", false, 20)]
        public static void RebuildShopPanel()
        {
            BuildShop(ProjectBootstrapper.PanelFolder + "/Panel_Shop.prefab");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[生成器] Panel_Shop.prefab 已重建（ScrollView 循环列表）");
        }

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
