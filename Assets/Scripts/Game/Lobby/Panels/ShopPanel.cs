using System;
using System.Collections;
using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 商城弹窗：充值档位与钻石道具两个页签，数据全部来自服务器 shop_* RPC。
    /// 面板沿用 Panel_Shop 预制件的遮罩与关闭按钮，内部列表在运行时构建，避免改动预制件布局。
    /// </summary>
    public sealed class ShopPanel : UIPanel
    {
        private const float RowHeight = 116f;
        private const float RowGap = 8f;

        private RectTransform _content;
        private Text _balanceText;
        private Button _rechargeTab;
        private Button _itemsTab;
        private ScrollRect _scroll;
        private RectTransform _listContent;

        private readonly List<Api.ShopProduct> _allProducts = new List<Api.ShopProduct>();
        private readonly Dictionary<string, long> _inventory = new Dictionary<string, long>();
        private string _kind = "recharge";

        protected override void Awake()
        {
            base.Awake();

            var prefabContent = transform.Find("Panel/Content");
            if (prefabContent != null) prefabContent.gameObject.SetActive(false);

            BuildUi();
        }

        protected override void OnOpen(object args)
        {
            _kind = "recharge";
            RefreshAll();
        }

        private void BuildUi()
        {
            var panel = transform.Find("Panel") as RectTransform;
            if (panel == null) return;

            RuntimeUi.CreateText("RuntimeTitle", panel, "商城", 42, RuntimeUi.ButtonAccent,
                TextAnchor.MiddleCenter, new Vector2(600f, 60f), new Vector2(0f, 520f));

            _balanceText = RuntimeUi.CreateText("RuntimeBalance", panel, "钻石 0", 30, RuntimeUi.TextColor,
                TextAnchor.MiddleCenter, new Vector2(760f, 50f), new Vector2(0f, 455f));

            _rechargeTab = RuntimeUi.CreateButton("TabRecharge", panel, "充值套餐", 28,
                new Vector2(240f, 62f), new Vector2(-130f, 382f), () => SwitchTab("recharge"));
            _itemsTab = RuntimeUi.CreateButton("TabItems", panel, "钻石道具", 28,
                new Vector2(240f, 62f), new Vector2(130f, 382f), () => SwitchTab("item"));

            _scroll = RuntimeUi.CreateScrollView("RuntimeScroll", panel, new Vector2(800f, 860f),
                new Vector2(0f, -82f), out _listContent);
        }

        private void RefreshAll()
        {
            SetBalance();
            ApplyTabVisual();

            ShopReq.ListProducts(string.Empty,
                resp =>
                {
                    _allProducts.Clear();
                    _allProducts.AddRange(resp.Products);
                    RebuildList();
                },
                OnError);

            ShopReq.ListInventory(
                resp =>
                {
                    _inventory.Clear();
                    foreach (var item in resp.Items)
                        _inventory[item.ProductId] = item.Quantity;
                    RebuildList();
                },
                OnError);

            ShopReq.GetWallet(resp => ApplyWallet(resp.Wallet), OnError);
        }

        private void SwitchTab(string kind)
        {
            if (_kind == kind) return;
            _kind = kind;
            ApplyTabVisual();
            RebuildList();
        }

        private void ApplyTabVisual()
        {
            SetTabColor(_rechargeTab, _kind == "recharge");
            SetTabColor(_itemsTab, _kind == "item");
        }

        private static void SetTabColor(Button button, bool active)
        {
            if (button == null) return;
            var image = button.GetComponent<Image>();
            if (image != null) image.color = active ? RuntimeUi.ButtonAccent : RuntimeUi.ButtonColor;
        }

        private void SetBalance()
        {
            var info = PlayerData.Info;
            long diamonds = info != null ? info.Diamond : 0;
            if (_balanceText != null)
                _balanceText.text = $"钻石 {NumberFormat.Compact(diamonds)}";
        }

        private void ApplyWallet(Api.DiamondWallet wallet)
        {
            if (wallet == null) return;
            PlayerData.SetDiamond(wallet.Diamonds);
            SetBalance();
        }

        private void RebuildList()
        {
            if (_listContent == null) return;

            for (int i = _listContent.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_listContent.GetChild(i).gameObject);

            var visible = new List<Api.ShopProduct>();
            foreach (var product in _allProducts)
            {
                if (string.Equals(product.Kind, _kind, StringComparison.OrdinalIgnoreCase))
                    visible.Add(product);
            }
            visible.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));

            float stride = RowHeight + RowGap;
            // 严格按实际排版高度设置，避免内容下方出现大片空白和可拖动的假区间。
            _listContent.sizeDelta = new Vector2(0f, Mathf.Max(1f, visible.Count * stride));
            if (_scroll != null)
            {
                _scroll.StopMovement();
                Canvas.ForceUpdateCanvases();
                _scroll.verticalNormalizedPosition = 1f;
            }

            for (int i = 0; i < visible.Count; i++)
            {
                var product = visible[i];
                float y = -(i * stride);
                CreateRow(product, y - RowHeight * 0.5f);
            }

            if (visible.Count == 0)
            {
                RuntimeUi.CreateText("Empty", _listContent,
                    _kind == "recharge" ? "暂无充值档位" : "暂无道具商品",
                    30, RuntimeUi.MutedColor, TextAnchor.MiddleCenter,
                    new Vector2(700f, 80f), new Vector2(0f, -60f));
            }
        }

        private void CreateRow(Api.ShopProduct product, float y)
        {
            var row = RuntimeUi.CreateImage("Row_" + product.ProductId, _listContent,
                new Color(1f, 1f, 1f, 0.06f), new Vector2(780f, RowHeight), new Vector2(0f, y));
            row.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            row.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            row.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            string title = product.Name;
            if (product.Kind == "item" && _inventory.TryGetValue(product.ProductId, out long owned) && owned > 0)
                title += $"  (已拥有 {owned})";

            var nameLabel = RuntimeUi.CreateText("Name", row.transform, title, 30, RuntimeUi.TextColor,
                TextAnchor.MiddleLeft, new Vector2(430f, 44f), new Vector2(-150f, 26f));
            // 固定宽度的文本用 Best Fit 自动缩字号，避免文字溢出被裁掉。
            nameLabel.resizeTextForBestFit = true;
            nameLabel.resizeTextMinSize = 16;
            nameLabel.resizeTextMaxSize = 30;

            var descLabel = RuntimeUi.CreateText("Desc", row.transform, product.Description, 22, RuntimeUi.MutedColor,
                TextAnchor.MiddleLeft, new Vector2(470f, 36f), new Vector2(-130f, -24f), true);
            descLabel.resizeTextForBestFit = true;
            descLabel.resizeTextMinSize = 14;
            descLabel.resizeTextMaxSize = 22;

            string price = product.Kind == "recharge"
                ? $"¥{product.PriceFen / 100f:0.##}  /  {product.Diamonds + product.BonusDiamonds}钻"
                : $"{product.Diamonds} 钻";
            var priceLabel = RuntimeUi.CreateText("Price", row.transform, price, 26, RuntimeUi.ButtonAccent,
                TextAnchor.MiddleRight, new Vector2(240f, 44f), new Vector2(140f, 26f));
            priceLabel.resizeTextForBestFit = true;
            priceLabel.resizeTextMinSize = 14;
            priceLabel.resizeTextMaxSize = 26;

            RuntimeUi.CreateButton("Buy", row.transform, product.Kind == "recharge" ? "充值" : "购买", 26,
                new Vector2(150f, 58f), new Vector2(310f, -24f), () => OnBuyClicked(product));
        }

        private void OnBuyClicked(Api.ShopProduct product)
        {
            if (product == null) return;

            if (product.Kind == "item")
            {
                var manager = UIManager.Instance;
                if (manager == null) return;

                var confirm = manager.Show<BuyConfirmPanel>(new BuyConfirmArgs
                {
                    Title = $"{product.Name}\n消耗 {product.Diamonds} 钻石",
                    OnConfirm = () => PurchaseItem(product),
                });
                if (confirm == null) PurchaseItem(product);
                return;
            }

            CreateRechargeOrder(product);
        }

        private void CreateRechargeOrder(Api.ShopProduct product)
        {
            ShopReq.CreateRecharge(product.ProductId, resp =>
            {
                if (resp.Mock)
                {
                    AppBootstrap.ShowToast($"充值成功 +{resp.Diamonds + resp.BonusDiamonds} 钻石");
                    ShopReq.GetWallet(w => ApplyWallet(w.Wallet), OnError);
                    return;
                }

                var payParams = resp.PayParams;
                if (payParams == null)
                {
                    AppBootstrap.ShowToast("下单失败：缺少支付参数");
                    return;
                }

                WxPayBridge.RequestPayment(payParams.TimeStamp, payParams.NonceStr, payParams.Package,
                    payParams.SignType, payParams.PaySign, result =>
                    {
                        if (result != null && result.StartsWith("ok", StringComparison.OrdinalIgnoreCase))
                        {
                            AppBootstrap.ShowToast("支付成功，正在到账");
                            StartCoroutine(PollRechargeOrder(resp.OrderId));
                        }
                        else
                        {
                            AppBootstrap.ShowToast(result ?? "支付未完成");
                        }
                    });
            }, OnError);
        }

        private IEnumerator PollRechargeOrder(string orderId)
        {
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSeconds(1.5f);

                bool done = false;
                ShopReq.GetRecharge(orderId, resp =>
                {
                    done = true;
                    if (resp.Order != null && resp.Order.Status == "paid")
                    {
                        AppBootstrap.ShowToast("充值到账");
                        ShopReq.GetWallet(w => ApplyWallet(w.Wallet), OnError);
                    }
                }, _ => done = true);

                while (!done) yield return null;
            }
        }

        private void PurchaseItem(Api.ShopProduct product)
        {
            ShopReq.PurchaseItem(product.ProductId, 1, resp =>
            {
                PlayerData.SetDiamond(resp.BalanceAfter);
                SetBalance();
                if (_inventory.TryGetValue(resp.ProductId, out long owned))
                    _inventory[resp.ProductId] = owned + resp.Quantity;
                else
                    _inventory[resp.ProductId] = resp.Quantity;

                AppBootstrap.ShowToast($"购买成功：{resp.ProductName} ×{resp.Quantity}");
                RebuildList();
            }, OnError);
        }

        private static void OnError(string message)
        {
            AppBootstrap.ShowToast(string.IsNullOrEmpty(message) ? "请求失败" : message);
        }
    }
}
