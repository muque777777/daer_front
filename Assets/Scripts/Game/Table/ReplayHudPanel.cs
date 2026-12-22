using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 回放控制条：只有播放、暂停、退出三个按钮（右下角）。
    /// 界面完全由 Assets/Prefabs/UI/Panel_ReplayHud.prefab 提供，脚本只做绑定与状态刷新。
    /// </summary>
    public sealed class ReplayHudPanel : UIPanel
    {
        private Button _playButton;
        private Button _pauseButton;
        private Button _exitButton;
        private TableController _table;

        protected override void Awake()
        {
            base.Awake();

            _playButton = this.FindComponent<Button>("_btnPlay");
            _pauseButton = this.FindComponent<Button>("_btnPause");
            _exitButton = this.FindComponent<Button>("_btnExit");

            if (_playButton != null) _playButton.onClick.AddListener(OnPlayClicked);
            if (_pauseButton != null) _pauseButton.onClick.AddListener(OnPauseClicked);
            if (_exitButton != null) _exitButton.onClick.AddListener(OnExitClicked);
        }

        protected override void OnOpen(object args)
        {
            _table = args as TableController;
            if (_table == null) _table = GetComponentInParent<TableController>();
            if (_table != null) _table.ReplayPlayStateChanged += Refresh;

            Refresh(_table != null && _table.ReplayPlaying);
        }

        protected override void OnDestroy()
        {
            if (_table != null) _table.ReplayPlayStateChanged -= Refresh;
            base.OnDestroy();
        }

        private void OnPlayClicked()
        {
            if (_table == null) return;
            _table.ReplayResume();
            Refresh(_table.ReplayPlaying);
        }

        private void OnPauseClicked()
        {
            if (_table == null) return;
            _table.ReplayPause();
            Refresh(_table.ReplayPlaying);
        }

        private void OnExitClicked()
        {
            if (_table == null) return;
            _table.ReplayExit();
        }

        /// <summary>播放中播放键不可点，暂停时暂停键不可点，播完两个都不可点。</summary>
        private void Refresh(bool playing)
        {
            bool atEnd = _table != null && _table.ReplayAtEnd;
            if (_playButton != null) _playButton.interactable = !playing && !atEnd;
            if (_pauseButton != null) _pauseButton.interactable = playing;
        }
    }
}
