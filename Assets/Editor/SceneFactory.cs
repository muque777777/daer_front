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
    /// 生成单场景 Main：场景里只有摄像机、EventSystem、Canvas、UIRoot（界面加载器）和 GameRoot。
    /// 登录 / 大厅 / 牌桌的 UI 全部是 Resources 预制件，运行时由 SceneFlow 在同一个场景内切换。
    /// </summary>
    public static class SceneFactory
    {
        private const string UIPrefabFolder = "Assets/Prefabs/UI";
        private const string LoginUIPath = "UI/Panel_Login";
        public const string MainScenePath = "Assets/Scenes/Main.unity";

        /// <summary>生成单场景 Main（场景内不含具体界面，运行时加载 UI/Panel_Login）。</summary>
        public static void BuildMain(string sceneFolder)
        {
            UIKit.EnsureFolder(sceneFolder + "/dummy");
            BuildMainScene(sceneFolder + "/Main.unity");
        }

        /// <summary>把旧的 Login/Lobby/GameWindows 三个场景合并为一个 Main 场景，并更新 Build Settings。</summary>
        [MenuItem("长牌/工具/合并为单场景 Main", false, 49)]
        public static void MergeToSingleScene()
        {
            EditorSceneManager.SaveOpenScenes();
            BuildMainScene(MainScenePath);

            foreach (var old in new[]
                     {
                         "Assets/Scenes/Login.unity",
                         "Assets/Scenes/Lobby.unity",
                         "Assets/Scenes/GameWindows.unity",
                     })
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(old) != null)
                    AssetDatabase.DeleteAsset(old);
            }

            // 只保留 Main 场景，其他非场景条目（如 Build Profile）原样保留
            var list = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainScenePath, true),
            };
            foreach (var entry in EditorBuildSettings.scenes)
            {
                if (!entry.path.EndsWith(".unity"))
                    list.Add(entry);
            }
            EditorBuildSettings.scenes = list.ToArray();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[生成器] 已合并为单场景：" + MainScenePath);
        }

        private static void BuildMainScene(string path)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera(UIKit.BgDark);
            CreateEventSystem();

            var canvas = CreateCanvas();
            // 场景只保留界面加载器；登录界面运行时加载，之后由 SceneFlow 切换大厅/牌桌
            CreateUIRoot(canvas, LoginUIPath);

            CreateGameRoot();
            EditorSceneManager.SaveScene(scene, path);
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

        /// <summary>创建场景加载器节点：UIRoot + UISceneBootstrap，并接入界面预制件引用。</summary>
        private static void CreateUIRoot(Canvas canvas, string uiPrefabPath)
        {
            var uiRoot = UIKit.Create("UIRoot", canvas.transform);
            UIKit.Stretch(uiRoot);
            var bootstrap = uiRoot.gameObject.AddComponent<UISceneBootstrap>();
            UIKit.SetString(bootstrap, "uiPrefabPath", uiPrefabPath);

            var prefabs = new List<UnityEngine.Object>
            {
                AssetDatabase.LoadAssetAtPath<GameObject>(UIPrefabFolder + "/Panel_Login.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>(UIPrefabFolder + "/Panel_Lobby.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>(UIPrefabFolder + "/Panel_Table.prefab"),
            };

            if (prefabs.Exists(prefab => prefab == null))
                Debug.LogWarning("[生成器] 界面预制件未齐全，UISceneBootstrap 未接线，请先生成登录/大厅/牌桌预制件。");
            else
                UIKit.SetRefArray(bootstrap, "uiPrefabs", prefabs.ToArray());
        }

        // ============================== 大厅 UI 预制件 ==============================

        /// <summary>把大厅 UI 全部搭在临时根节点下，保存到 Assets/Prefabs/UI。</summary>
        public static void BuildLobbyUIPrefab(Dictionary<Type, GameObject> panels)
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

            // ---- 四个主入口：创建房间 / 加入房间 / 比赛场 / 我的战绩 ----
            var createRoom = UIKit.AddButton(root, "_btnCreateRoom", "创建房间", UIKit.Gold, 46);
            UIKit.Place((RectTransform)createRoom.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-240f, -660f), new Vector2(440f, 170f));
            createRoom.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            var joinRoom = UIKit.AddButton(root, "_btnJoinRoom", "加入房间", UIKit.Green, 46);
            UIKit.Place((RectTransform)joinRoom.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(240f, -660f), new Vector2(440f, 170f));

            var match = UIKit.AddButton(root, "_btnMatch", "比赛场", UIKit.PanelBgLight, 42);
            UIKit.Place((RectTransform)match.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-240f, -860f), new Vector2(440f, 170f));

            var record = UIKit.AddButton(root, "_btnRecord", "我的战绩", UIKit.PanelBgLight, 42);
            UIKit.Place((RectTransform)record.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(240f, -860f), new Vector2(440f, 170f));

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
                panels[typeof(ShopPanel)].GetComponent<UIPanel>(),
                panels[typeof(BuyConfirmPanel)].GetComponent<UIPanel>(),
                panels[typeof(MailPanel)].GetComponent<UIPanel>(),
                panels[typeof(RankPanel)].GetComponent<UIPanel>(),
                panels[typeof(SettingsPanel)].GetComponent<UIPanel>(),
                panels[typeof(BagPanel)].GetComponent<UIPanel>(),
                panels[typeof(NoticePanel)].GetComponent<UIPanel>(),
                panels[typeof(JoinRoomPanel)].GetComponent<UIPanel>(),
                panels[typeof(CreateRoomPanel)].GetComponent<UIPanel>(),
            });

            // ---- 大厅控制器（挂在预制件根节点） ----
            // 控件引用由 PanelScriptGenerator 生成到 LobbyController 的「自动生成」区域，
            // 这里只保留非生成字段（UIManager、跑马灯）的序列化接线。
            var controller = root.gameObject.AddComponent<LobbyController>();
            UIKit.SetRef(controller, "uiManager", uiManager);
            UIKit.SetRef(controller, "marquee", marquee);

            UIKit.SavePrefab(root.gameObject, UIPrefabFolder + "/Panel_Lobby.prefab");
        }

        // ============================== 牌桌 UI 预制件 ==============================

        /// <summary>把牌桌 UI 全部搭在临时根节点下，保存到 Assets/Prefabs/UI。</summary>
        public static void BuildTableUIPrefab(Dictionary<Type, GameObject> panels,
            GameObject cardPrefab, GameObject seatPrefab)
        {
            var root = UIKit.Create("Panel_Table", null);
            UIKit.Stretch(root);

            var background = UIKit.AddImage(root, "_imgBackground", new Color32(0x0A, 0x2F, 0x24, 0xFF));
            UIKit.Stretch((RectTransform)background.transform);

            var glow = UIKit.AddImage(root, "_imgGlow", new Color32(0x11, 0x46, 0x38, 0xFF));
            UIKit.Place((RectTransform)glow.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -20f), new Vector2(1040f, 1400f));

            var tableFelt = UIKit.AddImage(root, "_imgTableFelt", new Color32(0x0D, 0x3B, 0x2E, 0xFF));
            UIKit.Place((RectTransform)tableFelt.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -30f), new Vector2(1000f, 1320f));

            var tableInner = UIKit.AddImage(tableFelt.transform, "_imgTableInner", new Color32(0x0F, 0x42, 0x34, 0xFF));
            UIKit.Place((RectTransform)tableInner.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(930f, 1240f));

            // ---- 顶部房间条 ----
            var roomBar = UIKit.AddImage(root, "_imgRoomBar", UIKit.PanelBg);
            var roomBarRect = (RectTransform)roomBar.transform;
            roomBarRect.anchorMin = new Vector2(0f, 1f);
            roomBarRect.anchorMax = new Vector2(1f, 1f);
            roomBarRect.pivot = new Vector2(0.5f, 1f);
            roomBarRect.anchoredPosition = Vector2.zero;
            roomBarRect.sizeDelta = new Vector2(0f, 104f);

            var roomInfo = UIKit.AddText(roomBar.transform, "_txtRoomInfo", "房间 000000 · 底分 0 · 第 1/1 局",
                26, UIKit.White, TextAnchor.MiddleLeft);
            UIKit.Place(roomInfo.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -14f), new Vector2(660f, 48f));

            var pot = UIKit.AddText(roomBar.transform, "_txtPot", "余牌 --", 22, UIKit.Gray, TextAnchor.MiddleLeft);
            UIKit.Place(pot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -60f), new Vector2(400f, 34f));

            var rules = UIKit.AddButton(roomBar.transform, "_btnRules", "规则", UIKit.PanelBgLight, 26);
            UIKit.Place((RectTransform)rules.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-152f, -20f), new Vector2(112f, 64f));

            var exit = UIKit.AddButton(roomBar.transform, "_btnExit", "离开", UIKit.Red, 26);
            UIKit.Place((RectTransform)exit.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -20f), new Vector2(112f, 64f));

            // ---- 两个对手座位 ----
            var seat0 = InstantiateSeat(seatPrefab, root, "_trSeat0",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 720f));
            var seat1 = InstantiateSeat(seatPrefab, root, "_trSeat1",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -122f));
            var seat2 = InstantiateSeat(seatPrefab, root, "_trSeat2",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -122f));
            seat0.SetActive(false);
            foreach (var seat in new[] { seat1, seat2 })
            {
                var rect = (RectTransform)seat.transform;
                rect.sizeDelta = new Vector2(400f, 150f);
            }

            var meld0 = CreatePlayArea(root, "_trMeld0",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 448f), new Vector2(700f, 84f));
            var meld1 = CreatePlayArea(root, "_trMeld1",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -280f), new Vector2(380f, 84f));
            var meld2 = CreatePlayArea(root, "_trMeld2",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -280f), new Vector2(380f, 84f));

            // ---- 三家的牌河 ----
            var playArea0 = CreatePlayArea(root, "_trPlayArea0",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 540f), new Vector2(720f, 94f));
            var playArea1 = CreatePlayArea(root, "_trPlayArea1",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -380f), new Vector2(380f, 130f));
            var playArea2 = CreatePlayArea(root, "_trPlayArea2",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-40f, -380f), new Vector2(380f, 130f));

            // ---- 中间牌局信息 ----
            // 倒计时放在牌桌上方中央，给下方牌河/最后出牌/操作按钮留出空白区
            var countdown = UIKit.AddText(root, "_txtCountdown", "20", 64, UIKit.Gold);
            UIKit.Place(countdown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 560f), new Vector2(240f, 100f));

            var state = UIKit.AddText(root, "_txtState", "等待开局...", 30, UIKit.Green);
            UIKit.Place(state.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 190f), new Vector2(760f, 50f));

            var lastDiscardLabel = UIKit.AddText(root, "_txtLastDiscard", string.Empty, 22,
                UIKit.Gray);
            UIKit.Place(lastDiscardLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 130f), new Vector2(600f, 32f));

            var lastDiscard = UIKit.Create("_trLastDiscard", root);
            lastDiscard.anchorMin = new Vector2(0.5f, 0.5f);
            lastDiscard.anchorMax = new Vector2(0.5f, 0.5f);
            lastDiscard.pivot = new Vector2(0.5f, 0.5f);
            lastDiscard.anchoredPosition = new Vector2(0f, 55f);
            lastDiscard.sizeDelta = new Vector2(760f, 140f);

            var exposed = UIKit.AddText(root, "_txtExposed", "翻墙  —", 24, UIKit.Gold);
            UIKit.Place(exposed.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-250f, -30f), new Vector2(320f, 44f));

            var circle = UIKit.AddText(root, "_txtCircle", "圈牌  —", 24, UIKit.Gold);
            UIKit.Place(circle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(250f, -30f), new Vector2(320f, 44f));

            // 牌堆：发牌动画起点
            var deckRoot = UIKit.Create("_trDeckRoot", root);
            deckRoot.anchorMin = new Vector2(0.5f, 0.5f);
            deckRoot.anchorMax = new Vector2(0.5f, 0.5f);
            deckRoot.pivot = new Vector2(0.5f, 0.5f);
            deckRoot.anchoredPosition = new Vector2(0f, 390f);
            deckRoot.sizeDelta = new Vector2(120f, 170f);

            var deckBack = UIKit.AddImage(deckRoot, "_imgDeck", Color.white);
            deckBack.sprite = CardArtFactory.LoadBack();
            deckBack.type = Image.Type.Simple;
            deckBack.raycastTarget = false;
            UIKit.Place(deckBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(104f, 156f));

            // 出牌线：拖到此处松手出牌
            var playZone = UIKit.Create("_trPlayLine", root);
            playZone.anchorMin = new Vector2(0.5f, 0f);
            playZone.anchorMax = new Vector2(0.5f, 0f);
            playZone.pivot = new Vector2(0.5f, 0f);
            playZone.anchoredPosition = new Vector2(0f, 344f);
            playZone.sizeDelta = new Vector2(1000f, 14f);

            var playHint = UIKit.Create("_trPlayHint", playZone);
            UIKit.Stretch(playHint);
            var hintBg = UIKit.AddImage(playHint, "_imgPlayZone", new Color(0.91f, 0.78f, 0.45f, 0.16f));
            UIKit.Stretch(hintBg.rectTransform);
            hintBg.raycastTarget = false;
            var hintText = UIKit.AddText(playHint, "_txtPlayHint", "拖动到此处出牌", 24,
                new Color(1f, 0.94f, 0.8f, 0.8f));
            UIKit.Place(hintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 6f), new Vector2(500f, 40f));
            playHint.gameObject.SetActive(false);

            // ---- 底部自己的信息条 ----
            var myName = UIKit.AddText(root, "_txtMyName", "游客", 28, UIKit.White, TextAnchor.MiddleLeft);
            UIKit.Place(myName.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(28f, 298f), new Vector2(380f, 44f));

            var myHandCount = UIKit.AddText(root, "_txtMyHandCount", "手牌 0 张", 26, UIKit.Gray);
            UIKit.Place(myHandCount.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 298f), new Vector2(300f, 44f));

            var myScore = UIKit.AddText(root, "_txtMyScore", "累计 0", 28, UIKit.Gold, TextAnchor.MiddleRight);
            UIKit.Place(myScore.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-28f, 298f), new Vector2(380f, 44f));

            // ---- 手牌区域 ----
            var handRoot = UIKit.Create("_trHandRoot", root);
            handRoot.anchorMin = new Vector2(0.5f, 0f);
            handRoot.anchorMax = new Vector2(0.5f, 0f);
            handRoot.pivot = new Vector2(0.5f, 0f);
            handRoot.anchoredPosition = new Vector2(0f, 8f);
            handRoot.sizeDelta = new Vector2(1040f, 288f);

            var handView = handRoot.gameObject.AddComponent<HandView>();
            UIKit.SetRef(handView, "handRoot", handRoot);
            UIKit.SetRef(handView, "cardPrefab", cardPrefab.GetComponent<CardView>());
            UIKit.SetRef(handView, "playLine", playZone);
            UIKit.SetRef(handView, "deckAnchor", deckRoot);
            UIKit.SetRef(handView, "playHint", playHint.gameObject);

            // ---- 底部操作按钮（一行五个） ----
            var sort = UIKit.AddButton(root, "_btnSort", "理 牌", new Color32(0x2F, 0x8F, 0x6E, 0xFF), 28);
            UIKit.Place((RectTransform)sort.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-384f, 360f), new Vector2(176f, 76f));

            var play = UIKit.AddButton(root, "_btnPlay", "出 牌", UIKit.Gold, 30);
            UIKit.Place((RectTransform)play.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-192f, 360f), new Vector2(176f, 76f));
            play.GetComponentInChildren<Text>().color = new Color32(0x3A, 0x2A, 0x10, 0xFF);

            var pass = UIKit.AddButton(root, "_btnPass", "过", UIKit.Green, 30);
            UIKit.Place((RectTransform)pass.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 360f), new Vector2(176f, 76f));

            var hint = UIKit.AddButton(root, "_btnHint", "提示", UIKit.Blue, 28);
            UIKit.Place((RectTransform)hint.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(192f, 360f), new Vector2(176f, 76f));

            var distance = UIKit.AddButton(root, "_btnDistance", "距 离", new Color32(0x8C, 0x6F, 0xDE, 0xFF), 28);
            UIKit.Place((RectTransform)distance.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(384f, 360f), new Vector2(176f, 76f));

            // UIManager（牌桌：退出确认 + 玩家距离）
            var uiRoot = UIKit.Create("UI", root);
            UIKit.Stretch(uiRoot);
            var panelRoot = UIKit.Create("PanelRoot", uiRoot);
            UIKit.Stretch(panelRoot);
            var uiManager = uiRoot.gameObject.AddComponent<UIManager>();
            UIKit.SetRef(uiManager, "panelRoot", panelRoot);
            var tablePanels = new List<UnityEngine.Object>
            {
                panels[typeof(ExitRoomPanel)].GetComponent<UIPanel>(),
                panels[typeof(PlayerDistancePanel)].GetComponent<UIPanel>(),
                panels[typeof(RulesPanel)].GetComponent<UIPanel>(),
            };
            foreach (var type in new[] { typeof(LocationConfirmPanel), typeof(DissolveVotePanel), typeof(VoicePanel) })
            {
                if (panels.TryGetValue(type, out var panelPrefab) && panelPrefab != null)
                    tablePanels.Add(panelPrefab.GetComponent<UIPanel>());
            }
            UIKit.SetRefArray(uiManager, "panelPrefabs", tablePanels.ToArray());

            // ---- 牌桌控制器（挂在预制件根节点） ----
            var controller = root.gameObject.AddComponent<TableController>();
            UIKit.SetRef(controller, "uiManager", uiManager);
            UIKit.SetRefArray(controller, "seatViews", new UnityEngine.Object[]
            {
                seat0.GetComponent<SeatView>(),
                seat1.GetComponent<SeatView>(),
                seat2.GetComponent<SeatView>(),
            });
            UIKit.SetRef(controller, "handView", handView);
            UIKit.SetRef(controller, "sortButton", sort);
            UIKit.SetRef(controller, "playButton", play);
            UIKit.SetRef(controller, "passButton", pass);
            UIKit.SetRef(controller, "hintButton", hint);
            UIKit.SetRef(controller, "distanceButton", distance);
            UIKit.SetRef(controller, "exitButton", exit);
            UIKit.SetRef(controller, "rulesButton", rules);
            UIKit.SetRef(controller, "roomInfoText", roomInfo);
            UIKit.SetRef(controller, "potText", pot);
            UIKit.SetRef(controller, "countdownText", countdown);
            UIKit.SetRef(controller, "stateText", state);
            UIKit.SetRef(controller, "myNameText", myName);
            UIKit.SetRef(controller, "myScoreText", myScore);
            UIKit.SetRef(controller, "myHandCountText", myHandCount);
            UIKit.SetRef(controller, "exposedText", exposed);
            UIKit.SetRef(controller, "circleText", circle);
            UIKit.SetRef(controller, "lastDiscardText", lastDiscardLabel);
            UIKit.SetRef(controller, "lastDiscardRoot", lastDiscard);
            UIKit.SetRefArray(controller, "meldRoots", new UnityEngine.Object[]
            {
                meld0,
                meld1,
                meld2,
            });
            UIKit.SetRefArray(controller, "playAreaRoots", new UnityEngine.Object[]
            {
                playArea0,
                playArea1,
                playArea2,
            });
            UIKit.SetRef(controller, "cardPrefab", cardPrefab.GetComponent<CardView>());

            UIKit.SavePrefab(root.gameObject, UIPrefabFolder + "/Panel_Table.prefab");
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

            string distancePath = ProjectBootstrapper.PanelFolder + "/Panel_Distance.prefab";
            var distance = AssetDatabase.LoadAssetAtPath<GameObject>(distancePath);
            if (distance == null)
            {
                Debug.Log("[牌桌] 未找到 Panel_Distance.prefab，先生成距离弹窗");
                distance = PanelFactory.BuildDistance(distancePath);
                // 域重载期间刚保存的预制件可能尚未进入 AssetDatabase，重新加载一次确保引用有效。
                if (distance == null) distance = AssetDatabase.LoadAssetAtPath<GameObject>(distancePath);
                if (distance == null)
                {
                    Debug.LogError("[牌桌] 生成 Panel_Distance.prefab 失败");
                    return;
                }
            }

            var panels = new Dictionary<Type, GameObject>
            {
                { typeof(ExitRoomPanel), exit },
                { typeof(PlayerDistancePanel), distance },
            };

            string rulesPath = ProjectBootstrapper.PanelFolder + "/Panel_Rules.prefab";
            var rules = AssetDatabase.LoadAssetAtPath<GameObject>(rulesPath);
            if (rules == null)
            {
                rules = PanelFactory.BuildRules(rulesPath);
                if (rules == null) rules = AssetDatabase.LoadAssetAtPath<GameObject>(rulesPath);
            }
            if (rules != null) panels[typeof(RulesPanel)] = rules;

            string locationPath = ProjectBootstrapper.PanelFolder + "/Panel_LocationConfirm.prefab";
            var location = AssetDatabase.LoadAssetAtPath<GameObject>(locationPath);
            if (location == null)
            {
                location = PanelFactory.BuildLocationConfirm(locationPath);
                if (location == null) location = AssetDatabase.LoadAssetAtPath<GameObject>(locationPath);
            }
            if (location != null) panels[typeof(LocationConfirmPanel)] = location;

            string dissolvePath = ProjectBootstrapper.PanelFolder + "/Panel_DissolveVote.prefab";
            var dissolve = AssetDatabase.LoadAssetAtPath<GameObject>(dissolvePath);
            if (dissolve != null) panels[typeof(DissolveVotePanel)] = dissolve;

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
