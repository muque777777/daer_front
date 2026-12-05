using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>快捷语音面板：8 条预设语音，点击即发送给房间内其他玩家。</summary>
    public sealed class VoicePanel : UIPanel
    {
        /// <summary>与服务端 voice_id 一一对应的预设文案（编号与文本均不可调整）。</summary>
        public static readonly string[] Presets =
        {
            "快点吧，我等到花儿都谢了",
            "不好意思，我又胡了",
            "你的牌打得也太好了吧",
            "大家不要走，决战到天亮",
            "手气真差，一张好牌都没有",
            "碰！",
            "胡了！",
            "老板，给点力啊",
        };

        private readonly Button[] _buttons = new Button[Presets.Length];

        protected override void Awake()
        {
            base.Awake();

            for (int i = 0; i < Presets.Length; i++)
            {
                _buttons[i] = this.FindComponent<Button>($"Panel/Content/_btnVoice{i + 1}");
                if (_buttons[i] == null) continue;

                // 预制件里的按钮文案可能过期，运行时按预设表刷新，保证与服务端编号一致。
                var label = _buttons[i].GetComponentInChildren<Text>();
                if (label != null) label.text = Presets[i];

                int voiceId = i + 1;
                _buttons[i].onClick.AddListener(() => OnVoiceClicked(voiceId));
            }
        }

        private void OnVoiceClicked(int voiceId)
        {
            TableReq.SendVoice(voiceId, message => AppBootstrap.ShowToast(message));
            Close();
        }
    }
}
