using System;
using Api = Daer.Api;

namespace ChangPai.Net
{
    /// <summary>商城 RPC：钻石钱包、商品、充值订单、背包与道具购买。</summary>
    public static class ShopReq
    {
        public static void GetWallet(Action<Api.GetWalletResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopWalletReq, new Api.GetWalletRequest(), onSuccess, onError);
        }

        public static void ListProducts(string kind, Action<Api.ListShopProductsResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopProductsReq, new Api.ListShopProductsRequest { Kind = kind ?? string.Empty }, onSuccess, onError);
        }

        public static void CreateRecharge(string productId, Action<Api.CreateRechargeOrderResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopRechargeCreateReq, new Api.CreateRechargeOrderRequest { ProductId = productId }, onSuccess, onError);
        }

        public static void GetRecharge(string orderId, Action<Api.GetRechargeOrderResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopRechargeGetReq, new Api.GetRechargeOrderRequest { OrderId = orderId }, onSuccess, onError);
        }

        public static void ListRecharges(int limit, string cursor, Action<Api.ListRechargeOrdersResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopRechargeListReq, new Api.ListRechargeOrdersRequest
            {
                Limit = limit,
                Cursor = cursor ?? string.Empty,
            }, onSuccess, onError);
        }

        public static void ListInventory(Action<Api.ListInventoryResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopInventoryReq, new Api.ListInventoryRequest(), onSuccess, onError);
        }

        public static void PurchaseItem(string productId, int quantity, Action<Api.PurchaseItemResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.ShopItemPurchaseReq, new Api.PurchaseItemRequest
            {
                ProductId = productId,
                Quantity = Math.Max(1, quantity),
                ClientOrderId = Guid.NewGuid().ToString("N"),
            }, onSuccess, onError);
        }
    }
}
