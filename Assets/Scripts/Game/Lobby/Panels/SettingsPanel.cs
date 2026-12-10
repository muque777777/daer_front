using System;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>设置弹窗：音效/音乐开关（持久化并即时生效）、退出登录。控件运行时按层级查找。</summary>
    public sealed class SettingsPanel : UIPanel
    {
        private Button _musicButton;
        private Text _musicLabel;
        private Button _soundButton;
        private Text _soundLabel;

        public Action Logout;

        protected override void Awake()
        {
            base.Awake();

            _musicButton = this.FindComponent<Button>("Panel/Content/_btnMusicToggle");
            _musicLabel = _musicButton != null ? _musicButton.FindButtonLabel() : null;
            if (_musicButton != null)
            {
                _musicButton.onClick.AddListener(() =>
                {
                    GameAudio.SetMusicOn(!GameAudio.MusicOn);
                    RefreshLabels();
                });
            }

            _soundButton = this.FindComponent<Button>("Panel/Content/_btnSoundToggle");
            _soundLabel = _soundButton != null ? _soundButton.FindButtonLabel() : null;
            if (_soundButton != null)
            {
                _soundButton.onClick.AddListener(() =>
                {
                    GameAudio.SetSoundOn(!GameAudio.SoundOn);
                    RefreshLabels();
                });
            }

            var logoutButton = this.FindComponent<Button>("Panel/Content/_btnLogout");
            if (logoutButton != null)
            {
                logoutButton.onClick.AddListener(() =>
                {
                    Close();
                    Logout?.Invoke();
                });
            }

            var versionText = this.FindComponent<Text>("Panel/Content/_txtVersion");
            if (versionText != null) versionText.text = "版本 v1.0.0 (Demo)";
        }

        protected override void OnOpen(object args)
        {
            // 兜底：确保开关状态已从本地读取。
            GameAudio.Init();
            RefreshLabels();

            // 打开面板本身由点击触发，此时再尝试一次背景音乐（规避首次自动播放被拦截）。
            if (GameAudio.MusicOn) GameAudio.PlayMusic();
        }

        private void RefreshLabels()
        {
            if (_musicLabel != null) _musicLabel.text = GameAudio.MusicOn ? "音乐：开" : "音乐：关";
            if (_soundLabel != null) _soundLabel.text = GameAudio.SoundOn ? "音效：开" : "音效：关";
        }
    }
}
