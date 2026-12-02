using System;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>设置弹窗：音效/音乐占位开关、退出登录。控件运行时按层级查找。</summary>
    public sealed class SettingsPanel : UIPanel
    {
        private Button _musicButton;
        private Text _musicLabel;
        private Button _soundButton;
        private Text _soundLabel;
        private bool _musicOn = true;
        private bool _soundOn = true;

        public Action Logout;

        protected override void Awake()
        {
            base.Awake();

            _musicButton = this.FindComponent<Button>("Panel/Content/_btnMusicToggle");
            _musicLabel = _musicButton.FindButtonLabel();
            if (_musicButton != null)
            {
                _musicButton.onClick.AddListener(() =>
                {
                    _musicOn = !_musicOn;
                    if (_musicLabel != null) _musicLabel.text = _musicOn ? "音乐：开" : "音乐：关";
                });
            }

            _soundButton = this.FindComponent<Button>("Panel/Content/_btnSoundToggle");
            _soundLabel = _soundButton.FindButtonLabel();
            if (_soundButton != null)
            {
                _soundButton.onClick.AddListener(() =>
                {
                    _soundOn = !_soundOn;
                    if (_soundLabel != null) _soundLabel.text = _soundOn ? "音效：开" : "音效：关";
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
            if (_musicLabel != null) _musicLabel.text = _musicOn ? "音乐：开" : "音乐：关";
            if (_soundLabel != null) _soundLabel.text = _soundOn ? "音效：开" : "音效：关";
        }
    }
}
