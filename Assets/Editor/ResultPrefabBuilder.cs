using ChangPai.Game;
using ChangPai.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 按 Resources/Game/Result 下的最新效果图与资源重建结算预制件：
    /// 1. 更新 Panel_GameResult 中所有 Result 资源引用（英文命名）；
    /// 2. 按「Result/MockupSession.png」重新拼装 Panel_SessionResult（总结算面板）。
    /// </summary>
    public static class ResultPrefabBuilder
    {
        private const float S = 1.1496f;
        private const float FrameTop = 442f;
        private const string ArtRoot = "Assets/Resources/Game/";
        private const string UiPrefabRoot = "Assets/Prefabs/UI/";
        private const string GameResultPath = UiPrefabRoot + "Panel_GameResult.prefab";
        private const string SessionResultPath = UiPrefabRoot + "Panel_SessionResult.prefab";

        private static readonly Color NameBlue = new Color32(0x2B, 0x57, 0xA3, 0xFF);
        private static readonly Color NameActive = new Color32(0x9A, 0x2E, 0x14, 0xFF);
        private static readonly Color RoleColor = new Color32(0x8C, 0x2E, 0x12, 0xFF);
        private static readonly Color OrangeButtonText = new Color32(0x6B, 0x2B, 0x0D, 0xFF);
        private static readonly Color GreenButtonText = new Color32(0x1F, 0x4A, 0x24, 0xFF);

        private sealed class PopupScaffold
        {
            public RectTransform Root;
            public RectTransform Panel;
            public RectTransform Content;
        }

        [MenuItem("长牌/工具/生成结算预制件", false, 53)]
        public static void BuildAll()
        {
            PatchGameResult();
            BuildSessionResult();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[结算] 预制件生成完成");
        }

        // ============================== 单局结算 ==============================

        private static void PatchGameResult()
        {
            if (!System.IO.File.Exists(GameResultPath))
            {
                Debug.LogError("[结算] 找不到预制件：" + GameResultPath);
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(GameResultPath);

            SetSprite(root.transform, "_imgBg", "Result/ResultBg");
            SetSprite(root.transform, "_trHuxi", "Result/ResultHuxiBg");
            SetSprite(root.transform, "_trHuxi/PillHuxi", "Result/PillHuxi");
            SetSprite(root.transform, "_trHuxi/PillFan", "Result/PillFan");
            SetSprite(root.transform, "_trHuxi/PillMing", "Result/PillMing");
            SetSprite(root.transform, "Actions/BtnScreenshot", "Result/ShareButton");
            SetSprite(root.transform, "Actions/BtnContinue", "Result/ContinueButton");
            SetSprite(root.transform, "Actions/BtnReadyNext", "Result/ContinueButton");
            SetSprite(root.transform, "Actions/BtnClose", "Result/CloseIcon");

            for (int i = 0; i < 3; i++)
            {
                string seatPath = "_trCards/Seat" + i;
                SetSprite(root.transform, seatPath,
                    i == 1 ? "Result/ResultPlayerCardActive" : "Result/ResultPlayerCard");
                SetSprite(root.transform, seatPath + "/AvatarFrame", "Result/AvatarFrame");
                SetSprite(root.transform, seatPath + "/Badge", "Result/ResultBadge");
            }

            PrefabUtility.SaveAsPrefabAsset(root, GameResultPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log("[结算] 已更新 Panel_GameResult 资源引用");
        }

        private static void SetSprite(Transform root, string path, string spritePath)
        {
            var node = root.Find(path);
            if (node == null)
            {
                Debug.LogWarning("[结算] Panel_GameResult 找不到节点：" + path);
                return;
            }
            var image = node.GetComponent<Image>();
            if (image == null)
            {
                Debug.LogWarning("[结算] 节点缺少 Image 组件：" + path);
                return;
            }
            image.sprite = Sprite(spritePath);
        }

        // ============================== 总结算 ==============================

        private static void BuildSessionResult()
        {
            // 复用单局结算中的金币与默认头像资源引用，避免重复维护其他目录资源。
            Sprite coinSprite = null;
            Vector2 coinSize = new Vector2(V(64f), V(64f));
            Sprite avatarSprite = null;
            var gameResultAsset = AssetDatabase.LoadAssetAtPath<GameObject>(GameResultPath);
            if (gameResultAsset != null)
            {
                var coinNode = gameResultAsset.transform.Find("_trCards/Seat0/Coin");
                if (coinNode != null)
                {
                    var coinImage = coinNode.GetComponent<Image>();
                    if (coinImage != null) coinSprite = coinImage.sprite;
                    var coinRect = coinNode as RectTransform;
                    if (coinRect != null && coinRect.sizeDelta.x > 1f) coinSize = coinRect.sizeDelta;
                }
                var avatarNode = gameResultAsset.transform.Find("_trCards/Seat0/Avatar");
                if (avatarNode != null)
                {
                    var avatarImage = avatarNode.GetComponent<Image>();
                    if (avatarImage != null) avatarSprite = avatarImage.sprite;
                }
            }

            var sc = CreatePopup("Panel_SessionResult", "Result/SessionResultBg", 1125f, 1644f,
                new Vector2(0f, V(1218f - 1264f)));

            // 顶部：比赛编号 + 总局数
            var matchId = AddTextC(sc.Content, "_txtMatchId", "比赛编号：756260", 36, Color.white,
                P5(113f, 710f), new Vector2(600f, 60f), TextAnchor.MiddleLeft, true);
            matchId.rectTransform.pivot = new Vector2(0f, 0.5f);
            matchId.rectTransform.anchoredPosition = P5(113f, 710f);

            var rounds = AddTextC(sc.Content, "_txtRounds", "共4局", 36, Color.white,
                P5(1017f, 710f), new Vector2(260f, 60f), TextAnchor.MiddleRight, true);
            rounds.rectTransform.pivot = new Vector2(1f, 0.5f);
            rounds.rectTransform.anchoredPosition = P5(1017f, 710f);

            float[] rowCentersY = { 923.5f, 1118.5f, 1315.5f };
            string[] roleDefaults = { "上家", "本家", "下家" };
            for (int i = 0; i < 3; i++)
            {
                BuildRow(sc.Content, i, P5(562.5f, rowCentersY[i]), roleDefaults[i],
                    avatarSprite, coinSprite, coinSize);
            }

            var empty = AddTextC(sc.Content, "_txtEmpty", "暂无战绩", 32, Color.white,
                P5(562.5f, 1118.5f), new Vector2(500f, 60f), TextAnchor.MiddleCenter, true);
            empty.gameObject.SetActive(false);

            // 底部三个按钮与关闭按钮
            var share = AddBlankButton(sc.Content, "_btnShare", "分享", "Result/SummaryShareButton",
                P5(206.5f, 1548.5f), OrangeButtonText);
            var again = AddBlankButton(sc.Content, "_btnAgain", "再来一局", "Result/SummaryAgainButton",
                P5(562.5f, 1548.5f), GreenButtonText);
            var screenshot = AddBlankButton(sc.Content, "_btnScreenshot", "截图", "Result/SummaryScreenshotButton",
                P5(918.5f, 1548.5f), OrangeButtonText);

            var closeImage = UIKit.AddImage(sc.Content, "_btnClose", Color.white);
            closeImage.sprite = Sprite("Result/CloseIcon");
            closeImage.raycastTarget = true;
            var closeRect = (RectTransform)closeImage.transform;
            UIKit.Place(closeRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                P5(562.5f, 1739.5f), new Vector2(V(102f), V(102f)));
            var closeButton = closeImage.gameObject.AddComponent<Button>();
            closeButton.targetGraphic = closeImage;
            var closeColors = closeButton.colors;
            closeColors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            closeButton.colors = closeColors;

            sc.Root.gameObject.AddComponent<SessionResultPanel>();
            UIKit.SavePrefab(sc.Root.gameObject, SessionResultPath);
            Debug.Log("[结算] 已生成 Panel_SessionResult");
        }

        private static void BuildRow(Transform parent, int index, Vector2 pos, string role,
            Sprite avatarSprite, Sprite coinSprite, Vector2 coinSize)
        {
            var card = UIKit.AddImage(parent, "Seat" + index, Color.white);
            card.sprite = Sprite("Result/SummaryPlayerCard");
            card.raycastTarget = false;
            var row = (RectTransform)card.transform;
            UIKit.Place(row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                pos, new Vector2(V(902f), V(178f)));

            var avatar = UIKit.AddImage(row, "Avatar", Color.white);
            avatar.sprite = avatarSprite;
            avatar.preserveAspect = true;
            avatar.raycastTarget = false;
            UIKit.Place((RectTransform)avatar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-305.8f, 0f), new Vector2(90f, 90f));

            var frame = UIKit.AddImage(row, "AvatarFrame", Color.white);
            frame.sprite = Sprite("Result/AvatarFrame");
            frame.raycastTarget = false;
            UIKit.Place((RectTransform)frame.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-305.8f, 0f), new Vector2(100f, 100f));

            var coin = UIKit.AddImage(row, "Coin", Color.white);
            coin.sprite = coinSprite;
            coin.raycastTarget = false;
            UIKit.Place((RectTransform)coin.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-210.9f, -18.7f), coinSize);

            var name = UIKit.AddText(row, "Name", "玩家", 28, NameBlue, TextAnchor.MiddleLeft);
            name.fontStyle = FontStyle.Bold;
            UIKit.Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-75.3f, 39.5f), new Vector2(320f, 50f));

            var roleText = UIKit.AddText(row, "Role", role, 28, RoleColor, TextAnchor.MiddleCenter);
            roleText.fontStyle = FontStyle.Bold;
            UIKit.Place(roleText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(263f, 39.5f), new Vector2(180f, 50f));

            var delta = UIKit.AddText(row, "Delta", "-20", 58, NameBlue, TextAnchor.MiddleCenter);
            delta.fontStyle = FontStyle.Bold;
            UIKit.Place(delta.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-121f, -27f), new Vector2(260f, 80f));

            var badge = UIKit.AddImage(row, "Badge", Color.white);
            badge.sprite = Sprite("Result/ResultBadge");
            badge.raycastTarget = false;
            var badgeRect = (RectTransform)badge.transform;
            UIKit.Place(badgeRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-V(902f) * 0.5f + V(80f), V(178f) * 0.5f - 23f),
                new Vector2(V(100f), V(40f)));
            var badgeText = UIKit.AddText(badge.transform, "BadgeText", "堂出", 24, Color.white, TextAnchor.MiddleCenter);
            badgeText.fontStyle = FontStyle.Bold;
            UIKit.Stretch(badgeText.rectTransform);
            badge.gameObject.SetActive(index == 2);
        }

        private static Button AddBlankButton(Transform parent, string name, string label, string spritePath,
            Vector2 pos, Color labelColor)
        {
            var image = UIKit.AddImage(parent, name, Color.white);
            image.sprite = Sprite(spritePath);
            image.raycastTarget = true;
            var rect = (RectTransform)image.transform;
            UIKit.Place(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                pos, new Vector2(V(318f), V(109f)));

            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            button.colors = colors;

            var text = UIKit.AddText(image.transform, "Label", label, 40, labelColor, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold;
            UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 0f), new Vector2(V(280f), V(80f)));
            return button;
        }

        // ============================== 构建辅助 ==============================

        private static PopupScaffold CreatePopup(string name, string frameSprite, float frameW, float frameH,
            Vector2 pos)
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
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = pos;
            panel.sizeDelta = new Vector2(V(frameW), V(frameH));

            var content = UIKit.Create("Content", panel);
            UIKit.Stretch(content);
            return new PopupScaffold { Root = root, Panel = panel, Content = content };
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

        private static Sprite Sprite(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + path + ".png");
            if (sprite == null) Debug.LogError("[结算] 找不到 Sprite：" + ArtRoot + path + ".png");
            return sprite;
        }

        private static float V(float mockupPixels)
        {
            return mockupPixels / S;
        }

        /// <summary>总结算效果图（1125x2436）坐标转面板内以面板中心为原点的画布坐标。</summary>
        private static Vector2 P5(float fullX, float fullY)
        {
            float localY = fullY - FrameTop;
            return new Vector2((fullX - 562.5f) / S, (1644f * 0.5f - localY) / S);
        }
    }
}
