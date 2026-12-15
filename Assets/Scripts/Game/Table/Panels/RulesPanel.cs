using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 规则弹窗：界面由 Panel_Rules.prefab 提供，这里只负责填充规则文案。
    /// </summary>
    public sealed class RulesPanel : UIPanel
    {
        private Text _bodyText;

        protected override void Awake()
        {
            base.Awake();
            _bodyText = this.FindComponent<Text>("Panel/Content/_txtBody");
        }

        protected override void OnOpen(object args)
        {
            // 规则文案由服务端下发的 GameRuleConfig 生成（见 ProtoMapper.BuildRulesText），不在此写死。
            string rules = args as string;
            if (string.IsNullOrEmpty(rules)) rules = "默认规则";

            if (_bodyText != null) _bodyText.text = rules;
        }
    }
}
