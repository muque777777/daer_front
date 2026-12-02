using System;
using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Game;
using ChangPai.Net;
using ChangPai.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 生成 Login / Lobby / GameWindows 三个场景。
    /// 大厅与牌桌的 UI 全部拆成独立预制件（Resources/UI/Panel_Lobby、Panel_Table），
    /// 场景里只保留 Canvas、UIRoot 与 UISceneBootstrap，运行时再加载对应 UI。
    /// </summary>
    public static class SceneFactory
    {
        private const string UIResourceFolder = "Assets/Resources/UI";
        private const string LobbyUIPath = "UI/Panel_Lobby";
        private const string TableUIPath = "UI/Panel_Table";

        public static void BuildAll(string sceneFolder, Dictionary<Type, GameObject> panels,
            GameObject cardPrefab, GameObject seatPrefab)
        {
            UIKit.EnsureFolder(sceneFolder + "/dummy");
            BuildLogin(sceneFolder + "/Login.unity");
            BuildLobby(sceneFolder + "/Lobby.unity", panels);
            BuildTable(sceneFolder + "/GameWindows.unity", panels, cardPrefab, seatPrefab);
        }

        // ============================== 公共 ==============================

        private static Canvas CreateCanvas()
        {
            var go = new GameObject("UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        private static void CreateCamera(Color background)
        {
            var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            go.tag = "MainCamera";
            var camera = go.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.orthographic = true;
        }

        private static void CreateEventSystem()
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static void CreateGameRoot()
        {
            new GameObject("GameRoot", typeof(NetworkManager), typeof(AppBootstrap));
        }

        /// <summary>创建场景加载器节点：UIRoot + UISceneBootstrap。</summary>
        private static void CreateUIRoot(Canvas canvas, string uiPrefabPath)
        {
            var uiRoot = UIKit.Create("UIRoot", canvas.transform);
            UIKit.Stretch(uiRoot);
            var bootstrap = uiRoot.gameObject.AddComponent<UISceneBootstrap>();
            UIKit.SetString(bootstrap, "uiPrefabPath", uiPrefabPath);
        }

        // ============================== 登录 ==============================

        private static void BuildLogin(string path)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera(UIKit.BgDark);
            CreateEventSystem();

            var canvas = CreateCanvas();

            // 登录界面是独立预制件（Resources/UI/Panel_Login），
            // 场景中只保留 UIRoot + 启动器，运行时再实例化，避免登录 UI 直接摆在 UICanvas 下。
            var uiRoot = UIKit.Create("UIRoot", canvas.transform);
            UIKit.Stretch(uiRoot);
            uiRoot.gameObject.AddComponent<LoginSceneBootstrap>();

            CreateGameRoot();
            EditorSceneManager.SaveScene(scene, path);
        }

        // ============================== 大厅 ==============================

        private static void BuildLobby(string path, Dictionary<Type, GameObject> panels)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera(UIKit.BgDark);
            CreateEventSystem();

            var canvas = CreateCanvas();
            BuildLobbyUIPrefab(panels);
            CreateUIRoot(canvas, LobbyUIPath);

            CreateGameRoot();
            EditorSceneManager.SaveScene(scene, path);
        }

        /// <summary>把大厅 UI 全部搭在临时根节点下，保存为 Resources 预制件。</summary>
        private static void BuildLobbyUIPrefab(Dictionary<Type, GameObject> panels)
        {
            var root = UIKit.Create("Panel_Lobby", null);
            UIKit.Stretch(root);

            var background = UIKit.AddImage(root, "_imgBackground", UIKit.BgDark);
            UIKit.Stretch((RectTransform)background.transform);

            // ---- 顶部信息栏 ----
            var topBar = UIKit.AddImage(root, "_imgTopBar", UIKit.PanelBg);
            var topRect = (RectTransform)topBar.transform;
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.anchoredPosition = Vector2.zero;
            topRect.sizeDelta = new Vector2(0f, 330f);

            var avatar = UIKit.AddImage(topBar.transform, "_imgAvatar", new Color(1f, 1f, 1f, 0.25f));
            UIKit.Place((RectTransform)avatar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -30f), new Vector2(132f, 132f));

            var nickname = UIKit.AddText(topBar.transform, "_txtNickname", "游客23868232", 36, UIKit.White, TextAnchor.MiddleLeft);
            UIKit.Place((RectTransform)nickname.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(178f, -34f), new Vector2(420f, 52f));

            var playerId = UIKit.AddText(topBar.transform, "_txtPlayerId", "ID:23868232", 26, UIKit.Gray, TextAnchor.MiddleLeft);
            UIKit.Place((RectTransform)playerId.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(178f, -90f), new Vector2(420f, 36f));

            var level = UIKit.AddText(topBar.transform, "_txtLevel", "Lv.1", 28, UIKit.Gold, TextAnchor.MiddleLeft);
            UIKit.Place((RectTransform)level.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(178f, -132f), new Vector2(300f, 40f));

            var diamond = UIKit.AddText(topBar.transform, "_txtDiamond", "18", 32, UIKit.White, TextAnchor.MiddleRight);
            UIKit.Place((RectTransform)diamond.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -44f), new Vector2(300f, 48f));

            var gold = UIKit.AddText(topBar.transform, "_txtGold", "1.11万", 32, UIKit.Gold, TextAnchor.MiddleRight);
            UIKit.Place((RectTransform)gold.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -100f), new Vector2(300f, 48f));

            // 顶部功能按钮
            var firstRecharge = UIKit.AddButton(topBar.transform, "_btnFirstRecharge", "首购好礼", UIKit.PanelBgLight, 30);
            UIKit.Place((RectTransform)firstRecharge.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-390f, -222f), new Vector2(220f, 86f));

            var activity = UIKit.AddButton(topBar.transform, "_btnActivity", "活动中心", UIKit.PanelBgLight, 30);
            UIKit.Place((RectTransform)activity.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-130f, -222f), new Vector2(220f, 86f));

            var dailyTask = UIKit.AddButton(topBar.transform, "_btnDailyTask", "每日任务", UIKit.PanelBgLight, 30);
            UIKit.Place((RectTransform)dailyTask.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(130f, -222f), new Vector2(220f, 86f));

            var noticeButton = UIKit.AddButton(topBar.transform, "_btnNotice", "公告", UIKit.PanelBgLight, 30);
            UIKit.Place((RectTransform)noticeButton.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(390f, -222f), new Vector2(220f, 86f));

            // ---- 横幅 ----
            var banner = UIKit.AddImage(root, "_imgBanner", new Color32(0x2E, 0x5A, 0x8C, 0xFF));
            UIKit.Place((RectTransform)banner.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -360f), new Vector2(960f, 150f));
            var bannerText = UIKit.AddText(banner.transform, "_txtBanner",
                "钻石新玩法 · 倒计时 04:58:09", 34, UIKit.White);
            UIKit.Stretch((RectTransform)bannerText.transform, 20f, 10f, 20f, 10f);

            // ---- 跑马灯 ----
            var marqueeBg = UIKit.AddImage(root, "_imgMarquee", new Color(0f, 0f, 0f, 0.35f));
            UIKit.Place((RectTransform)marqueeBg.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -530f), new Vector2(960f, 66f));
            marqueeBg.gameObject.AddComponent<RectMask2D>();
            var marqueeText = UIKit.AddText(marqueeBg.transform, "_txtMarqueeContent",
                "恭喜 玩家*** 在常德跑胡子中级场胡牌 +6000 豆", 30, UIKit.Gold, TextAnchor.MiddleLeft);
            UIKit.Place(marqueeText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(2400f, 66f));
            var marquee = marqueeBg.gameObject.AddComponent<MarqueeText>();
            UIKit.SetRef(marquee, "content", marqueeText.rectTransform);

            // ---- 玩法宫格 ----
            var challenge = UIKit.AddButton(root, "_btnChallenge", "闯关夺宝", UIKit.PanelBgLight, 42);
            UIKit.Place((RectTransform)challenge.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-240f, -620f), new Vector2(440f, 220f));

            var match = UIKit.AddButton(root, "_btnMatch", "比赛场", UIKit.PanelBgLight, 42);
            UIKit.Place((RectTransform)match.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-240f, -860f), new Vector2(440f, 220f));

            var local = UIKit.AddButton(root, "_btnLocal", "同城竞技", UIKit.PanelBgLight, 42);
            UIKit.Place((RectTransform)local.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-240f, -1100f), new Vector2(440f, 180f));

            var paoHuZi = UIKit.AddButton(root, "_btnPaoHuZi", "常德跑胡子\n点击进入场次", UIKit.Green, 52);
            UIKit.Place((RectTransform)paoHuZi.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(240f, -620f), new Vector2(440f, 660f));

            var thirteen = UIKit.AddButton(root, "_btnThirteen", "十三张", UIKit.Gold, 42);
            UIKit.Place((RectTransform)thirteen.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(240f, -1320f), new Vector2(440f, 180f));
            thirteen.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            // ---- 快速开始 ----
            var quickStart = UIKit.AddButton(root, "_btnQuickStart", "快速开始", UIKit.Red, 44);
            UIKit.Place((RectTransform)quickStart.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 210f), new Vector2(520f, 120f));

            // ---- 底部导航 ----
            var bag = UIKit.AddButton(root, "_btnNavBag", "背包", UIKit.PanelBgLight, 32);
            UIKit.Place((RectTransform)bag.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-400f, 40f), new Vector2(190f, 120f));

            var shop = UIKit.AddButton(root, "_btnNavShop", "商城", UIKit.PanelBgLight, 32);
            UIKit.Place((RectTransform)shop.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-200f, 40f), new Vector2(190f, 120f));

            var mail = UIKit.AddButton(root, "_btnNavMail", "邮件", UIKit.PanelBgLight, 32);
            UIKit.Place((RectTransform)mail.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 40f), new Vector2(190f, 120f));

            var rank = UIKit.AddButton(root, "_btnNavRank", "排行", UIKit.PanelBgLight, 32);
            UIKit.Place((RectTransform)rank.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(200f, 40f), new Vector2(190f, 120f));

            var settings = UIKit.AddButton(root, "_btnNavSettings", "设置", UIKit.PanelBgLight, 32);
            UIKit.Place((RectTransform)settings.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(400f, 40f), new Vector2(190f, 120f));

            // ---- UIManager ----
            var uiRoot = UIKit.Create("UI", root);
            UIKit.Stretch(uiRoot);
            var panelRoot = UIKit.Create("PanelRoot", uiRoot);
            UIKit.Stretch(panelRoot);

            var uiManager = uiRoot.gameObject.AddComponent<UIManager>();
            UIKit.SetRef(uiManager, "panelRoot", panelRoot);
            UIKit.SetRefArray(uiManager, "panelPrefabs", new UnityEngine.Object[]
            {
                panels[typeof(RoomSelectPanel)].GetComponent<UIPanel>(),
                panels[typeof(ShopPanel)].GetComponent<UIPanel>(),
                panels[typeof(BuyConfirmPanel)].GetComponent<UIPanel>(),
                panels[typeof(MailPanel)].GetComponent<UIPanel>(),
                panels[typeof(RankPanel)].GetComponent<UIPanel>(),
                panels[typeof(SettingsPanel)].GetComponent<UIPanel>(),
                panels[typeof(BagPanel)].GetComponent<UIPanel>(),
                panels[typeof(NoticePanel)].GetComponent<UIPanel>(),
            });

            // ---- 大厅控制器（挂在预制件根节点） ----
            var controller = root.gameObject.AddComponent<LobbyController>();
            UIKit.SetRef(controller, "uiManager", uiManager);
            UIKit.SetRef(controller, "nicknameText", nickname);
            UIKit.SetRef(controller, "playerIdText", playerId);
            UIKit.SetRef(controller, "levelText", level);
            UIKit.SetRef(controller, "goldText", gold);
            UIKit.SetRef(controller, "diamondText", diamond);
            UIKit.SetRef(controller, "bannerText", bannerText);
            UIKit.SetRef(controller, "marquee", marquee);
            UIKit.SetRef(controller, "quickStartButton", quickStart);
            UIKit.SetRef(controller, "paoHuZiButton", paoHuZi);
            UIKit.SetRef(controller, "thirteenButton", thirteen);
            UIKit.SetRef(controller, "matchButton", match);
            UIKit.SetRef(controller, "challengeButton", challenge);
            UIKit.SetRef(controller, "localButton", local);
            UIKit.SetRef(controller, "firstRechargeButton", firstRecharge);
            UIKit.SetRef(controller, "activityButton", activity);
            UIKit.SetRef(controller, "dailyTaskButton", dailyTask);
            UIKit.SetRef(controller, "noticeButton", noticeButton);
            UIKit.SetRef(controller, "bagButton", bag);
            UIKit.SetRef(controller, "shopButton", shop);
            UIKit.SetRef(controller, "mailButton", mail);
            UIKit.SetRef(controller, "rankButton", rank);
            UIKit.SetRef(controller, "settingsButton", settings);

            UIKit.SavePrefab(root.gameObject, UIResourceFolder + "/Panel_Lobby.prefab");
        }

        // ============================== 牌桌 ==============================

        private static void BuildTable(string path, Dictionary<Type, GameObject> panels,
            GameObject cardPrefab, GameObject seatPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera(UIKit.BgDark);
            CreateEventSystem();

            var canvas = CreateCanvas();
            BuildTableUIPrefab(panels, cardPrefab, seatPrefab);
            CreateUIRoot(canvas, TableUIPath);

            CreateGameRoot();
            EditorSceneManager.SaveScene(scene, path);
        }

        /// <summary>把牌桌 UI 全部搭在临时根节点下，保存为 Resources 预制件。</summary>
        private static void BuildTableUIPrefab(Dictionary<Type, GameObject> panels,
            GameObject cardPrefab, GameObject seatPrefab)
        {
            var root = UIKit.Create("Panel_Table", null);
            UIKit.Stretch(root);

            var background = UIKit.AddImage(root, "_imgBackground", new Color32(0x0B, 0x30, 0x2A, 0xFF));
            UIKit.Stretch((RectTransform)background.transform);

            var glow = UIKit.AddImage(root, "_imgGlow", new Color32(0x14, 0x54, 0x48, 0xFF));
            UIKit.Place((RectTransform)glow.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -60f), new Vector2(1040f, 1240f));

            var tableFelt = UIKit.AddImage(root, "_imgTableFelt", new Color32(0x11, 0x46, 0x3C, 0xFF));
            UIKit.Place((RectTransform)tableFelt.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -80f), new Vector2(980f, 1120f));

            var tableInner = UIKit.AddImage(tableFelt.transform, "_imgTableInner", new Color32(0x16, 0x56, 0x49, 0xFF));
            UIKit.Place((RectTransform)tableInner.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(900f, 1040f));

            var roomInfo = UIKit.AddText(root, "_txtRoomInfo", "专家场 · 底分 5000", 30, UIKit.White);
            UIKit.Place(roomInfo.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -22f), new Vector2(700f, 52f));

            var exit = UIKit.AddButton(root, "_btnExit", "退出", UIKit.Red, 26);
            UIKit.Place((RectTransform)exit.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -10f), new Vector2(110f, 56f));

            var seat0 = InstantiateSeat(seatPrefab, root, "_trSeat0",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -80f));
            var seat1 = InstantiateSeat(seatPrefab, root, "_trSeat1",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -80f));
            var seat2 = InstantiateSeat(seatPrefab, root, "_trSeat2",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, -20f));
            var seat3 = InstantiateSeat(seatPrefab, root, "_trSeat3",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 180f));

            var pot = UIKit.AddText(root, "_txtPot", "奖池 6000", 40, UIKit.Gold);
            UIKit.Place(pot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 240f), new Vector2(600f, 64f));

            var countdown = UIKit.AddText(root, "_txtCountdown", "20", 68, UIKit.Gold);
            UIKit.Place(countdown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 140f), new Vector2(160f, 110f));

            var state = UIKit.AddText(root, "_txtState", "轮到你出牌", 30, UIKit.Green);
            UIKit.Place(state.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 60f), new Vector2(700f, 52f));

            var score = UIKit.AddText(root, "_txtScore", "头道  0\n中道  0\n尾道  0\n总分  0", 26,
                UIKit.White, TextAnchor.MiddleRight);
            UIKit.Place(score.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-10f, -160f), new Vector2(240f, 180f));

            // 牌堆：发牌动画起点
            var deckRoot = UIKit.Create("_trDeckRoot", root);
            deckRoot.anchorMin = new Vector2(0.5f, 0.5f);
            deckRoot.anchorMax = new Vector2(0.5f, 0.5f);
            deckRoot.pivot = new Vector2(0.5f, 0.5f);
            deckRoot.anchoredPosition = new Vector2(0f, 350f);
            deckRoot.sizeDelta = new Vector2(120f, 170f);

            var deckBack = UIKit.AddImage(deckRoot, "_imgDeck", Color.white);
            deckBack.sprite = CardArtFactory.LoadBack();
            deckBack.type = Image.Type.Simple;
            deckBack.raycastTarget = false;
            UIKit.Place(deckBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(104f, 156f));

            // 出牌区：拖到此处松手出牌
            var playZone = UIKit.Create("_trPlayZone", root);
            playZone.anchorMin = new Vector2(0.5f, 0.5f);
            playZone.anchorMax = new Vector2(0.5f, 0.5f);
            playZone.pivot = new Vector2(0.5f, 0.5f);
            playZone.anchoredPosition = new Vector2(0f, 480f);
            playZone.sizeDelta = new Vector2(720f, 220f);

            var playHint = UIKit.Create("_trPlayHint", playZone);
            UIKit.Stretch(playHint);
            var hintBg = UIKit.AddImage(playHint, "_imgPlayZone", new Color(1f, 1f, 1f, 0.06f));
            UIKit.Stretch(hintBg.rectTransform);
            var hintText = UIKit.AddText(playHint, "_txtPlayHint", "拖动到此处出牌", 26,
                new Color(1f, 1f, 1f, 0.55f));
            UIKit.Place(hintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(500f, 40f));
            playHint.gameObject.SetActive(false);

            // 牌河：每个座位前方各一列，展示该座位已打出的牌
            var playArea0 = CreatePlayArea(root, "_trPlayArea0",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 260f), new Vector2(300f, 160f));
            var playArea1 = CreatePlayArea(root, "_trPlayArea1",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-180f, -240f), new Vector2(260f, 150f));
            var playArea2 = CreatePlayArea(root, "_trPlayArea2",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(220f, -60f), new Vector2(260f, 150f));
            var playArea3 = CreatePlayArea(root, "_trPlayArea3",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-220f, 80f), new Vector2(260f, 150f));

            // 手牌区域
            var handRoot = UIKit.Create("_trHandRoot", root);
            handRoot.anchorMin = new Vector2(0.5f, 0f);
            handRoot.anchorMax = new Vector2(0.5f, 0f);
            handRoot.pivot = new Vector2(0.5f, 0f);
            handRoot.anchoredPosition = new Vector2(0f, 20f);
            handRoot.sizeDelta = new Vector2(1000f, 230f);

            var handView = handRoot.gameObject.AddComponent<HandView>();
            UIKit.SetRef(handView, "handRoot", handRoot);
            UIKit.SetRef(handView, "cardPrefab", cardPrefab.GetComponent<CardView>());
            UIKit.SetRef(handView, "playZone", playZone);
            UIKit.SetRef(handView, "deckAnchor", deckRoot);
            UIKit.SetRef(handView, "playHint", playHint.gameObject);

            var sort = UIKit.AddButton(root, "_btnSort", "理 牌", new Color32(0x2F, 0x8F, 0x6E, 0xFF), 30);
            UIKit.Place((RectTransform)sort.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 660f), new Vector2(160f, 84f));

            var play = UIKit.AddButton(root, "_btnPlay", "出 牌", UIKit.Gold, 30);
            UIKit.Place((RectTransform)play.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 560f), new Vector2(160f, 84f));
            play.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            var pass = UIKit.AddButton(root, "_btnPass", "过", UIKit.Green, 30);
            UIKit.Place((RectTransform)pass.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 460f), new Vector2(160f, 84f));

            var hint = UIKit.AddButton(root, "_btnHint", "提示", UIKit.Blue, 30);
            UIKit.Place((RectTransform)hint.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 360f), new Vector2(160f, 84f));

            // UIManager（牌桌仅需退出确认）
            var uiRoot = UIKit.Create("UI", root);
            UIKit.Stretch(uiRoot);
            var panelRoot = UIKit.Create("PanelRoot", uiRoot);
            UIKit.Stretch(panelRoot);
            var uiManager = uiRoot.gameObject.AddComponent<UIManager>();
            UIKit.SetRef(uiManager, "panelRoot", panelRoot);
            UIKit.SetRefArray(uiManager, "panelPrefabs", new UnityEngine.Object[]
            {
                panels[typeof(ExitRoomPanel)].GetComponent<UIPanel>(),
            });

            // ---- 牌桌控制器（挂在预制件根节点） ----
            var controller = root.gameObject.AddComponent<TableController>();
            UIKit.SetRef(controller, "uiManager", uiManager);
            UIKit.SetRefArray(controller, "seatViews", new UnityEngine.Object[]
            {
                seat0.GetComponent<SeatView>(),
                seat1.GetComponent<SeatView>(),
                seat2.GetComponent<SeatView>(),
                seat3.GetComponent<SeatView>(),
            });
            UIKit.SetRef(controller, "handView", handView);
            UIKit.SetRef(controller, "sortButton", sort);
            UIKit.SetRef(controller, "playButton", play);
            UIKit.SetRef(controller, "passButton", pass);
            UIKit.SetRef(controller, "hintButton", hint);
            UIKit.SetRef(controller, "exitButton", exit);
            UIKit.SetRef(controller, "roomInfoText", roomInfo);
            UIKit.SetRef(controller, "potText", pot);
            UIKit.SetRef(controller, "countdownText", countdown);
            UIKit.SetRef(controller, "scoreText", score);
            UIKit.SetRef(controller, "stateText", state);
            UIKit.SetRef(controller, "myNameText", seat0.transform.Find("Name")?.GetComponent<Text>());
            UIKit.SetRef(controller, "myGoldText", seat0.transform.Find("Gold")?.GetComponent<Text>());
            UIKit.SetRefArray(controller, "playAreaRoots", new UnityEngine.Object[]
            {
                playArea0,
                playArea1,
                playArea2,
                playArea3,
            });
            UIKit.SetRef(controller, "cardPrefab", cardPrefab.GetComponent<CardView>());

            UIKit.SavePrefab(root.gameObject, UIResourceFolder + "/Panel_Table.prefab");
        }

        /// <summary>单独重建牌桌 UI 预制件（供编辑器一次性重建脚本调用）。</summary>
        public static void RebuildTableUI(GameObject cardPrefab, GameObject seatPrefab)
        {
            var exit = AssetDatabase.LoadAssetAtPath<GameObject>(
                ProjectBootstrapper.PanelFolder + "/Panel_ExitRoom.prefab");
            if (exit == null)
            {
                Debug.LogError("[牌桌] 未找到 Panel_ExitRoom.prefab，无法重建牌桌 UI");
                return;
            }

            var panels = new Dictionary<Type, GameObject>
            {
                { typeof(ExitRoomPanel), exit },
            };

            BuildTableUIPrefab(panels, cardPrefab, seatPrefab);
        }

        private static GameObject InstantiateSeat(GameObject seatPrefab, Transform parent, string name,
            Vector2 anchor, Vector2 pivot, Vector2 position)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(seatPrefab, parent);
            instance.name = name;
            var rect = (RectTransform)instance.transform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            return instance;
        }

        private static RectTransform CreatePlayArea(Transform parent, string name,
            Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var area = UIKit.Create(name, parent);
            var rect = (RectTransform)area.transform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            // 给牌河加一层极淡的背景，方便调试时看清范围（raycastTarget=false 不挡交互）
            var bg = UIKit.AddImage(rect, "_imgPlayAreaBg", new Color(1f, 1f, 1f, 0.04f));
            UIKit.Stretch(bg.rectTransform);
            bg.raycastTarget = false;
            return rect;
        }
    }
}
