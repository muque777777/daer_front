using ChangPai.Net;
using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>牌桌退出确认弹窗。控件运行时按层级查找。</summary>
    public sealed class ExitRoomPanel : UIPanel
    {
        protected override void Awake()
        {
            base.Awake();

            var confirmButton = this.FindComponent<Button>("Panel/Content/_btnConfirm");
            if (confirmButton != null)
            {
                confirmButton.onClick.AddListener(() =>
                {
                    Close();
                    string roomId = TableManager.Room != null ? TableManager.Room.RoomId.ToString() : string.Empty;
                    if (!TableReq.LeaveRoom(roomId)) TableManager.LeaveRoomLocally();
                });
            }

            var cancelButton = this.FindComponent<Button>("Panel/Content/_btnCancel");
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        }

        protected override void OnOpen(object args)
        {
        }
    }
}
