using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 加入房间面板：界面由 Assets/Prefabs/UI/Panel_JoinRoom.prefab 提供，
    /// 输入 6 位房间号后调用 LobbyReq.JoinRoom，加入成功由 LobbyManager.RoomJoined 切换牌桌。
    /// </summary>
    public sealed class JoinRoomPanel : UIPanel
    {
        private InputField _roomInput;
        private Button _joinButton;
        private Text _tipText;

        protected override void Awake()
        {
            base.Awake();
            _roomInput = this.FindComponent<InputField>("Panel/Content/RoomInput");
            _joinButton = this.FindComponent<Button>("Panel/Content/_btnJoin");
            _tipText = this.FindComponent<Text>("Panel/Content/_txtTip");
            if (_joinButton != null) _joinButton.onClick.AddListener(OnJoinClicked);
        }

        protected override void OnOpen(object args)
        {
            if (_roomInput != null) _roomInput.text = string.Empty;
            if (_tipText != null) _tipText.text = "输入房主分享的 6 位房间号";
            if (_joinButton != null) _joinButton.interactable = true;
        }

        private void OnJoinClicked()
        {
            string roomId = _roomInput != null ? _roomInput.text.Trim() : string.Empty;
            if (roomId.Length != 6)
            {
                if (_tipText != null) _tipText.text = "请输入 6 位数字房间号";
                return;
            }

            if (_joinButton != null) _joinButton.interactable = false;
            if (_tipText != null) _tipText.text = "正在加入...";

            LobbyReq.JoinRoom(roomId, message =>
            {
                if (_tipText != null) _tipText.text = message;
                if (_joinButton != null) _joinButton.interactable = true;
            });
        }
    }
}
