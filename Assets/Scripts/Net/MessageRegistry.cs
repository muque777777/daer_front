using System.Collections.Generic;
using Daer.Api;
using Google.Protobuf;

namespace ChangPai.Net
{
    /// <summary>命令号 -> 最新 proto 消息解析器，供通用收包接口使用。</summary>
    public static class MessageRegistry
    {
        private static readonly Dictionary<uint, MessageParser> Parsers = new Dictionary<uint, MessageParser>
        {
            { MessageIds.LoginResp, WechatLoginResponse.Parser },
            { MessageIds.LobbyInfoResp, GetProfileResponse.Parser },
            { MessageIds.CreateRoomResp, CreateRoomResponse.Parser },
            { MessageIds.JoinRoomResp, JoinRoomResponse.Parser },
            { MessageIds.LeaveRoomResp, DissolveRoomResponse.Parser },
            { MessageIds.RoomStatePush, RoomState.Parser },
            { MessageIds.GameStartPush, GameStartEvent.Parser },
            { MessageIds.LocationConflictPush, LocationConflictEvent.Parser },
            { MessageIds.VoicePush, VoiceEvent.Parser },
            { MessageIds.GameStatePush, GameState.Parser },
            { MessageIds.GameResultPush, GameResult.Parser },
            { MessageIds.HeartbeatResp, HeartbeatResp.Parser },
            { MessageIds.ReconnectResp, ReconnectResp.Parser },
        };

        public static bool TryGetParser(uint cmd, out MessageParser parser)
        {
            return Parsers.TryGetValue(cmd, out parser);
        }
    }
}
