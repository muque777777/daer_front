using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 录音浮层：显示录音时长与「松开发送 / 上滑取消」。
    /// 界面节点位于 Panel_Table / Panel_Table_Landscape 预制件内，脚本只负责绑定与刷新。
    /// </summary>
    public sealed class VoiceRecordHud : MonoBehaviour
    {
        private static readonly Color CancelColor = new Color32(0xE8, 0x6A, 0x5A, 0xFF);
        private static readonly Color HintColor = new Color32(0xB8, 0xC4, 0xC0, 0xFF);

        [SerializeField] private Text _timeText;
        [SerializeField] private Text _hintText;

        public bool Visible => gameObject.activeSelf;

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
            _hintText.color = cancelled ? CancelColor : HintColor;
        }
    }
}
