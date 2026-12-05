namespace ChangPai.Net
{
    /// <summary>
    /// 协议命令号（Envelope.cmd）。命令号仅用于自定义 WebSocket 信封路由，
    /// 每个命令号的消息体都使用 Assets/Protos 下最新 proto 生成的消息类型。
    /// </summary>
    public static class MessageIds
    {
        // 登录（auth.proto）
        public const uint LoginReq = 1001;
        public const uint LoginResp = 1002;

        // 大厅（auth.proto: GetProfile）
        public const uint LobbyInfoReq = 1101;
        public const uint LobbyInfoResp = 1102;

        // 房间（room.proto）
        public const uint CreateRoomReq = 1201;
        public const uint CreateRoomResp = 1202;
        public const uint JoinRoomReq = 1203;
        public const uint JoinRoomResp = 1204;
        public const uint LeaveRoomReq = 1205;
        public const uint LeaveRoomResp = 1206;
        public const uint LocationConfirmReq = 1207;

        // 牌局（game.proto）
        public const uint ReadyReq = 1301;
        public const uint PlayCardsReq = 1302;
        public const uint PassReq = 1304;
        public const uint DeclareBaoReq = 1305;
        public const uint VoiceReq = 1306;

        // 服务端推送（room.proto / game.proto）
        public const uint RoomStatePush = 2001;
        public const uint GameStartPush = 2002;
        public const uint LocationConflictPush = 2003;
        public const uint VoicePush = 2004;
        public const uint GameStatePush = 2005;
        public const uint GameResultPush = 2006;

        // 心跳（transport.proto）
        public const uint HeartbeatReq = 9001;
        public const uint HeartbeatResp = 9002;

        // 断线重连（transport.proto）
        public const uint ReconnectReq = 9003;
        public const uint ReconnectResp = 9004;

        /// <summary>是否是请求-响应型命令（需要回包）。</summary>
        public static bool IsRequest(uint cmd)
        {
            switch (cmd)
            {
                case LoginReq:
                case LobbyInfoReq:
                case CreateRoomReq:
                case JoinRoomReq:
                case LeaveRoomReq:
                case ReconnectReq:
                    return true;
                default:
                    return false;
            }
        }
    }
}
