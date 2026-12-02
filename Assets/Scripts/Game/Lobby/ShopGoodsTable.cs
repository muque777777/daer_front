using System;

namespace ChangPai.Game
{
    /// <summary>商城配置表中的单个商品条目，字段名与 Resources/Config/ShopGoods.json 对应。</summary>
    [Serializable]
    public sealed class ShopGoodsEntry
    {
        public int id;
        public string name;
        public string price;
    }

    /// <summary>商城配置表根节点。</summary>
    [Serializable]
    public sealed class ShopGoodsTable
    {
        public ShopGoodsEntry[] goods;
    }
}
