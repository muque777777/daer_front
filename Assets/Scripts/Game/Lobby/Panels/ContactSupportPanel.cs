using System;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Game
{
    /// <summary>联系客服弹窗：显示客服电话，支持微信客服会话与拨打电话。</summary>
    public sealed class ContactSupportPanel : UIPanel
    {
        public const string PhoneNumber = "028-88888888";
        private const string DialNumber = "02888888888";

        private Button _consultButton;
        private Button _callButton;

        protected override void Awake()
        {
            base.Awake();

            _consultButton = this.FindComponent<Button>("Panel/Content/_btnConsult");
            _callButton = this.FindComponent<Button>("Panel/Content/_btnCall");
            if (_consultButton != null) _consultButton.onClick.AddListener(OnConsultClicked);
            if (_callButton != null) _callButton.onClick.AddListener(OnCallClicked);
        }

        private void OnConsultClicked()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                WX.OpenCustomerServiceConversation(new OpenCustomerServiceConversationOption
                {
                    sessionFrom = "contact_support",
                    showMessageCard = false,
                });
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ContactSupport] 打开微信客服失败: " + ex.Message);
            }
#endif
            AppBootstrap.ShowToast("请拨打客服电话 " + PhoneNumber);
        }

        private void OnCallClicked()
        {
            try
            {
                Application.OpenURL("tel:" + DialNumber);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ContactSupport] 拨打电话失败: " + ex.Message);
            }
            AppBootstrap.ShowToast("客服电话：" + PhoneNumber);
        }
    }
}
