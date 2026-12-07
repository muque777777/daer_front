using System;

namespace ChangPai.Net
{
    /// <summary>
    /// Nakama HTTP / WebSocket 的线上 JSON 结构（JsonUtility 使用）。
    /// 字段名必须与服务端协议保持一致，不要随意改名。
    /// PC 端 NakamaTransport 与微信小游戏端 WxNakamaTransport 共用。
    /// </summary>
    [Serializable]
    internal sealed class DeviceAuthRequest
    {
        public string id;
        public bool create;
    }

    [Serializable]
    internal sealed class NakamaSession
    {
        public string token;
        public string refresh_token;
        public string user_id;
        public string username;
        public bool created;
    }

    /// <summary>Nakama 会话刷新请求体（/v2/account/session/refresh）。</summary>
    [Serializable]
    internal sealed class RefreshSessionRequest
    {
        public string token;
    }

    [Serializable]
    internal sealed class JwtPayload
    {
        public string uid;
        public string usn;
    }

    [Serializable]
    internal sealed class NakamaError
    {
        public int code;
        public string message;
    }

    [Serializable]
    internal sealed class WsIncoming
    {
        public WsMatchData match_data;
        public NakamaError error;
    }

    [Serializable]
    internal sealed class WsMatchData
    {
        public string match_id;
        public long op_code;
        public string data;
    }

    [Serializable]
    internal sealed class WsMatchJoinEnvelope
    {
        public string cid;
        public WsMatchJoin match_join;
    }

    [Serializable]
    internal sealed class WsMatchJoin
    {
        public string match_id;
        public WsMatchMetadata metadata;
    }

    /// <summary>match_join 的 metadata：服务端用于位置相近检测（字符串经纬度）。</summary>
    [Serializable]
    internal sealed class WsMatchMetadata
    {
        public string lat;
        public string lng;
    }

    [Serializable]
    internal sealed class WsMatchLeaveEnvelope
    {
        public string cid;
        public WsMatchLeave match_leave;
    }

    [Serializable]
    internal sealed class WsMatchLeave
    {
        public string match_id;
    }

    [Serializable]
    internal sealed class WsMatchDataEnvelope
    {
        public string cid;
        public WsMatchDataSend match_data_send;
    }

    [Serializable]
    internal sealed class WsMatchDataSend
    {
        public string match_id;
        public long op_code;
        public string data;
        public bool reliable;
    }
}
