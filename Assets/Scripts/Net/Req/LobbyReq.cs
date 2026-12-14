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
        /// <summary>最近一次创建房间请求的底分，回包处理时复用（回包不带完整配置）。</summary>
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

        /// <summary>快捷创建房间（使用默认规则，仅覆盖底分与局数）。</summary>
        public static void CreateRoom(int baseScore, int rounds = 8, Action<string> onError = null)
        {
            CreateRoom(new RoomRuleSettings { BaseScore = baseScore, Rounds = rounds }, onError);
        }

        /// <summary>按界面选择的规则创建房间。</summary>
        public static void CreateRoom(RoomRuleSettings settings, Action<string> onError = null)
        {
            if (settings == null)
            {
                onError?.Invoke("房间规则为空");
                return;
            }

            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            PendingBaseScore = settings.BaseScore;
            PendingRounds = settings.Rounds;

            // 进房前强制重新定位，避免复用几分钟前甚至跨地点的旧坐标。
            ChangPai.Core.LocationService.Refresh(_ => SendCreateRoom(settings, onError));
        }

        private static void SendCreateRoom(RoomRuleSettings settings, Action<string> onError)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            var request = new Api.CreateRoomRequest
            {
                GameMode = "classic",
                Rounds = settings.Rounds,
                CompetitionId = settings.CompetitionId ?? string.Empty,
                Rules = settings.ToApiRuleConfig(),
                Training = settings.Training,
            };
            AttachLocation(request);

            GameNet.Req(MessageIds.CreateRoomReq, request);
        }

        /// <summary>匹配 3 人牌桌：服务端返回房间快照，客户端进入等待/开局流程。</summary>
        public static void MatchRoom(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            var request = new Api.MatchRoomRequest
            {
                GameMode = "classic",
                Rounds = 4,
            };
            AttachLocation(request);

            GameNet.Req(MessageIds.MatchRoomReq, request);
        }

        /// <summary>加入房间。</summary>
        public static void JoinRoom(string roomId, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            // 进房前强制重新定位，避免复用几分钟前甚至跨地点的旧坐标。
            ChangPai.Core.LocationService.Refresh(_ => SendJoinRoom(roomId, onError));
        }

        private static void SendJoinRoom(string roomId, Action<string> onError)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            var request = new Api.JoinRoomRequest
            {
                RoomId = roomId ?? string.Empty,
            };
            AttachLocation(request);

            GameNet.Req(MessageIds.JoinRoomReq, request);
        }

        /// <summary>带上本次定位坐标；未取得定位时保持 0，服务端视为未上报。</summary>
        private static void AttachLocation(Api.CreateRoomRequest request)
        {
            if (request == null || !ChangPai.Core.LocationService.HasLocation) return;
            request.Lat = ChangPai.Core.LocationService.Latitude;
            request.Lng = ChangPai.Core.LocationService.Longitude;
        }

        /// <summary>带上本次定位坐标；未取得定位时保持 0，服务端视为未上报。</summary>
        private static void AttachLocation(Api.JoinRoomRequest request)
        {
            if (request == null || !ChangPai.Core.LocationService.HasLocation) return;
            request.Lat = ChangPai.Core.LocationService.Latitude;
            request.Lng = ChangPai.Core.LocationService.Longitude;
        }

        /// <summary>带上本次定位坐标；未取得定位时保持 0，服务端视为未上报。</summary>
        private static void AttachLocation(Api.MatchRoomRequest request)
        {
            if (request == null || !ChangPai.Core.LocationService.HasLocation) return;
            request.Lat = ChangPai.Core.LocationService.Latitude;
            request.Lng = ChangPai.Core.LocationService.Longitude;
        }
    }
}
