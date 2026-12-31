using System;
using System.Collections.Generic;
using System.IO;
using ChangPai.Game;
using ChangPai.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 按 Resources/Game/Popups 下的效果图与资源拼装侧边栏对应的弹窗预制件：
    /// 设置、联系客服、温馨提示（复用退出确认）、近期战绩、更换牌面；
    /// 同时给牌桌预制件补上侧边栏「战绩」按钮并登记新面板。
    /// </summary>
    public static class SidebarPopupBuilder
    {
        /// <summary>效果图（1125x2436）像素到 1080x1920 画布的换算比例。</summary>
        private const float S = 1.1496f;
        private const string ArtRoot = "Assets/Resources/Game/";
        private const string UiPrefabRoot = "Assets/Prefabs/UI/";
        private const string MarkerPath = "Temp/sidebar_popups_pending.marker";

        private static readonly Color LabelOrange = new Color32(0x8B, 0x3A, 0x0E, 0xFF);
        private static readonly Color TextBrown = new Color32(0x7A, 0x2E, 0x12, 0xFF);
        private static readonly Color GreenButtonText = new Color32(0x14, 0x5B, 0x3A, 0xFF);
        private static readonly Color YellowButtonText = new Color32(0x7A, 0x2E, 0x12, 0xFF);
        private static readonly Color PhoneTeal = new Color32(0x2D, 0x89, 0x7F, 0xFF);
        private static readonly Color NeutralColor = new Color32(0x2A, 0x7A, 0x62, 0xFF);

        private sealed class PopupScaffold
        {
            public RectTransform Root;
            public RectTransform Panel;
            public RectTransform Content;
        }

        [MenuItem("长牌/工具/生成侧边栏弹窗预制件", false, 52)]
        public static void BuildAll()
        {
            BuildSettings();
            BuildContactSupport();
            BuildExitRoom();
            BuildRecentHistory();
            BuildChangeFace();
            PatchTableSidebar();
            RegisterPanels();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[侧边栏弹窗] 预制件生成与面板登记完成");
        }

        [InitializeOnLoadMethod]
        private static void BuildOnLoadIfPending()
        {
            if (!File.Exists(MarkerPath)) return;
            EditorApplication.delayCall += TryRunPending;
        }

        private static void TryRunPending()
        {
            if (!File.Exists(MarkerPath)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.delayCall += TryRunPending;
                return;
            }
            try
            {
                File.Delete(MarkerPath);
                BuildAll();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        // ============================== 弹窗构建 ==============================

        private static void BuildSettings()
        {
            const float fw = 1018f;
            const float fh = 694f;
            var sc = CreatePopup("Panel_Settings", "Popups/SettingsFrame", fw, fh,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, V(1218f - 1125f)));

            AddTextC(sc.Content, "Title", "设置", 54f, Color.white, P(509f, 84f, fw, fh), new Vector2(V(600f), V(100f)), TextAnchor.MiddleCenter, true);

            AddTextC(sc.Content, "_txtSoundLabel", "音效", 44f, LabelOrange, P(133f, 236f, fw, fh), new Vector2(V(120f), V(60f)), TextAnchor.MiddleCenter, true);
            AddTextC(sc.Content, "_txtMusicLabel", "音乐", 44f, LabelOrange, P(133f, 350f, fw, fh), new Vector2(V(120f), V(60f)), TextAnchor.MiddleCenter, true);
            AddTextC(sc.Content, "_txtGenderLabel", "性别", 44f, LabelOrange, P(133f, 466f, fw, fh), new Vector2(V(120f), V(60f)), TextAnchor.MiddleCenter, true);

            AddSlider(sc.Content, "_soundSlider", P(573f, 234f, fw, fh));
            AddSlider(sc.Content, "_musicSlider", P(573f, 350f, fw, fh));

            BuildGenderToggle(sc.Content, P(268f, 465f, fw, fh));

            AddSpriteButton(sc.Content, "_btnLeave", "离开房间", "Popups/ButtonGreenLeave", P(305f, 595.5f, fw, fh), GreenButtonText);
            AddSpriteButton(sc.Content, "_btnRules", "查看规则", "Popups/ButtonYellowRules", P(709f, 595.5f, fw, fh), YellowButtonText);

            sc.Root.gameObject.AddComponent<SettingsPanel>();
            UIKit.SavePrefab(sc.Root.gameObject, UiPrefabRoot + "Panel_Settings.prefab");
        }

        private static void BuildContactSupport()
        {
            const float fw = 1018f;
            const float fh = 694f;
            var sc = CreatePopup("Panel_ContactSupport", "Popups/ContactSupportFrame", fw, fh,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, V(1218f - 1125f)));

            AddTextC(sc.Content, "Title", "联系客服", 54f, Color.white, P(509f, 84f, fw, fh), new Vector2(V(600f), V(100f)), TextAnchor.MiddleCenter, true);

            var icon = AddImageC(sc.Content, "PhoneIcon", "Popups/SupportPhoneIcon", P(507.5f, 263.5f, fw, fh), new Vector2(V(91f), V(91f)), true);
            icon.raycastTarget = false;

            AddTextC(sc.Content, "PhoneNumber", ContactSupportPanel.PhoneNumber, 70f, PhoneTeal,
                P(506.5f, 387.5f, fw, fh), new Vector2(V(720f), V(120f)), TextAnchor.MiddleCenter, true);

            AddSpriteButton(sc.Content, "_btnConsult", "咨询客服", "Popups/ButtonGreenVip", P(305f, 595.5f, fw, fh), GreenButtonText);
            AddSpriteButton(sc.Content, "_btnCall", "拨打电话", "Popups/ButtonYellowRules", P(709f, 595.5f, fw, fh), YellowButtonText);

            sc.Root.gameObject.AddComponent<ContactSupportPanel>();
            UIKit.SavePrefab(sc.Root.gameObject, UiPrefabRoot + "Panel_ContactSupport.prefab");
        }

        /// <summary>温馨提示弹窗：复用退出/解散确认面板 Panel_ExitRoom 的层级路径。</summary>
        private static void BuildExitRoom()
        {
            const float fw = 926f;
            const float fh = 657f;
            var sc = CreatePopup("Panel_ExitRoom", "Popups/WarmTipFrame", fw, fh,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, V(1218f - 934.5f)));

            var titleBar = UIKit.Create("TitleBar", sc.Panel);
            UIKit.Stretch(titleBar);
            AddTextC(titleBar, "Title", "温馨提示", 44f, Color.white, P(463f, 58f, fw, fh), new Vector2(V(700f), V(90f)), TextAnchor.MiddleCenter, true);

            var content = UIKit.Create("Content", sc.Panel);
            UIKit.Stretch(content);

            AddTextC(content, "_txtTip", "需要授权才能使用语音功能", 36f, LabelOrange,
                P(463f, 237f, fw, fh), new Vector2(V(800f), V(260f)), TextAnchor.MiddleCenter, true);

            AddSpriteButton(content, "_btnCancel", "取消", "Popups/ButtonGreenCancel", P(262f, 502.5f, fw, fh), GreenButtonText);
            AddSpriteButton(content, "_btnConfirm", "确定", "Popups/ButtonYellowOk", P(666f, 502.5f, fw, fh), YellowButtonText);

            sc.Root.gameObject.AddComponent<ExitRoomPanel>();
            UIKit.SavePrefab(sc.Root.gameObject, UiPrefabRoot + "Panel_ExitRoom.prefab");
        }

        private static void BuildRecentHistory()
        {
            const float fw = 646f;
            const float fh = 1050f;
            // 按效果图贴屏幕左侧、垂直居中展示。
            var sc = CreatePopup("Panel_RecentHistory", "Popups/RecentHistoryFrame", fw, fh,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, V(1218f - 1222.5f)));

            var bg = AddImageC(sc.Content, "ContentBox", "Popups/RecentHistoryContentFrame", P(323f, 684.5f, fw, fh), new Vector2(V(590f), V(711f)), false);
            bg.raycastTarget = false;

            var topBar = AddImageC(sc.Content, "TitleBarTop", "Popups/RecentHistoryTitleBar", P(323f, 59.5f, fw, fh), new Vector2(V(590f), V(51f)), false);
            topBar.raycastTarget = false;
            AddTextC(sc.Content, "TitleTopText", "近期战绩", 36f, TextBrown, P(323f, 59.5f, fw, fh), new Vector2(V(560f), V(50f)), TextAnchor.MiddleCenter, true);

            var todayBar = AddImageC(sc.Content, "TitleBarToday", "Popups/RecentHistoryTitleBar", P(323f, 345.5f, fw, fh), new Vector2(V(590f), V(51f)), false);
            todayBar.raycastTarget = false;
            AddTextC(sc.Content, "TitleTodayText", "今日战绩", 36f, TextBrown, P(323f, 345.5f, fw, fh), new Vector2(V(560f), V(50f)), TextAnchor.MiddleCenter, true);

            var stats = UIKit.Create("Stats", sc.Content);
            UIKit.Stretch(stats);

            BuildStat(stats, "_statToday", 115.5f, "今日得分", false);
            BuildStat(stats, "_stat3", 323f, "3日得分", true);
            BuildStat(stats, "_stat7", 530.5f, "7日得分", true);

            AddTextC(sc.Content, "_txtHeaderMode", "玩法", 28f, LabelOrange, P(151f, 409f, fw, fh), new Vector2(V(180f), V(40f)), TextAnchor.MiddleCenter, true);
            AddTextC(sc.Content, "_txtHeaderTime", "时间", 28f, LabelOrange, P(323f, 409f, fw, fh), new Vector2(V(180f), V(40f)), TextAnchor.MiddleCenter, true);
            AddTextC(sc.Content, "_txtHeaderScore", "分数", 28f, LabelOrange, P(495f, 409f, fw, fh), new Vector2(V(180f), V(40f)), TextAnchor.MiddleCenter, true);

            // 今日战绩列表（可视区域内可滚动）
            var scrollImg = UIKit.AddImage(sc.Content, "Scroll", new Color(1f, 1f, 1f, 0f));
            scrollImg.raycastTarget = true;
            var scrollRect = (RectTransform)scrollImg.transform;
            UIKit.Place(scrollRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                P(323f, 647.5f, fw, fh), new Vector2(V(570f), V(435f)));
            var scroll = scrollImg.gameObject.AddComponent<ScrollRect>();

            var viewport = UIKit.Create("Viewport", scrollRect);
            UIKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            var listContent = UIKit.Create("Content", viewport);
            listContent.anchorMin = new Vector2(0f, 1f);
            listContent.anchorMax = new Vector2(1f, 1f);
            listContent.pivot = new Vector2(0.5f, 1f);
            listContent.anchoredPosition = Vector2.zero;
            listContent.sizeDelta = Vector2.zero;

            scroll.viewport = viewport;
            scroll.content = listContent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 20f;

            AddTextC(sc.Content, "_txtFeedback", "今日暂无战绩", 28f, TextBrown, P(323f, 647.5f, fw, fh), new Vector2(V(500f), V(60f)), TextAnchor.MiddleCenter, true);

            AddTextC(sc.Content, "_txtVipTip", "开通VIP卡查看对局数据及战绩统计", 28f, LabelOrange,
                P(323f, 890f, fw, fh), new Vector2(V(580f), V(44f)), TextAnchor.MiddleCenter, true);

            AddSpriteButton(sc.Content, "_btnVip", "开通VIP", "Popups/ButtonGreenVip", P(167f, 971.5f, fw, fh), GreenButtonText);
            AddSpriteButton(sc.Content, "_btnStats", "战绩统计", "Popups/ButtonYellowStats", P(476f, 971.5f, fw, fh), YellowButtonText);

            // 行模板
            var template = UIKit.Create("RecentRow", sc.Root);
            template.anchorMin = new Vector2(0f, 1f);
            template.anchorMax = new Vector2(1f, 1f);
            template.pivot = new Vector2(0.5f, 0.5f);
            template.sizeDelta = new Vector2(0f, 40f);
            AddAnchoredText(template, "_txtMode", "兴文大贰", 28f, TextBrown, new Vector2(0.2f, 0.5f), new Vector2(V(180f), 40f), TextAnchor.MiddleCenter);
            AddAnchoredText(template, "_txtTime", "12:25:30", 28f, TextBrown, new Vector2(0.5f, 0.5f), new Vector2(V(180f), 40f), TextAnchor.MiddleCenter);
            AddAnchoredText(template, "_txtScore", "+120", 28f, NeutralColor, new Vector2(0.82f, 0.5f), new Vector2(V(140f), 40f), TextAnchor.MiddleCenter);
            template.SetSiblingIndex(0);
            template.gameObject.SetActive(false);
            // 把 Templates 容器放到根节点最后，避免影响界面层叠顺序。
            var templates = UIKit.Create("Templates", sc.Root);
            templates.SetAsLastSibling();
            template.SetParent(templates, false);
            templates.gameObject.SetActive(false);

            sc.Root.gameObject.AddComponent<RecentHistoryPanel>();
            UIKit.SavePrefab(sc.Root.gameObject, UiPrefabRoot + "Panel_RecentHistory.prefab");
        }

        private static void BuildStat(Transform stats, string name, float localCenterX, string label, bool locked)
        {
            var stat = UIKit.Create(name, stats);
            UIKit.Stretch(stat);

            var circle = AddImageC(stat, "Circle", "Popups/StatCircle", P(localCenterX, 185f, 646f, 1050f), new Vector2(V(150f), V(150f)), false);
            circle.raycastTarget = false;

            if (locked)
            {
                var unknown = UIKit.AddImage(circle.transform, "Unknown", Color.white);
                unknown.sprite = Sprite("Popups/StatUnknown");
                unknown.preserveAspect = true;
                unknown.raycastTarget = false;
                UIKit.Place((RectTransform)unknown.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(V(34f), V(57f)));
            }
            else
            {
                var value = UIKit.AddText(circle.transform, "_txtValue", "0", 42, NeutralColor, TextAnchor.MiddleCenter);
                value.fontStyle = FontStyle.Bold;
                UIKit.Stretch(value.rectTransform);
            }

            var pill = AddImageC(stat, "Pill", "Popups/StatLabelPill", P(localCenterX, 268f, 646f, 1050f), new Vector2(V(150f), V(40f)), false);
            pill.raycastTarget = false;
            var pillText = UIKit.AddText(pill.transform, "Label", label, 24, TextBrown, TextAnchor.MiddleCenter);
            pillText.fontStyle = FontStyle.Bold;
            UIKit.Stretch(pillText.rectTransform);
        }

        private static void BuildChangeFace()
        {
            const float fw = 810f;
            const float fh = 1060f;
            var sc = CreatePopup("Panel_ChangeFace", "Popups/ChangeFaceFrame", fw, fh,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero);

            AddTextC(sc.Content, "Title", "更换牌面", 40f, TextBrown, P(405f, 66f, fw, fh), new Vector2(V(420f), V(70f)), TextAnchor.MiddleCenter, true);

            BuildFaceCard(sc.Content, "_cardDefault", "Popups/CardFaceDefault", "默认",
                P(165f, 220f, fw, fh), new Vector2(V(135f), V(135f)), V(14f),
                new Color32(0xFF, 0x6A, 0x00, 0xFF), true);
            BuildFaceCard(sc.Content, "_cardOneDuan", "Popups/CardFaceOneDuan", "壹段牌面",
                P(390f, 220f, fw, fh), new Vector2(V(61f), V(149f)), V(8f),
                new Color32(0xFF, 0xEA, 0x00, 0xFF), false);

            AddTextC(sc.Content, "_txtDescription", "当前选择【壹段牌面牌面】", 33f, TextBrown,
                P(405f, 782f, fw, fh), new Vector2(V(660f), V(60f)), TextAnchor.MiddleCenter, true);
            var empty = AddTextC(sc.Content, "_txtEmpty", string.Empty, 32f, TextBrown,
                P(405f, 782f, fw, fh), new Vector2(V(660f), V(60f)), TextAnchor.MiddleCenter, true);
            empty.gameObject.SetActive(false);

            AddSpriteButton(sc.Content, "_btnConfirm", "确定", "Popups/ButtonYellowChangeFaceOk", P(405f, 886.5f, fw, fh), YellowButtonText);

            var tabs = UIKit.Create("_tabs", sc.Content);
            UIKit.Stretch(tabs);

            var tabBg = UIKit.AddImage(tabs, "_imgTabBg", Color.white);
            tabBg.sprite = Sprite("Popups/TabSelectedFrame");
            tabBg.raycastTarget = false;
            UIKit.Place((RectTransform)tabBg.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-15f, -409f), new Vector2(V(196f), V(66f)));

            AddTabButton(tabs, "_btnTabTable", "牌桌", new Vector2(-195f, -409f), TextBrown);
            AddTabButton(tabs, "_btnTabFace", "牌面", new Vector2(-15f, -409f), Color.white);
            AddTabButton(tabs, "_btnTabAvatar", "头像框", new Vector2(165f, -409f), TextBrown);

            sc.Root.gameObject.AddComponent<ChangeFacePanel>();
            UIKit.SavePrefab(sc.Root.gameObject, UiPrefabRoot + "Panel_ChangeFace.prefab");
        }

        private static void BuildFaceCard(Transform parent, string name, string previewSprite, string label,
            Vector2 pos, Vector2 previewSize, float previewY, Color borderColor, bool ribbonActive)
        {
            var border = UIKit.AddImage(parent, name, borderColor);
            border.raycastTarget = true;
            var rect = (RectTransform)border.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(V(190f), V(184f)));

            var button = border.gameObject.AddComponent<Button>();
            button.targetGraphic = border;
            var colors = button.colors;
            colors.pressedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            button.colors = colors;

            var inner = UIKit.AddImage(rect, "Inner", new Color32(0xFB, 0xF1, 0xD8, 0xFF));
            inner.raycastTarget = false;
            UIKit.Stretch((RectTransform)inner.transform, 5f, 5f, 5f, 5f);

            var preview = UIKit.AddImage(rect, "Preview", Color.white);
            preview.sprite = Sprite(previewSprite);
            preview.preserveAspect = true;
            preview.raycastTarget = false;
            UIKit.Place((RectTransform)preview.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, previewY), previewSize);

            var nameText = UIKit.AddText(rect, "Name", label, 30, TextBrown, TextAnchor.MiddleCenter);
            nameText.fontStyle = FontStyle.Bold;
            UIKit.Place(nameText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, V(-63.5f)), new Vector2(V(180f), V(40f)));

            var ribbon = UIKit.AddImage(rect, "Ribbon", Color.white);
            ribbon.sprite = Sprite("Popups/BadgeInUse");
            ribbon.preserveAspect = true;
            ribbon.raycastTarget = false;
            UIKit.Place((RectTransform)ribbon.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(V(-74.5f), V(83.5f)), new Vector2(V(81f), V(81f)));
            ribbon.gameObject.SetActive(ribbonActive);
        }

        private static void AddTabButton(Transform parent, string name, string label, Vector2 pos, Color color)
        {
            var img = UIKit.AddImage(parent, name, new Color(1f, 1f, 1f, 0f));
            img.raycastTarget = true;
            var rect = (RectTransform)img.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(V(160f), V(70f)));

            var button = img.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = button.colors;
            colors.pressedColor = new Color(1f, 1f, 1f, 0.15f);
            button.colors = colors;

            var text = UIKit.AddText(img.transform, "Label", label, 40, color, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold;
            UIKit.Stretch(text.rectTransform);
        }

        // ============================== 侧边栏与面板登记 ==============================

        private static void PatchTableSidebar()
        {
            var path = UiPrefabRoot + "Panel_Table.prefab";
            if (!File.Exists(path)) return;

            var root = PrefabUtility.LoadPrefabContents(path);
            var sidebar = root.transform.Find("_trSidebar");
            if (sidebar != null)
            {
                var rules = sidebar.Find("_btnRules") as RectTransform;
                var settings = sidebar.Find("_btnSettings") as RectTransform;
                var support = sidebar.Find("_btnSupport") as RectTransform;
                var table = sidebar.Find("_btnTable") as RectTransform;
                var exit = sidebar.Find("_btnExit");
                var record = sidebar.Find("_btnRecord") as RectTransform;

                if (table != null && record == null)
                {
                    var clone = UnityEngine.Object.Instantiate(table.gameObject, sidebar);
                    clone.name = "_btnRecord";
                    record = (RectTransform)clone.transform;
                }

                if (table != null && record != null)
                {
                    record.SetSiblingIndex(table.GetSiblingIndex());
                    record.sizeDelta = table.sizeDelta;
                    var image = record.GetComponent<Image>();
                    if (image != null)
                    {
                        image.sprite = Sprite("Sidebar/RecordIcon");
                        image.color = Color.white;
                        image.type = Image.Type.Simple;
                        image.preserveAspect = true;
                    }
                }

                if (exit != null)
                {
                    var exitButton = exit.GetComponent<Button>();
                    var controller = root.GetComponent<TableController>();
                    if (controller != null && exitButton != null)
                    {
                        var so = new SerializedObject(controller);
                        var prop = so.FindProperty("exitButton");
                        if (prop != null && prop.objectReferenceValue == exitButton)
                        {
                            prop.objectReferenceValue = null;
                            so.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }
                    UnityEngine.Object.DestroyImmediate(exit.gameObject);
                }

                SetAnchoredY(rules, 344.1f);
                SetAnchoredY(settings, 179.6f);
                SetAnchoredY(support, 20.0f);
                SetAnchoredY(record, -147.0f);
                SetAnchoredY(table, -305.3f);
            }

            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log("[侧边栏弹窗] 已更新侧边栏：新增 _btnRecord（战绩），移除 _btnExit");
        }

        private static void SetAnchoredY(RectTransform rect, float y)
        {
            if (rect == null) return;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
        }

        private static void RegisterPanels()
        {
            var tablePanels = new[]
            {
                UiPrefabRoot + "Panel_Settings.prefab",
                UiPrefabRoot + "Panel_ContactSupport.prefab",
                UiPrefabRoot + "Panel_RecentHistory.prefab",
                UiPrefabRoot + "Panel_ChangeFace.prefab",
                UiPrefabRoot + "Panel_History.prefab",
                UiPrefabRoot + "Panel_Rules.prefab",
                UiPrefabRoot + "Panel_ExitRoom.prefab",
            };
            RegisterToUIManager(UiPrefabRoot + "Panel_Table.prefab", tablePanels);
            RegisterToUIManager(UiPrefabRoot + "Panel_Table_Landscape.prefab", tablePanels);
            RegisterToUIManager(UiPrefabRoot + "Panel_Lobby.prefab", new[]
            {
                UiPrefabRoot + "Panel_Settings.prefab",
                UiPrefabRoot + "Panel_Rules.prefab",
            });
        }

        private static void RegisterToUIManager(string prefabPath, string[] panelPaths)
        {
            if (!File.Exists(prefabPath)) return;

            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            var ui = root.GetComponentInChildren<UIManager>(true);
            if (ui == null)
            {
                PrefabUtility.UnloadPrefabContents(root);
                return;
            }

            var so = new SerializedObject(ui);
            var list = so.FindProperty("panelPrefabs");
            var keep = new List<UIPanel>();
            for (int i = 0; i < list.arraySize; i++)
            {
                var panel = list.GetArrayElementAtIndex(i).objectReferenceValue as UIPanel;
                if (panel == null) continue;
                bool duplicate = false;
                foreach (var existing in keep)
                {
                    if (existing.GetType() == panel.GetType()) { duplicate = true; break; }
                }
                if (!duplicate) keep.Add(panel);
            }

            foreach (var path in panelPaths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var panel = asset != null ? asset.GetComponent<UIPanel>() : null;
                if (panel == null)
                {
                    Debug.LogWarning("[侧边栏弹窗] 找不到面板预制件或缺少 UIPanel：" + path);
                    continue;
                }
                bool exists = false;
                foreach (var existing in keep)
                {
                    if (existing != null && existing.GetType() == panel.GetType()) { exists = true; break; }
                }
                if (!exists) keep.Add(panel);
            }

            list.arraySize = keep.Count;
            for (int i = 0; i < keep.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log("[侧边栏弹窗] 已登记面板到 " + prefabPath);
        }

        // ============================== 构建辅助 ==============================

        private static PopupScaffold CreatePopup(string name, string frameSprite, float frameW, float frameH,
            Vector2 anchor, Vector2 pivot, Vector2 pos)
        {
            var root = UIKit.Create(name, null);
            root.sizeDelta = new Vector2(1080f, 1920f);
            root.gameObject.AddComponent<CanvasGroup>();

            var mask = UIKit.AddImage(root, "Mask", new Color(0f, 0f, 0f, 0.68f));
            UIKit.Stretch((RectTransform)mask.transform);
            var maskButton = mask.gameObject.AddComponent<Button>();
            maskButton.targetGraphic = mask;
            maskButton.transition = Selectable.Transition.None;

            var panelImage = UIKit.AddImage(root, "Panel", Color.white);
            panelImage.sprite = Sprite(frameSprite);
            panelImage.raycastTarget = true;
            var panel = (RectTransform)panelImage.transform;
            panel.anchorMin = anchor;
            panel.anchorMax = anchor;
            panel.pivot = pivot;
            panel.anchoredPosition = pos;
            panel.sizeDelta = new Vector2(V(frameW), V(frameH));

            var content = UIKit.Create("Content", panel);
            UIKit.Stretch(content);
            return new PopupScaffold { Root = root, Panel = panel, Content = content };
        }

        private static UISliderDrag AddSlider(Transform parent, string name, Vector2 pos)
        {
            var rootImg = UIKit.AddImage(parent, name, new Color(1f, 1f, 1f, 0f));
            rootImg.raycastTarget = true;
            var rootRect = (RectTransform)rootImg.transform;
            UIKit.Place(rootRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(V(758f), V(62f)));

            var track = UIKit.AddImage(rootRect, "Track", Color.white);
            track.sprite = Sprite("Popups/SettingsSliderTrack");
            track.raycastTarget = false;
            UIKit.Place((RectTransform)track.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(V(758f), V(48f)));

            var fill = UIKit.AddImage(track.transform, "Fill", Color.white);
            fill.sprite = Sprite("Popups/SettingsSliderFill");
            fill.raycastTarget = false;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 1f;
            UIKit.Place((RectTransform)fill.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(V(750f), V(40f)));

            var knobImg = UIKit.AddImage(rootRect, "Knob", Color.white);
            knobImg.sprite = Sprite("Popups/SettingsSliderKnob");
            knobImg.raycastTarget = false;
            var knobRect = (RectTransform)knobImg.transform;
            knobRect.anchorMin = new Vector2(0f, 0.5f);
            knobRect.anchorMax = new Vector2(0f, 0.5f);
            knobRect.pivot = new Vector2(0.5f, 0.5f);
            knobRect.sizeDelta = new Vector2(V(62f), V(62f));
            knobRect.anchoredPosition = new Vector2(V(727f), 0f);

            var slider = rootImg.gameObject.AddComponent<UISliderDrag>();
            UIKit.SetRef(slider, "handleRect", knobRect);
            UIKit.SetRef(slider, "fillImage", fill);
            return slider;
        }

        private static void BuildGenderToggle(Transform parent, Vector2 pos)
        {
            var toggleImg = UIKit.AddImage(parent, "_btnGender", new Color(1f, 1f, 1f, 0f));
            toggleImg.raycastTarget = true;
            var rect = (RectTransform)toggleImg.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(V(144f), V(54f)));

            var bg = UIKit.AddImage(rect, "_imgGenderBg", Color.white);
            bg.sprite = Sprite("Popups/SettingsGenderMale");
            bg.raycastTarget = false;
            UIKit.Stretch((RectTransform)bg.transform);

            var knob = UIKit.AddImage(rect, "_imgGenderKnob", Color.white);
            knob.sprite = Sprite("Popups/SettingsSliderKnob");
            knob.raycastTarget = false;
            var knobRect = (RectTransform)knob.transform;
            knobRect.anchorMin = new Vector2(0f, 0.5f);
            knobRect.anchorMax = new Vector2(0f, 0.5f);
            knobRect.pivot = new Vector2(0.5f, 0.5f);
            knobRect.sizeDelta = new Vector2(V(62f), V(62f));
            knobRect.anchoredPosition = new Vector2(V(31f), 0f);

            var label = UIKit.AddText(rect, "_txtGender", "男", 32, Color.white, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            UIKit.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(V(31f), 0f), new Vector2(V(60f), V(40f)));

            var button = toggleImg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
        }

        private static Button AddSpriteButton(Transform parent, string name, string label, string spritePath,
            Vector2 pos, Color labelColor)
        {
            var image = UIKit.AddImage(parent, name, Color.white);
            image.sprite = Sprite(spritePath);
            image.raycastTarget = true;
            var rect = (RectTransform)image.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(V(266f), V(111f)));

            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            button.colors = colors;

            var text = UIKit.AddText(image.transform, "Label", label, 36, labelColor, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold;
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -V(10f)), new Vector2(V(250f), V(80f)));
            return button;
        }

        private static Image AddImageC(Transform parent, string name, string spritePath, Vector2 pos, Vector2 size, bool preserveAspect)
        {
            var image = UIKit.AddImage(parent, name, Color.white);
            image.sprite = Sprite(spritePath);
            image.preserveAspect = preserveAspect;
            UIKit.Place((RectTransform)image.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            return image;
        }

        private static Text AddTextC(Transform parent, string name, string content, float fontSize, Color color,
            Vector2 pos, Vector2 size, TextAnchor align, bool bold)
        {
            var text = UIKit.AddText(parent, name, content, Mathf.RoundToInt(fontSize), color, align);
            if (bold) text.fontStyle = FontStyle.Bold;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            return text;
        }

        private static Text AddAnchoredText(Transform parent, string name, string content, float fontSize, Color color,
            Vector2 anchor, Vector2 size, TextAnchor align)
        {
            var text = UIKit.AddText(parent, name, content, Mathf.RoundToInt(fontSize), color, align);
            UIKit.Place(text.rectTransform, anchor, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            return text;
        }

        private static Sprite Sprite(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + path + ".png");
            if (sprite == null) Debug.LogError("[侧边栏弹窗] 找不到 Sprite：" + ArtRoot + path + ".png");
            return sprite;
        }

        /// <summary>效果图像素长度转画布单位。</summary>
        private static float V(float mockupPixels)
        {
            return mockupPixels / S;
        }

        /// <summary>效果图面板内坐标（左上为原点）转以面板中心为原点的画布坐标。</summary>
        private static Vector2 P(float localX, float localY, float frameW, float frameH)
        {
            return new Vector2((localX - frameW * 0.5f) / S, (frameH * 0.5f - localY) / S);
        }
    }
}
