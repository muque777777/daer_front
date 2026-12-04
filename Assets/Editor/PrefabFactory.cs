using ChangPai.Game;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>生成牌/座位预制件（占位样式，后期替换为美术资源）。</summary>
    public static class PrefabFactory
    {
        public static GameObject BuildCard(string path)
        {
            var root = UIKit.Create("Card", null);
            root.anchorMin = new Vector2(0.5f, 0f);
            root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.sizeDelta = new Vector2(128f, 196f);

            var frameSprite = CardArtFactory.LoadFrame();
            var background = root.gameObject.AddComponent<Image>();
            background.sprite = frameSprite;
            background.type = frameSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            background.color = Color.white;
            background.raycastTarget = true;

            var shadow = root.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(0f, -5f);

            var face = UIKit.Create("Face", root);
            UIKit.Stretch(face);

            // 牌面美术：盖满整张牌，无资源时由 Bind 回退到牌框 + 文字
            var faceImage = UIKit.AddImage(face, "Art", Color.white);
            UIKit.Stretch(faceImage.rectTransform);
            faceImage.raycastTarget = true;
            faceImage.enabled = false;

            var corner = UIKit.AddText(face, "Corner", "一", 26, Color.black, TextAnchor.UpperLeft);
            UIKit.Place(corner.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(8f, -6f), new Vector2(42f, 42f));

            var label = UIKit.AddText(face, "Label", "一", 82, Color.black, TextAnchor.MiddleCenter);
            UIKit.Stretch(label.rectTransform, 4f, 4f, 4f, 4f);
            var labelShadow = label.gameObject.AddComponent<Shadow>();
            labelShadow.effectColor = new Color(0f, 0f, 0f, 0.18f);
            labelShadow.effectDistance = new Vector2(2f, -2f);

            var backSprite = CardArtFactory.LoadBack();
            var back = UIKit.AddImage(root, "Back", Color.white);
            back.sprite = backSprite;
            back.type = Image.Type.Simple;
            back.raycastTarget = false;
            UIKit.Stretch(back.rectTransform, 4f, 4f, 4f, 4f);
            back.gameObject.SetActive(false);

            var group = root.gameObject.AddComponent<CanvasGroup>();

            var view = root.gameObject.AddComponent<CardView>();
            UIKit.SetRef(view, "rectTransform", root);
            UIKit.SetRef(view, "background", background);
            UIKit.SetRef(view, "faceRoot", face.gameObject);
            UIKit.SetRef(view, "faceImage", faceImage);
            UIKit.SetRef(view, "backImage", back);
            UIKit.SetRef(view, "label", label);
            UIKit.SetRef(view, "cornerLabel", corner);
            UIKit.SetRef(view, "canvasGroup", group);

            return UIKit.SavePrefab(root.gameObject, path);
        }

        public static GameObject BuildSeat(string path)
        {
            var root = UIKit.Create("Seat", null);
            root.sizeDelta = new Vector2(330f, 120f);

            var background = UIKit.AddImage(root, "Bg", new Color32(0x0E, 0x3A, 0x33, 0xE6));
            UIKit.Stretch(background.rectTransform);

            var accent = UIKit.AddImage(root, "Accent", new Color32(0xC9, 0xA4, 0x5C, 0x99));
            UIKit.Place(accent.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(330f, 3f));

            var avatar = UIKit.AddImage(root, "Avatar", new Color(1f, 1f, 1f, 0.2f));
            UIKit.Place((RectTransform)avatar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(8f, -15f), new Vector2(90f, 90f));

            var offline = UIKit.AddImage(avatar.transform, "OfflineMask", new Color(0.4f, 0.1f, 0.1f, 0.75f));
            UIKit.Stretch((RectTransform)offline.transform);
            offline.gameObject.SetActive(false);

            var nameText = UIKit.AddText(root, "Name", "牌友", 30, UIKit.White, TextAnchor.MiddleLeft);
            UIKit.Place((RectTransform)nameText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(108f, -8f), new Vector2(210f, 36f));

            var goldText = UIKit.AddText(root, "Gold", "金币 0", 22, UIKit.Gold, TextAnchor.MiddleLeft);
            UIKit.Place((RectTransform)goldText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(108f, -46f), new Vector2(210f, 28f));

            var scoreText = UIKit.AddText(root, "Score", "胡 0", 22, new Color32(0x8B, 0xD6, 0x7C, 0xFF), TextAnchor.MiddleLeft);
            UIKit.Place((RectTransform)scoreText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(108f, -76f), new Vector2(140f, 26f));

            var cardCountText = UIKit.AddText(root, "CardCount", "13 张", 22, UIKit.White, TextAnchor.MiddleRight);
            UIKit.Place((RectTransform)cardCountText.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-8f, -8f), new Vector2(100f, 26f));

            var stateText = UIKit.AddText(root, "State", "已准备", 20, UIKit.Green, TextAnchor.MiddleRight);
            UIKit.Place((RectTransform)stateText.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-8f, 8f), new Vector2(100f, 24f));

            var view = root.gameObject.AddComponent<SeatView>();
            UIKit.SetRef(view, "nameText", nameText);
            UIKit.SetRef(view, "goldText", goldText);
            UIKit.SetRef(view, "scoreText", scoreText);
            UIKit.SetRef(view, "cardCountText", cardCountText);
            UIKit.SetRef(view, "stateText", stateText);
            UIKit.SetRef(view, "avatarImage", avatar);
            UIKit.SetRef(view, "offlineMask", offline.gameObject);
            UIKit.SetRef(view, "infoRoot", root.gameObject);

            return UIKit.SavePrefab(root.gameObject, path);
        }
    }
}
