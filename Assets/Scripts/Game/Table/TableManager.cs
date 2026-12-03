using System;
using ChangPai.Net;
using ChangPai.Proto;
using Api = Daer.Api;
using UnityEngine;

namespace ChangPai.Game
{
    /// <summary>
    /// 牌桌回包管理器：注册房间/牌局推送与退房回包的 Resp 处理器，
    /// 转换为界面视图模型后通过事件通知界面。发送请调用 <see cref="TableReq"/>。
    /// </summary>
    public static class TableManager
    {
        /// <summary>当前牌局状态（已由管理器处理好）。</summary>
        public static RoomState Room { get; private set; }

        /// <summary>牌局数据已更新。</summary>
        public static event Action<RoomState> RoomUpdated;

        /// <summary>操作失败，参数为可直接展示的错误文案。</summary>
        public static event Action<string> ActionFailed;

        /// <summary>已退出房间。</summary>
        public static event Action LeftRoom;

        private static bool _initialized;

        /// <summary>注册牌桌相关的接收消息，由牌桌界面在进入时调用。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            GameNet.Resp<Api.RoomState>(MessageIds.RoomStatePush, push =>
            {
                PrepareRoom(push.RoomId);
                Room = ProtoMapper.ToDomainRoom(push, Room);
                SetRoom(Room);
            });

            GameNet.Resp<Api.GameStartEvent>(MessageIds.GameStartPush, push =>
            {
                PrepareRoom(push.RoomId);
                Room = ProtoMapper.ToDomainRoom(push, Room);
                if (Room != null)
                {
                    Room.MyCards.Clear();
                    Room.TableCards.Clear();
                    Room.ClearPlayed();
                }
                SetRoom(Room);
            });

            GameNet.Resp<Api.GameState>(MessageIds.GameStatePush, push =>
            {
                PrepareRoom(push.RoomId);
                Room = ProtoMapper.ApplyGameState(push, Room);
                SetRoom(Room);
            });

            GameNet.Resp<Api.DissolveRoomResponse>(MessageIds.LeaveRoomResp,
                _ => LeftRoom?.Invoke(), _ => LeftRoom?.Invoke());
        }

        /// <summary>注销接收消息并清空缓存，由牌桌界面在销毁时调用。</summary>
        public static void Dispose()
        {
            if (!_initialized) return;
            _initialized = false;

            GameNet.Unregister(MessageIds.RoomStatePush);
            GameNet.Unregister(MessageIds.GameStartPush);
            GameNet.Unregister(MessageIds.GameStatePush);
            GameNet.Unregister(MessageIds.LeaveRoomResp);

            Room = null;
            RoomUpdated = null;
            ActionFailed = null;
            LeftRoom = null;
        }

        /// <summary>写入并广播牌局状态（供推送与断线重连复用）。</summary>
        public static void SetRoom(RoomState room)
        {
            if (room == null) return;
            Room = room;
            PlayerData.PendingRoom = room;
            RoomUpdated?.Invoke(room);
        }

        private static void PrepareRoom(string roomId)
        {
            int id = ProtoMapper.ParseRoomId(roomId);
            if (Room == null || Room.RoomId != id)
                Room = new RoomState { RoomId = id, TotalRounds = 1, RoundIndex = 1 };
        }

        /// <summary>未连接时本地直接退出房间（与已连接的退房回包表现一致）。</summary>
        public static void LeaveRoomLocally()
        {
            LeftRoom?.Invoke();
        }

        private static void Fail(string message)
        {
            Debug.LogWarning($"[Table] {message}");
            ActionFailed?.Invoke(message);
        }
    }
}
