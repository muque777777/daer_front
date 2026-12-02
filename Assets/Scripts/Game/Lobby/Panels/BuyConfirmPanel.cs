using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>二级界面：购买确认。关闭后回到商城（一级界面）。</summary>
    public sealed class BuyConfirmPanel : UIPanel
    {
        private Text _tipText;

        protected override void Awake()
        {
            base.Awake();

            _tipText = this.FindComponent<Text>("Panel/Content/_txtTip");

            var confirm = this.FindComponent<Button>("Panel/Content/_btnConfirm");
            if (confirm != null)
            {
                confirm.onClick.AddListener(() =>
                {
                    AppBootstrap.ShowToast("购买成功（占位）");
                    Close();
                });
            }

            var cancel = this.FindComponent<Button>("Panel/Content/_btnCancel");
            if (cancel != null) cancel.onClick.AddListener(Close);
        }

        protected override void OnOpen(object args)
        {
            if (_tipText == null) return;

            var goods = args as string;
            _tipText.text = string.IsNullOrEmpty(goods) ? "确定购买该商品吗？" : $"确定购买「{goods}」吗？";
        }
    }
}
