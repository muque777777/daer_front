namespace ChangPai.Net
{
    /// <summary>
    /// 协议命令号。必须与 Assets/Protos/changpai.proto 中的注释和服务端保持一致。
    /// </summary>
    public static class MessageIds
    {
        // 登录
        public const uint LoginReq = 1001;
        public const uint LoginResp = 1002;

        // 大厅
        public const uint LobbyInfoReq = 1101;
        public const uint LobbyInfoResp = 1102;

        // 房间
        public const uint CreateRoomReq = 1201;
        public const uint CreateRoomResp = 1202;
        public const uint JoinRoomReq = 1203;
        public const uint JoinRoomResp = 1204;
        public const uint LeaveRoomReq = 1205;
        public const uint LeaveRoomResp = 1206;

        // 牌局
        public const uint ReadyReq = 1301;
        public const uint PlayCardsReq = 1302;
        public const uint PlayCardsResp = 1303;
        public const uint PassReq = 1304;
        public const uint ChatReq = 1305;

        // 服务端推送
        public const uint RoomStatePush = 2001;
        public const uint GameStartPush = 2002;
        public const uint ChatPush = 2003;
        public const uint KickOutPush = 2004;

        // 心跳
        public const uint HeartbeatReq = 9001;
        public const uint HeartbeatResp = 9002;

        // 断线重连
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
                case PlayCardsReq:
                case ReconnectReq:
                    return true;
                default:
                    return false;
            }
        }
    }
}
