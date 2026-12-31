using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 更换牌面弹窗（侧边栏「牌桌」入口）：牌桌/牌面/头像框页签，当前仅牌面提供默认与壹段牌面。
    /// 选择结果保存在 PlayerPrefs，预制件展示两层状态：使用中（橙框+角标）与当前选中（黄框）。
    /// </summary>
    public sealed class ChangeFacePanel : UIPanel
    {
        private const string EquippedKey = "cardface.equipped";

        private static readonly string[] CardNames = { "默认", "壹段牌面" };
        private static readonly Color InUseColor = new Color32(0xFF, 0x6A, 0x00, 0xFF);
        private static readonly Color SelectedColor = new Color32(0xFF, 0xEA, 0x00, 0xFF);
        private static readonly Color NormalColor = new Color32(0xD8, 0xC4, 0x9A, 0xFF);
        private static readonly Color TabInactiveColor = new Color32(0x7A, 0x2E, 0x12, 0xFF);
        private static readonly float[] TabXs = { -195f, -15f, 165f };
        private const float TabY = -409f;

        private Button _cardDefault;
        private Button _cardOneDuan;
        private Image _cardDefaultBorder;
        private Image _cardOneDuanBorder;
        private GameObject _ribbonDefault;
        private GameObject _ribbonOneDuan;
        private Text _descriptionText;
        private Text _emptyText;
        private Button _confirmButton;
        private Button[] _tabButtons;
        private Text[] _tabLabels;
        private RectTransform _tabBg;

        private int _equipped;
        private int _selected;
        private int _tab;

        protected override void Awake()
        {
            base.Awake();

            _cardDefault = this.FindComponent<Button>("Panel/Content/_cardDefault");
            _cardOneDuan = this.FindComponent<Button>("Panel/Content/_cardOneDuan");
            _cardDefaultBorder = _cardDefault != null ? _cardDefault.GetComponent<Image>() : null;
            _cardOneDuanBorder = _cardOneDuan != null ? _cardOneDuan.GetComponent<Image>() : null;
            _ribbonDefault = this.FindComponent<RectTransform>("Panel/Content/_cardDefault/Ribbon")?.gameObject;
            _ribbonOneDuan = this.FindComponent<RectTransform>("Panel/Content/_cardOneDuan/Ribbon")?.gameObject;
            _descriptionText = this.FindComponent<Text>("Panel/Content/_txtDescription");
            _emptyText = this.FindComponent<Text>("Panel/Content/_txtEmpty");
            _confirmButton = this.FindComponent<Button>("Panel/Content/_btnConfirm");

            if (_cardDefault != null) _cardDefault.onClick.AddListener(() => Select(0));
            if (_cardOneDuan != null) _cardOneDuan.onClick.AddListener(() => Select(1));
            if (_confirmButton != null) _confirmButton.onClick.AddListener(Confirm);

            _tabButtons = new[]
            {
                this.FindComponent<Button>("Panel/Content/_tabs/_btnTabTable"),
                this.FindComponent<Button>("Panel/Content/_tabs/_btnTabFace"),
                this.FindComponent<Button>("Panel/Content/_tabs/_btnTabAvatar"),
            };
            _tabLabels = new Text[_tabButtons.Length];
            _tabBg = this.FindComponent<RectTransform>("Panel/Content/_tabs/_imgTabBg");
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                int index = i;
                if (_tabButtons[i] != null)
                {
                    _tabLabels[i] = _tabButtons[i].FindButtonLabel();
                    _tabButtons[i].onClick.AddListener(() => SetTab(index));
                }
            }
        }

        protected override void OnOpen(object args)
        {
            _equipped = Mathf.Clamp(PlayerPrefs.GetInt(EquippedKey, 0), 0, CardNames.Length - 1);
            _selected = _equipped;
            _tab = 1;
            RefreshAll();
        }

        private void Select(int index)
        {
            if (_tab != 1) return;
            _selected = Mathf.Clamp(index, 0, CardNames.Length - 1);
            RefreshCards();
        }

        private void SetTab(int index)
        {
            if (index < 0 || index >= 3) return;
            _tab = index;
            RefreshTabs();
        }

        private void Confirm()
        {
            if (_tab != 1) return;
            _equipped = _selected;
            PlayerPrefs.SetInt(EquippedKey, _equipped);
            PlayerPrefs.Save();
            AppBootstrap.ShowToast(_equipped == 0 ? "已使用默认牌面" : "已更换为壹段牌面");
            Close();
        }

        private void RefreshAll()
        {
            RefreshTabs();
            RefreshCards();
        }

        private void RefreshTabs()
        {
            if (_tabBg != null)
                _tabBg.anchoredPosition = new Vector2(TabXs[Mathf.Clamp(_tab, 0, TabXs.Length - 1)], TabY);

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] != null)
                    _tabButtons[i].gameObject.SetActive(true);
                if (_tabLabels[i] != null)
                    _tabLabels[i].color = i == _tab ? Color.white : TabInactiveColor;
            }

            bool isFace = _tab == 1;
            if (_cardDefault != null) _cardDefault.gameObject.SetActive(isFace);
            if (_cardOneDuan != null) _cardOneDuan.gameObject.SetActive(isFace);
            if (_descriptionText != null) _descriptionText.gameObject.SetActive(isFace);
            if (_confirmButton != null) _confirmButton.gameObject.SetActive(isFace);
            if (_emptyText != null)
            {
                _emptyText.gameObject.SetActive(!isFace);
                if (!isFace) _emptyText.text = _tab == 0 ? "暂无可更换的牌桌" : "暂无可更换的头像框";
            }

            RefreshCards();
        }

        private void RefreshCards()
        {
            if (_cardDefaultBorder != null)
                _cardDefaultBorder.color = BorderColor(0);
            if (_cardOneDuanBorder != null)
                _cardOneDuanBorder.color = BorderColor(1);
            if (_ribbonDefault != null) _ribbonDefault.SetActive(_equipped == 0);
            if (_ribbonOneDuan != null) _ribbonOneDuan.SetActive(_equipped == 1);
            if (_descriptionText != null)
                _descriptionText.text = $"当前选择【{CardNames[Mathf.Clamp(_selected, 0, CardNames.Length - 1)]}牌面】";
        }

        private Color BorderColor(int index)
        {
            if (index == _selected) return SelectedColor;
            if (index == _equipped) return InUseColor;
            return NormalColor;
        }
    }
}
