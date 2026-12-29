using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 回放控制条：底部操作底框上排 退出 / 播放(播放与暂停切换) / 快进 三个按钮。
    /// 界面完全由 Assets/Prefabs/UI/Panel_ReplayHud.prefab 提供，脚本只做绑定与状态刷新。
    /// </summary>
    public sealed class ReplayHudPanel : UIPanel
    {
        private Button _playButton;
        private Button _fastForwardButton;
        private Button _exitButton;
        private TableController _table;

        protected override void Awake()
        {
            base.Awake();

            _playButton = this.FindComponent<Button>("_btnPlay");
            _fastForwardButton = this.FindComponent<Button>("_btnFastForward");
            _exitButton = this.FindComponent<Button>("_btnExit");

            if (_playButton != null) _playButton.onClick.AddListener(OnPlayClicked);
            if (_fastForwardButton != null) _fastForwardButton.onClick.AddListener(OnFastForwardClicked);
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
            if (_table.ReplayPlaying) _table.ReplayPause();
            else _table.ReplayResume();
            Refresh(_table.ReplayPlaying);
        }

        private void OnFastForwardClicked()
        {
            if (_table == null) return;
            _table.ReplayFastForward();
            Refresh(_table.ReplayPlaying);
        }

        private void OnExitClicked()
        {
            if (_table == null) return;
            _table.ReplayExit();
        }

        /// <summary>播到最后一帧后播放与快进都不可点。</summary>
        private void Refresh(bool playing)
        {
            bool atEnd = _table != null && _table.ReplayAtEnd;
            if (_playButton != null) _playButton.interactable = !atEnd;
            if (_fastForwardButton != null) _fastForwardButton.interactable = !atEnd;
        }
    }
}
