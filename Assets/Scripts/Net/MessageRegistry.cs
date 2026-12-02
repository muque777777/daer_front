using System;
using System.Collections.Generic;
using ChangPai.Proto;
using Google.Protobuf;
using Google.Protobuf.Reflection;

namespace ChangPai.Net
{
    /// <summary>命令号 -> protobuf 解析器，供通用收包接口使用。</summary>
    public static class MessageRegistry
    {
        private static readonly Dictionary<uint, MessageParser> Parsers = new Dictionary<uint, MessageParser>
        {
            { MessageIds.LoginResp, LoginResp.Parser },
            { MessageIds.LobbyInfoResp, LobbyInfoResp.Parser },
            { MessageIds.CreateRoomResp, CreateRoomResp.Parser },
            { MessageIds.JoinRoomResp, JoinRoomResp.Parser },
            { MessageIds.LeaveRoomResp, LeaveRoomResp.Parser },
            { MessageIds.PlayCardsResp, PlayCardsResp.Parser },
            { MessageIds.RoomStatePush, RoomStatePush.Parser },
            { MessageIds.GameStartPush, GameStartPush.Parser },
            { MessageIds.ChatPush, ChatPush.Parser },
            { MessageIds.KickOutPush, KickOutPush.Parser },
            { MessageIds.HeartbeatResp, HeartbeatResp.Parser },
            { MessageIds.ReconnectResp, ReconnectResp.Parser },
        };

        public static bool TryGetParser(uint cmd, out MessageParser parser)
        {
            return Parsers.TryGetValue(cmd, out parser);
        }
    }
}
