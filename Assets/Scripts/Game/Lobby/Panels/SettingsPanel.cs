using System;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 设置弹窗：音效/音乐音量滑块、语音性别切换、离开房间与查看规则。
    /// 控件路径与 Panel_Settings 预制件层级对应。
    /// </summary>
    public sealed class SettingsPanel : UIPanel
    {
        private const float GenderKnobMaleX = 26.95f;
        private const float GenderKnobTravel = 71.33f;
        private const float GenderLabelOffset = 26.96f;

        private UISliderDrag _soundSlider;
        private UISliderDrag _musicSlider;
        private Button _genderButton;
        private Image _genderBg;
        private RectTransform _genderKnob;
        private Text _genderLabel;

        /// <summary>离开房间；未指定时回退到 Logout（大厅设置）。</summary>
        public Action LeaveRoom;

        /// <summary>查看规则；未指定时直接打开 RulesPanel。</summary>
        public Action ViewRules;

        /// <summary>兼容大厅旧入口：离开房间的回退动作。</summary>
        public Action Logout;

        protected override void Awake()
        {
            base.Awake();

            _soundSlider = this.FindComponent<UISliderDrag>("Panel/Content/_soundSlider");
            _musicSlider = this.FindComponent<UISliderDrag>("Panel/Content/_musicSlider");
            if (_soundSlider != null)
            {
                _soundSlider.ValueChanged += value =>
                {
                    GameAudio.SetSoundVolume(value);
                };
            }
            if (_musicSlider != null)
            {
                _musicSlider.ValueChanged += value =>
                {
                    GameAudio.SetMusicVolume(value);
                };
            }

            _genderButton = this.FindComponent<Button>("Panel/Content/_btnGender");
            _genderBg = this.FindComponent<Image>("Panel/Content/_btnGender/_imgGenderBg");
            _genderKnob = this.FindComponent<RectTransform>("Panel/Content/_btnGender/_imgGenderKnob");
            _genderLabel = this.FindComponent<Text>("Panel/Content/_btnGender/_txtGender");
            if (_genderButton != null) _genderButton.onClick.AddListener(OnGenderClicked);

            var leaveButton = this.FindComponent<Button>("Panel/Content/_btnLeave");
            if (leaveButton != null) leaveButton.onClick.AddListener(OnLeaveClicked);

            var rulesButton = this.FindComponent<Button>("Panel/Content/_btnRules");
            if (rulesButton != null) rulesButton.onClick.AddListener(OnRulesClicked);
        }

        protected override void OnOpen(object args)
        {
            // 兜底：确保设置已从本地读取。
            GameAudio.Init();
            if (_soundSlider != null) _soundSlider.SetValueWithoutNotify(GameAudio.SoundVolume);
            if (_musicSlider != null) _musicSlider.SetValueWithoutNotify(GameAudio.MusicVolume);
            RefreshGender();

            // 打开面板本身由点击触发，此时再尝试一次背景音乐（规避首次自动播放被拦截）。
            if (GameAudio.MusicOn) GameAudio.PlayMusic();
        }

        private void OnGenderClicked()
        {
            GameAudio.SetVoiceGender(GameAudio.VoiceGender == 1 ? 0 : 1);
            RefreshGender();
        }

        private void RefreshGender()
        {
            bool female = GameAudio.VoiceGender == 1;
            if (_genderBg != null)
            {
                var sprite = GameArt.Load(female ? "Popups/SettingsGenderFemale" : "Popups/SettingsGenderMale");
                if (sprite != null)
                {
                    _genderBg.sprite = sprite;
                    _genderBg.color = Color.white;
                }
            }
            if (_genderKnob != null)
            {
                _genderKnob.anchoredPosition = new Vector2(
                    GenderKnobMaleX + (female ? GenderKnobTravel : 0f), 0f);
            }
            if (_genderLabel != null)
            {
                _genderLabel.text = female ? "女" : "男";
                _genderLabel.rectTransform.anchoredPosition = new Vector2(
                    female ? -GenderLabelOffset : GenderLabelOffset, 0f);
            }
        }

        private void OnLeaveClicked()
        {
            Close();
            if (LeaveRoom != null)
            {
                var action = LeaveRoom;
                action();
                return;
            }
            if (Logout != null)
            {
                var action = Logout;
                action();
                return;
            }
            AppBootstrap.ShowToast("当前不在房间中");
        }

        private void OnRulesClicked()
        {
            Close();
            if (ViewRules != null)
            {
                var action = ViewRules;
                action();
                return;
            }
            if (UIManager.Instance != null) UIManager.Instance.Show<RulesPanel>();
        }
    }
}
