using System.Collections.Generic;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 规则弹窗：界面由 Panel_Rules.prefab 提供（效果图样式），这里填充局数与规则文案。
    /// </summary>
    public sealed class RulesPanel : UIPanel
    {
        private const string DefaultRulesText = "自摸翻倍，梗胡，空中飞，水上漂，海底捞，海底炮，放炮包赔，查叫，400封顶，10/15/20小中大，3人玩";

        private Text _bodyText;
        private Text _roundsText;

        protected override void Awake()
        {
            base.Awake();
            _bodyText = this.FindComponent<Text>("Panel/Content/_txtBody");
            _roundsText = this.FindComponent<Text>("Panel/Content/_txtRounds");
        }

        protected override void OnOpen(object args)
        {
            // 规则文案由服务端下发的 GameRuleConfig 生成（见 ProtoMapper.BuildRulesText），不在此写死。
            string rules = args as string;
            int totalRounds = 0;
            var room = args as RoomState;
            if (room != null)
            {
                rules = room.RulesText;
                totalRounds = room.TotalRounds;
            }

            if (_bodyText != null)
            {
                string body = BuildParagraph(rules);
                _bodyText.text = string.IsNullOrEmpty(body) ? DefaultRulesText : body;
            }
            if (_roundsText != null && totalRounds > 0)
            {
                _roundsText.text = $"局数 {totalRounds} 局";
            }
        }

        /// <summary>把服务端多行规则拼成效果图那样的一段话。</summary>
        private static string BuildParagraph(string rules)
        {
            if (string.IsNullOrEmpty(rules)) return string.Empty;

            var parts = new List<string>();
            foreach (var raw in rules.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length > 0) parts.Add(line.TrimEnd('，', '。', '；'));
            }
            return string.Join("，", parts);
        }
    }
}
