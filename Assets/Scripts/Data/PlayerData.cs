using System;
using ChangPai.Proto;

namespace ChangPai
{
    /// <summary>玩家运行时数据（登录后写入，跨场景保留）。</summary>
    public static class PlayerData
    {
        public static PlayerInfo Info { get; private set; }
        public static string Token { get; private set; }
        public static long PlayerId { get; private set; }

        /// <summary>进入牌桌时携带的房间状态（断线重连/创建房间成功后写入）。</summary>
        public static RoomState PendingRoom;

        /// <summary>通过分享邀请链接启动时携带的房间号；进入大厅后消费一次。</summary>
        public static string PendingInviteRoomId = string.Empty;

        public static event Action Changed;

        public static bool HasProfile => Info != null;

        public static string Nickname => Info?.Nickname ?? "未登录";

        /// <summary>微信头像地址（未登录或未获取到时为空）。</summary>
        public static string AvatarUrl => Info?.AvatarUrl ?? string.Empty;

        public static void Apply(PlayerInfo info)
        {
            if (info == null) return;
            Info = info;
            PlayerId = info.PlayerId;
            Changed?.Invoke();
        }

        public static void SetSession(string token, long playerId)
        {
            Token = token;
            PlayerId = playerId;
        }

        public static void SetGold(long gold)
        {
            if (Info == null) return;
            Info.Gold = gold;
            Changed?.Invoke();
        }

        public static void SetDiamond(long diamond)
        {
            if (Info == null) return;
            Info.Diamond = diamond;
            Changed?.Invoke();
        }

        public static void Clear()
        {
            Info = null;
            Token = null;
            PlayerId = 0;
            PendingRoom = null;
            PendingInviteRoomId = string.Empty;
            Changed?.Invoke();
        }
    }
}
