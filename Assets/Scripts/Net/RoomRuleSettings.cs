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
        /// <summary>一场局数。</summary>
        public int Rounds = 3;

        /// <summary>所属比赛 ID，空字符串表示不归属比赛。</summary>
        public string CompetitionId = string.Empty;

        /// <summary>底分模式：加底 / 不加底。</summary>
        public Api.BaseMode BaseMode = Api.BaseMode.Add;

        /// <summary>底分。</summary>
        public int BaseScore = 4;

        /// <summary>封顶翻数。</summary>
        public int ScoreCap = 96;

        /// <summary>恰乱档。</summary>
        public Api.QiaLuanMode QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault;

        /// <summary>自摸翻倍。</summary>
        public bool SelfDrawDouble = true;

        /// <summary>放炮包赔。</summary>
        public bool DiscardPayAll = true;

        /// <summary>房间人数。</summary>
        public int MaxPlayers = 3;

        /// <summary>训练房：服务端补 2 个机器人，仅 1 名真人。</summary>
        public bool Training;

        /// <summary>已勾选的特殊玩法。</summary>
        public readonly HashSet<Api.SpecialPlay> SpecialPlays = new HashSet<Api.SpecialPlay>();

        public static readonly int[] RoundsOptions = { 3, 6, 9, 12 };
        public static readonly int[] AddBaseScoreOptions = { 3, 4, 5, 6, 7 };
        public static readonly int[] PlainBaseScoreOptions = { 2, 3, 4 };
        public static readonly int[] ScoreCapOptions = { 48, 96, 128, 256, 280 };

        public static readonly Api.QiaLuanMode[] QiaLuanOptions =
        {
            Api.QiaLuanMode.QiaLuanDefault,
            Api.QiaLuanMode.QiaLuan56,
            Api.QiaLuanMode.QiaLuan88,
            Api.QiaLuanMode.QiaLuan810,
        };

        /// <summary>当前底分模式下可选的底分。</summary>
        public int[] CurrentBaseScoreOptions =>
            BaseMode == Api.BaseMode.Plain ? PlainBaseScoreOptions : AddBaseScoreOptions;

        public Api.GameRuleConfig ToApiRuleConfig()
        {
            var rules = new Api.GameRuleConfig
            {
                BaseMode = BaseMode,
                BaseScore = BaseScore,
                ScoreCap = ScoreCap,
                QiaLuanMode = QiaLuanMode,
                SelfDrawDouble = SelfDrawDouble,
                DiscardPayAll = DiscardPayAll,
                MaxPlayers = MaxPlayers,
            };

            foreach (var play in SpecialPlays)
                rules.SpecialPlays.Add(play);

            return rules;
        }
    }
}
