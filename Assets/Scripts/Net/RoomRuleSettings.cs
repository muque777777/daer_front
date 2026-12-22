using System.Collections.Generic;
using Api = Daer.Api;

namespace ChangPai.Net
{
    /// <summary>
    /// 创建房间时选择的规则，对应 room.proto 中的 GameRuleConfig。
    /// 界面只维护这份模型，发送时由 <see cref="ToApiRuleConfig"/> 转成 Proto。
    /// </summary>
    public class RoomRuleSettings
    {
        /// <summary>地区玩法：泸州 / 兴文。</summary>
        public Api.Region Region = Api.Region.Luzhou;

        /// <summary>一场局数。</summary>
        public int Rounds = 4;

        /// <summary>所属比赛 ID，空字符串表示不归属比赛。</summary>
        public string CompetitionId = string.Empty;

        /// <summary>底分模式：加底 / 不加底（仅泸州可选）。</summary>
        public Api.BaseMode BaseMode = Api.BaseMode.Plain;

        /// <summary>底分（泸州由底分模式固定，兴文选 2/5/10）。</summary>
        public int BaseScore = 2;

        /// <summary>封顶颗数。</summary>
        public int ScoreCap = 32;

        /// <summary>恰乱档（仅泸州）。</summary>
        public Api.QiaLuanMode QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault;

        /// <summary>底牌翻开时机：红底/堂底归未勾选时为 Unspecified。</summary>
        public Api.BottomReveal BottomReveal = Api.BottomReveal.Unspecified;

        /// <summary>自摸翻倍。</summary>
        public bool SelfDrawDouble = true;

        /// <summary>放炮包赔。</summary>
        public bool DiscardPayAll;

        /// <summary>房间人数。</summary>
        public int MaxPlayers = 3;

        /// <summary>训练房：服务端补 2 个机器人，仅 1 名真人。</summary>
        public bool Training;

        /// <summary>已勾选的特殊玩法。</summary>
        public readonly HashSet<Api.SpecialPlay> SpecialPlays = new HashSet<Api.SpecialPlay>();

        public static readonly int[] RoundsOptions = { 4, 8, 12, 16, 20, 24 };

        /// <summary>兴文底分：选项显示为 2/3/4、5/6/7、10/15/20。</summary>
        public static readonly int[] XingwenBaseScoreOptions = { 2, 5, 10 };
        public static readonly string[] XingwenBaseScoreLabels = { "2/3/4", "5/6/7", "10/15/20" };
        public static readonly int[] XingwenScoreCapOptions = { 80, 140, 400 };

        public static readonly int[] LuzhouAddScoreCapOptions = { 48, 96, 128, 256 };
        public static readonly int[] LuzhouPlainScoreCapOptions = { 32, 64, 96, 128 };

        public static readonly Api.QiaLuanMode[] QiaLuanOptions =
        {
            Api.QiaLuanMode.QiaLuanDefault,
            Api.QiaLuanMode.QiaLuan56,
            Api.QiaLuanMode.QiaLuan88,
            Api.QiaLuanMode.QiaLuan810,
        };

        public static readonly string[] QiaLuanLabels = { "默认", "恰五乱六", "恰八乱八", "恰八乱十" };

        public bool IsXingwen => Region == Api.Region.Xingwen;

        /// <summary>封顶颗数候选项：泸州随底分模式变化，兴文与底分一一对应（界面上不可选）。</summary>
        public int[] CurrentScoreCapOptions =>
            IsXingwen
                ? XingwenScoreCapOptions
                : (BaseMode == Api.BaseMode.Add ? LuzhouAddScoreCapOptions : LuzhouPlainScoreCapOptions);

        /// <summary>泸州底分阶梯起始值由底分模式固定（不加底 2、加底 3），兴文取下拉选择。</summary>
        public int LuzhouBaseScore => BaseMode == Api.BaseMode.Add ? 3 : 2;

        public Api.GameRuleConfig ToApiRuleConfig()
        {
            var rules = new Api.GameRuleConfig
            {
                Region = Region,
                BaseMode = BaseMode,
                BaseScore = BaseScore,
                ScoreCap = ScoreCap,
                QiaLuanMode = QiaLuanMode,
                SelfDrawDouble = SelfDrawDouble,
                DiscardPayAll = DiscardPayAll,
                MaxPlayers = MaxPlayers,
                BottomReveal = BottomReveal,
            };

            foreach (var play in SpecialPlays)
                rules.SpecialPlays.Add(play);

            return rules;
        }
    }
}
