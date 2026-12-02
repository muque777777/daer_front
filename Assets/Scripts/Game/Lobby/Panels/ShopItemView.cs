using System;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>商城单个商品条目：负责显示名称/价格/图标，并把购买点击回传给列表。</summary>
    public sealed class ShopItemView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private Text nameText;
        [SerializeField] private Text priceText;
        [SerializeField] private Button buyButton;

        private ShopGoodsEntry _entry;
        private Action<ShopGoodsEntry> _onBuy;

        /// <summary>绑定配置数据；同一实例会被循环列表复用，因此每次绑定都重新挂接按钮事件。</summary>
        public void Bind(ShopGoodsEntry entry, Action<ShopGoodsEntry> onBuy)
        {
            _entry = entry;
            _onBuy = onBuy;

            if (nameText != null) nameText.text = entry != null ? entry.name : string.Empty;
            if (priceText != null) priceText.text = entry != null ? entry.price : string.Empty;

            if (icon != null)
            {
                // 暂无商品图标资源，用配置 Id 生成稳定的占位色
                float hue = entry != null ? Mathf.Repeat(entry.id * 0.13f, 1f) : 0.5f;
                var color = Color.HSVToRGB(hue, 0.35f, 0.9f);
                color.a = 0.55f;
                icon.color = color;
            }

            if (buyButton != null)
            {
                buyButton.onClick.RemoveAllListeners();
                buyButton.onClick.AddListener(() => _onBuy?.Invoke(_entry));
            }
        }
    }
}
