using System;
using Api = Daer.Api;

namespace ChangPai.Net
{
    /// <summary>
    /// 大厅请求发送端：只负责构建并发送 Req。
    /// 回包由 <see cref="ChangPai.Game.LobbyManager"/> 注册 Resp 处理并抛事件。
    /// </summary>
    public static class LobbyReq
    {
        /// <summary>最近一次创建房间请求的底分，回包处理时复用（回包不带配置）。</summary>
        public static int PendingBaseScore { get; private set; }

        /// <summary>最近一次创建房间请求的局数，回包处理时复用。</summary>
        public static int PendingRounds { get; private set; }

        /// <summary>拉取大厅信息（玩家资料、金币、钻石）。</summary>
        public static void RequestLobbyInfo(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.LobbyInfoReq, new Api.GetProfileRequest());
        }

        /// <summary>创建房间。</summary>
        public static void CreateRoom(int baseScore, int rounds = 8, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            PendingBaseScore = baseScore;
            PendingRounds = rounds;

            var request = new Api.CreateRoomRequest
            {
                MaxPlayers = 3,
                GameMode = "classic",
                BaseScore = baseScore,
                Rounds = rounds,
                Rules = new Api.GameRuleConfig
                {
                    BaseMode = Api.BaseMode.Add,
                    BaseScore = baseScore,
                    ScoreCap = 96,
                    QiaLuanMode = Api.QiaLuanMode.QiaLuanDefault,
                    SelfDrawDouble = true,
                    DiscardPayAll = true,
                },
            };

            GameNet.Req(MessageIds.CreateRoomReq, request);
        }
    }
}
