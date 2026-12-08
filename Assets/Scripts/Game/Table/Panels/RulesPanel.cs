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
            string rules = args as string;
            if (string.IsNullOrEmpty(rules)) rules = "默认规则";

            if (_bodyText != null)
            {
                _bodyText.text =
                    "本房间规则\n" + rules + "\n\n" + BasicRules;
            }
        }

        private const string BasicRules =
            "基础玩法\n" +
            "· 三人对局，使用一至十各大小写共 80 张牌。\n" +
            "· 庄家起手 20 张，闲家 20 张，轮流摸牌、出牌。\n" +
            "· 二、七、十为红牌，其余为黑牌。\n" +
            "· 可以碰、坎、招、垅、吃，凑成刻子/顺子后亮出。\n" +
            "· 胡牌需满足起胡番数；自摸、放炮按房间规则结算。\n" +
            "· 出牌：把手牌拖过出牌线松手；理牌：点击「理牌」随机按牌型或点数整理。\n" +
            "· 碰/招/吃/胡等操作在弹出提示时点击对应按钮。";
    }
}
