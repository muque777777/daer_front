using System;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 位置相近提醒：进房后若与其他玩家距离过近，展示冲突者与大致距离，
    /// 玩家必须选择「确认继续」或「退出房间」；确认后弹窗保留「已提交确认」状态，
    /// 等服务端广播确认结果后由牌桌自动关闭（对齐 H5 的锁定弹窗逻辑）。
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

        private const string SubmittedText = "已提交确认\n\n等待其他玩家确认后自动开局。";

        private Text _warningText;
        private Button _confirmButton;
        private Button _leaveButton;

        private Action _onConfirm;
        private Action _onLeave;
        private string _warning = string.Empty;

        /// <summary>是否已点过「确认继续」并在等待服务端确认。</summary>
        public bool WaitingConfirm { get; private set; }

        protected override void Awake()
        {
            base.Awake();

            // 对齐 H5 的 locked 弹窗：除「退出房间」外不能手动关闭（关掉右上角 X 与遮罩关闭）。
            var closeButton = this.FindComponent<Button>("Panel/CloseButton");
            if (closeButton != null) closeButton.gameObject.SetActive(false);

            var maskButton = this.FindComponent<Button>("Mask");
            if (maskButton != null) maskButton.onClick.RemoveListener(Close);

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
            _warning = data.Warning;

            WaitingConfirm = false;
            ResetToConfirm();
        }

        /// <summary>确认请求已发出：切换为「已提交确认」，隐藏操作按钮，仍不可关闭。</summary>
        public void ShowSubmitted()
        {
            WaitingConfirm = true;
            if (_warningText != null) _warningText.text = SubmittedText;
            SetButtonsVisible(false);
        }

        /// <summary>确认请求未生效（如未连接）：恢复确认/退出按钮，允许重试。</summary>
        public void ResetToConfirm()
        {
            WaitingConfirm = false;
            if (_warningText != null) _warningText.text = _warning;
            SetButtonsVisible(true);
        }

        private void SetButtonsVisible(bool visible)
        {
            if (_confirmButton != null) _confirmButton.gameObject.SetActive(visible);
            if (_leaveButton != null) _leaveButton.gameObject.SetActive(visible);
        }

        private void OnConfirmClicked()
        {
            // 不关闭弹窗：发送请求后由牌桌调用 ShowSubmitted，
            // 服务端确认后（自己 locationConfirmed 或冲突解除）再由牌桌关闭。
            _onConfirm?.Invoke();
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
