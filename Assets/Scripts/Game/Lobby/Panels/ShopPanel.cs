using System;
using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 商城弹窗：ScrollView + 3 列网格循环列表。
    /// 商品数量完全由 Resources/Config/ShopGoods.json 决定，预制件内只保留一个基础 item 作为模板。
    /// </summary>
    public sealed class ShopPanel : UIPanel
    {
        private const int Columns = 3;
        private const float CellGap = 16f;
        private const float ContentPadding = 10f;
        private const string ConfigPath = "Config/ShopGoods";

        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private RectTransform content;
        [SerializeField] private ShopItemView itemTemplate;

        private Text _balanceText;
        private ShopGoodsEntry[] _goods;
        private readonly Dictionary<int, ShopItemView> _activeItems = new Dictionary<int, ShopItemView>();
        private readonly Stack<ShopItemView> _pool = new Stack<ShopItemView>();
        private Vector2 _cellSize = new Vector2(248f, 420f);
        private int _rowCount;

        protected override void Awake()
        {
            base.Awake();

            _balanceText = this.FindComponent<Text>("Panel/Content/_txtBalance");
            if (scrollRect == null) scrollRect = this.FindComponent<ScrollRect>("Panel/Content/ScrollView");
            if (viewport == null && scrollRect != null) viewport = scrollRect.viewport;
            if (content == null && scrollRect != null) content = scrollRect.content;
            if (itemTemplate == null && content != null)
                itemTemplate = content.GetComponentInChildren<ShopItemView>(true);

            if (scrollRect != null) scrollRect.onValueChanged.AddListener(OnScrolled);
            if (itemTemplate != null) itemTemplate.gameObject.SetActive(false);
        }

        protected override void OnOpen(object args)
        {
            var info = PlayerData.Info;
            if (_balanceText != null)
            {
                _balanceText.text = info == null
                    ? "金币 0   钻石 0"
                    : $"金币 {NumberFormat.Compact(info.Gold)}   钻石 {NumberFormat.Compact(info.Diamond)}";
            }

            if (_goods == null) _goods = LoadGoods();
            Rebuild();
        }

        /// <summary>读取配置表；配置多少条就生成多少项。</summary>
        private static ShopGoodsEntry[] LoadGoods()
        {
            var asset = Resources.Load<TextAsset>(ConfigPath);
            if (asset == null)
            {
                Debug.LogWarning("[商城] 未找到配置表 Resources/" + ConfigPath + ".json");
                return Array.Empty<ShopGoodsEntry>();
            }

            var table = JsonUtility.FromJson<ShopGoodsTable>(asset.text);
            return table != null && table.goods != null ? table.goods : Array.Empty<ShopGoodsEntry>();
        }

        /// <summary>重建列表：计算内容高度并刷新可见项。</summary>
        private void Rebuild()
        {
            ReleaseAll();
            if (scrollRect == null || content == null || itemTemplate == null) return;

            var templateRect = (RectTransform)itemTemplate.transform;
            if (templateRect.sizeDelta.x > 1f) _cellSize.x = templateRect.sizeDelta.x;
            if (templateRect.sizeDelta.y > 1f) _cellSize.y = templateRect.sizeDelta.y;
            templateRect.anchorMin = new Vector2(0f, 1f);
            templateRect.anchorMax = new Vector2(0f, 1f);
            templateRect.pivot = new Vector2(0f, 1f);
            templateRect.anchoredPosition = Vector2.zero;

            int count = _goods != null ? _goods.Length : 0;
            _rowCount = count > 0 ? Mathf.CeilToInt(count / (float)Columns) : 0;

            Canvas.ForceUpdateCanvases();
            float viewportHeight = viewport != null ? viewport.rect.height : 0f;
            float height = ContentPadding * 2f + _rowCount * _cellSize.y + Mathf.Max(0, _rowCount - 1) * CellGap;
            content.sizeDelta = new Vector2(0f, Mathf.Max(height, viewportHeight));
            content.anchoredPosition = Vector2.zero;
            Canvas.ForceUpdateCanvases();

            scrollRect.verticalNormalizedPosition = 1f;
            Refresh();
        }

        private void OnScrolled(Vector2 _)
        {
            Refresh();
        }

        /// <summary>按当前滚动位置只保留可见行附近的 item，移出范围的回收进池。</summary>
        private void Refresh()
        {
            if (_goods == null || scrollRect == null || content == null || itemTemplate == null) return;
            if (_goods.Length == 0 || _rowCount == 0) return;

            float viewportHeight = viewport != null ? viewport.rect.height : 0f;
            float scrollY = Mathf.Max(0f, content.anchoredPosition.y);
            float stride = _cellSize.y + CellGap;

            int firstRow = Mathf.Max(0, Mathf.FloorToInt((scrollY - ContentPadding) / stride));
            int lastRow = Mathf.Min(_rowCount - 1, Mathf.FloorToInt((scrollY + viewportHeight - ContentPadding) / stride));
            int firstIndex = firstRow * Columns;
            int lastIndex = Mathf.Min(_goods.Length - 1, (lastRow + 1) * Columns - 1);

            List<int> expired = null;
            foreach (var pair in _activeItems)
            {
                if (pair.Key >= firstIndex && pair.Key <= lastIndex) continue;
                if (expired == null) expired = new List<int>();
                expired.Add(pair.Key);
            }
            if (expired != null)
            {
                foreach (int index in expired) Release(index);
            }

            float width = content.rect.width;
            if (width <= 1f && viewport != null) width = viewport.rect.width;
            float gridWidth = Columns * _cellSize.x + (Columns - 1) * CellGap;
            float startX = (width - gridWidth) * 0.5f;

            for (int i = firstIndex; i <= lastIndex; i++)
            {
                if (!_activeItems.TryGetValue(i, out var item))
                {
                    item = _pool.Count > 0 ? _pool.Pop() : Instantiate(itemTemplate, content);
                    item.transform.SetParent(content, false);
                    _activeItems[i] = item;
                }

                item.gameObject.SetActive(true);
                var rect = (RectTransform)item.transform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = _cellSize;

                int row = i / Columns;
                int column = i % Columns;
                rect.anchoredPosition = new Vector2(
                    startX + column * (_cellSize.x + CellGap),
                    -(ContentPadding + row * stride));

                item.Bind(_goods[i], OpenBuyConfirm);
            }
        }

        private void Release(int index)
        {
            if (!_activeItems.TryGetValue(index, out var item)) return;
            _activeItems.Remove(index);
            item.gameObject.SetActive(false);
            _pool.Push(item);
        }

        private void ReleaseAll()
        {
            if (_activeItems.Count == 0) return;
            var indices = new List<int>(_activeItems.Keys);
            foreach (int index in indices) Release(index);
        }

        private static void OpenBuyConfirm(ShopGoodsEntry entry)
        {
            if (entry == null) return;

            var manager = UIManager.Instance;
            if (manager == null)
            {
                AppBootstrap.ShowToast("界面管理器未就绪");
                return;
            }

            manager.Show<BuyConfirmPanel>(entry.name);
        }
    }
}
