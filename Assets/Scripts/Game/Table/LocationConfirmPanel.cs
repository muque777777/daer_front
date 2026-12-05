using System;
using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 位置相近提醒：进房后若与其他玩家距离过近，展示冲突者与大致距离，
    /// 玩家必须选择「确认继续」或「退出房间」。
    /// </summary>
    public sealed class LocationConfirmPanel : UIPanel
    {
        /// <summary>打开面板时传入的数据。</summary>
        public sealed class Args
        {
            public string Warning = string.Empty;
            public Action OnConfirm;
            public Action OnLeave;
        }

        private Text _warningText;
        private Button _confirmButton;
        private Button _leaveButton;

        private Action _onConfirm;
        private Action _onLeave;

        protected override void Awake()
        {
            base.Awake();

            _warningText = this.FindComponent<Text>("Panel/Content/_txtWarning");
            _confirmButton = this.FindComponent<Button>("Panel/Content/_btnConfirm");
            _leaveButton = this.FindComponent<Button>("Panel/Content/_btnLeave");

            if (_confirmButton != null) _confirmButton.onClick.AddListener(OnConfirmClicked);
            if (_leaveButton != null) _leaveButton.onClick.AddListener(OnLeaveClicked);
        }

        protected override void OnOpen(object args)
        {
            var data = args as Args ?? new Args();
            _onConfirm = data.OnConfirm;
            _onLeave = data.OnLeave;

            if (_warningText != null) _warningText.text = data.Warning;
        }

        private void OnConfirmClicked()
        {
            var action = _onConfirm;
            _onConfirm = null;
            _onLeave = null;
            Close();
            action?.Invoke();
        }

        private void OnLeaveClicked()
        {
            var action = _onLeave;
            _onConfirm = null;
            _onLeave = null;
            Close();
            action?.Invoke();
        }
    }
}
