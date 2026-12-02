using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>商城弹窗（占位商品）：点击商品打开二级“购买确认”界面。</summary>
    public sealed class ShopPanel : UIPanel
    {
        private Text _balanceText;

        /// <summary>控件：Panel/Content/Goods0/_txtName（Text），用途：待补充。</summary>
        private Text _nameText;
        /// <summary>控件：Panel/Content/Goods0/_btnBuy（Button），用途：待补充。</summary>
        private Button _buyButton;
        /// <summary>控件：Panel/Content/Goods1/_txtName（Text），用途：待补充。</summary>
        private Text _nameText2;
        /// <summary>控件：Panel/Content/Goods1/_btnBuy（Button），用途：待补充。</summary>
        private Button _buyButton2;
        /// <summary>控件：Panel/Content/Goods2/_txtName（Text），用途：待补充。</summary>
        private Text _nameText3;
        /// <summary>控件：Panel/Content/Goods2/_btnBuy（Button），用途：待补充。</summary>
        private Button _buyButton3;

        protected override void Awake()
        {
            base.Awake();

            _balanceText = this.FindComponent<Text>("Panel/Content/_txtBalance");
            _nameText = this.FindComponent<Text>("Panel/Content/Goods0/_txtName");
            _buyButton = this.FindComponent<Button>("Panel/Content/Goods0/_btnBuy");
            _nameText2 = this.FindComponent<Text>("Panel/Content/Goods1/_txtName");
            _buyButton2 = this.FindComponent<Button>("Panel/Content/Goods1/_btnBuy");
            _nameText3 = this.FindComponent<Text>("Panel/Content/Goods2/_txtName");
            _buyButton3 = this.FindComponent<Button>("Panel/Content/Goods2/_btnBuy");

            for (int i = 0; i < 3; i++)
            {
                var buyButton = this.FindComponent<Button>($"Panel/Content/Goods{i}/_btnBuy");
                if (buyButton == null) continue;

                var nameText = this.FindComponent<Text>($"Panel/Content/Goods{i}/_txtName");
                string goods = nameText != null ? nameText.text : $"商品{i + 1}";
                buyButton.onClick.AddListener(() => OpenBuyConfirm(goods));
            }
        }

        protected override void OnOpen(object args)
        {
            if (_balanceText == null) return;

            var info = PlayerData.Info;
            _balanceText.text = info == null
                ? "金币 0   钻石 0"
                : $"金币 {NumberFormat.Compact(info.Gold)}   钻石 {NumberFormat.Compact(info.Diamond)}";
        }

        private static void OpenBuyConfirm(string goods)
        {
            var manager = UIManager.Instance;
            if (manager == null)
            {
                AppBootstrap.ShowToast("界面管理器未就绪");
                return;
            }

            manager.Show<BuyConfirmPanel>(goods);
        }
    }
}
