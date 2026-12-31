using System;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 牌桌退出/解散确认弹窗。默认行为是退出房间；
    /// 也可通过 <see cref="Args"/> 自定义标题、提示与确认按钮，用于房主解散或发起解散投票。
    /// </summary>
    public sealed class ExitRoomPanel : UIPanel
    {
        /// <summary>弹窗内容；不传时按「退出房间」处理。</summary>
        public sealed class Args
        {
            public string Title = "温馨提示";
            public string Message = "确定要退出当前房间吗？";
            public string ConfirmLabel = "确定";
            public Action OnConfirm;
        }

        private Text _titleText;
        private Text _messageText;
        private Text _confirmText;
        private Button _confirmButton;
        private Action _onConfirm;

        protected override void Awake()
        {
            base.Awake();

            _titleText = this.FindComponent<Text>("Panel/TitleBar/Title");
            _messageText = this.FindComponent<Text>("Panel/Content/_txtTip");
            _confirmButton = this.FindComponent<Button>("Panel/Content/_btnConfirm");
            _confirmText = _confirmButton != null ? _confirmButton.GetComponentInChildren<Text>() : null;

            if (_confirmButton != null) _confirmButton.onClick.AddListener(OnConfirmClicked);

            var cancelButton = this.FindComponent<Button>("Panel/Content/_btnCancel");
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        }

        protected override void OnOpen(object args)
        {
            var data = args as Args ?? new Args();
            _onConfirm = data.OnConfirm;

            if (_titleText != null) _titleText.text = data.Title;
            if (_messageText != null)
            {
                _messageText.text = data.Message;
                _messageText.alignment = TextAnchor.MiddleCenter;
                _messageText.resizeTextForBestFit = true;
                _messageText.resizeTextMinSize = 20;
                _messageText.resizeTextMaxSize = 34;
            }
            if (_confirmText != null) _confirmText.text = data.ConfirmLabel;
        }

        private void OnConfirmClicked()
        {
            Close();

            if (_onConfirm != null)
            {
                var action = _onConfirm;
                _onConfirm = null;
                action();
                return;
            }

            // 未指定动作时按默认「退出房间」处理。
            string roomId = TableManager.Room != null ? TableManager.Room.RoomId.ToString() : string.Empty;
            if (!TableReq.LeaveRoom(roomId)) TableManager.LeaveRoomLocally();
        }
    }
}
