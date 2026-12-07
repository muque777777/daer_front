using System;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>购买确认参数：标题文案与确认后的实际购买动作。</summary>
    public sealed class BuyConfirmArgs
    {
        public string Title;
        public Action OnConfirm;
    }

    /// <summary>二级界面：购买确认。关闭后回到商城（一级界面）。</summary>
    public sealed class BuyConfirmPanel : UIPanel
    {
        private Text _tipText;
        private BuyConfirmArgs _args;

        protected override void Awake()
        {
            base.Awake();

            _tipText = this.FindComponent<Text>("Panel/Content/_txtTip");

            var confirm = this.FindComponent<Button>("Panel/Content/_btnConfirm");
            if (confirm != null)
            {
                confirm.onClick.AddListener(() =>
                {
                    var action = _args?.OnConfirm;
                    Close();
                    action?.Invoke();
                });
            }

            var cancel = this.FindComponent<Button>("Panel/Content/_btnCancel");
            if (cancel != null) cancel.onClick.AddListener(Close);
        }

        protected override void OnOpen(object args)
        {
            _args = args as BuyConfirmArgs;
            if (_tipText == null) return;

            _tipText.text = _args == null || string.IsNullOrEmpty(_args.Title)
                ? "确定购买该商品吗？"
                : $"确定购买吗？\n{_args.Title}";
        }
    }
}
