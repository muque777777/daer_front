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
    /// 界面骨架与商品行模板由 Panel_Shop 预制件提供。
    /// </summary>
    public sealed class ShopPanel : UIPanel
    {
        private static readonly Color ButtonColor = new Color32(0x1F, 0x6F, 0x5B, 0xFF);
        private static readonly Color ButtonAccent = new Color32(0xD8, 0xB8, 0x65, 0xFF);

        private const float RowHeight = 116f;
        private const float RowGap = 8f;

        private Text _balanceText;
        private Button _rechargeTab;
        private Button _itemsTab;
        private ScrollRect _scroll;
        private RectTransform _listContent;
        private Text _emptyText;
        private RectTransform _rowTemplate;

        private readonly List<Api.ShopProduct> _allProducts = new List<Api.ShopProduct>();
        private readonly Dictionary<string, long> _inventory = new Dictionary<string, long>();
        private string _kind = "recharge";

        protected override void Awake()
        {
            base.Awake();

            _balanceText = this.FindComponent<Text>("Panel/_txtBalance");
            _rechargeTab = this.FindComponent<Button>("Panel/TabRecharge");
            _itemsTab = this.FindComponent<Button>("Panel/TabItems");
            _scroll = this.FindComponent<ScrollRect>("Panel/ShopScroll");
            _listContent = this.FindComponent<RectTransform>("Panel/ShopScroll/Viewport/Content");
            _emptyText = this.FindComponent<Text>("Panel/_txtEmpty");
            _rowTemplate = this.FindComponent<RectTransform>("Templates/ProductRow");

            if (_rechargeTab != null) _rechargeTab.onClick.AddListener(() => SwitchTab("recharge"));
            if (_itemsTab != null) _itemsTab.onClick.AddListener(() => SwitchTab("item"));

            if (_listContent == null || _scroll == null || _rowTemplate == null)
                Debug.LogError("[ShopPanel] 未在 Panel_Shop 预制件中找到所需节点，请检查预制件配置");
        }

        protected override void OnOpen(object args)
        {
            _kind = "recharge";
            RefreshAll();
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
            if (image != null) image.color = active ? ButtonAccent : ButtonColor;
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
                Destroy(_listContent.GetChild(i).gameObject);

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

            if (_emptyText != null)
            {
                bool empty = visible.Count == 0;
                _emptyText.gameObject.SetActive(empty);
                if (empty) _emptyText.text = _kind == "recharge" ? "暂无充值档位" : "暂无道具商品";
            }
        }

        private void CreateRow(Api.ShopProduct product, float y)
        {
            var row = Instantiate(_rowTemplate, _listContent, false);
            row.name = "Row_" + product.ProductId;
            row.gameObject.SetActive(true);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.anchoredPosition = new Vector2(0f, y);

            string title = product.Name;
            if (product.Kind == "item" && _inventory.TryGetValue(product.ProductId, out long owned) && owned > 0)
                title += $"  (已拥有 {owned})";

            var nameLabel = row.FindComponent<Text>("Name");
            if (nameLabel != null) nameLabel.text = title;

            var descLabel = row.FindComponent<Text>("Desc");
            if (descLabel != null) descLabel.text = product.Description;

            string price = product.Kind == "recharge"
                ? $"¥{product.PriceFen / 100f:0.##}  /  {product.Diamonds + product.BonusDiamonds}钻"
                : $"{product.Diamonds} 钻";
            var priceLabel = row.FindComponent<Text>("Price");
            if (priceLabel != null) priceLabel.text = price;

            var buy = row.FindComponent<Button>("Buy");
            if (buy != null)
            {
                var caption = buy.FindButtonLabel();
                if (caption != null) caption.text = product.Kind == "recharge" ? "充值" : "购买";
                buy.onClick.AddListener(() => OnBuyClicked(product));
            }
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
