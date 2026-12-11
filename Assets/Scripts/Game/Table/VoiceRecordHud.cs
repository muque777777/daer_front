using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>录音浮层：显示录音时长与「松开发送 / 上滑取消」，运行时创建。</summary>
    public sealed class VoiceRecordHud : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.72f);
        private static readonly Color CancelColor = new Color32(0xE8, 0x6A, 0x5A, 0xFF);

        private Text _timeText;
        private Text _hintText;

        public bool Visible => gameObject.activeSelf;

        public static VoiceRecordHud Create(Transform parent)
        {
            var root = RuntimeUi.CreateRect("VoiceRecordHud", parent, new Vector2(1080f, 1920f), Vector2.zero);
            var hud = root.gameObject.AddComponent<VoiceRecordHud>();

            var panel = RuntimeUi.CreateImage("Panel", root, PanelColor, new Vector2(620f, 300f),
                new Vector2(0f, -420f));

            RuntimeUi.CreateText("Title", panel.transform, "正在录音…", 34, RuntimeUi.TextColor,
                TextAnchor.MiddleCenter, new Vector2(560f, 60f), new Vector2(0f, 90f));
            hud._timeText = RuntimeUi.CreateText("Time", panel.transform, "0.0 秒", 52, RuntimeUi.ButtonAccent,
                TextAnchor.MiddleCenter, new Vector2(560f, 80f), new Vector2(0f, 20f));
            hud._hintText = RuntimeUi.CreateText("Hint", panel.transform, "松开发送 · 上滑取消", 28,
                RuntimeUi.MutedColor, TextAnchor.MiddleCenter, new Vector2(560f, 50f), new Vector2(0f, -70f));

            root.SetAsLastSibling();
            root.gameObject.SetActive(false);
            return hud;
        }

        public void Show()
        {
            gameObject.SetActive(true);
            SetCancelled(false);
            SetSeconds(0f);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        public void SetSeconds(float seconds)
        {
            if (_timeText != null) _timeText.text = seconds.ToString("0.0") + " 秒";
        }

        public void SetCancelled(bool cancelled)
        {
            if (_hintText == null) return;

            _hintText.text = cancelled ? "松开取消发送" : "松开发送 · 上滑取消";
            _hintText.color = cancelled ? CancelColor : RuntimeUi.MutedColor;
        }
    }
}
