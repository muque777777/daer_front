using System;
using ChangPai.Net;
using ChangPai.Proto;
using UnityEngine;

namespace ChangPai.Game
{
    /// <summary>
    /// 大厅业务管理器：统一发送大厅请求、接收并处理回包与房间推送，
    /// 处理完成后通过事件把结果抛给界面，界面只负责显示与交互。
    /// </summary>
    public static class LobbyManager
    {
        /// <summary>最近一次大厅信息（玩家资料、公告、跑马灯）。</summary>
        public static LobbyInfoResp Info { get; private set; }

        /// <summary>最近一次房间状态。</summary>
        public static RoomState Room { get; private set; }

        /// <summary>大厅信息已刷新。</summary>
        public static event Action<LobbyInfoResp> InfoUpdated;

        /// <summary>房间状态已更新。</summary>
        public static event Action<RoomState> RoomUpdated;

        /// <summary>服务端通知开局。</summary>
        public static event Action<RoomState> GameStarted;

        /// <summary>创建房间成功。</summary>
        public static event Action<RoomState> RoomCreated;

        /// <summary>请求失败，参数为可直接展示的错误文案。</summary>
        public static event Action<string> RequestFailed;

        private static bool _initialized;

        /// <summary>注册大厅相关的接收消息，由大厅界面在进入时调用。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            GameNet.Resp<RoomStatePush>(MessageIds.RoomStatePush, OnRoomStatePush);
            GameNet.Resp<GameStartPush>(MessageIds.GameStartPush, OnGameStartPush);
        }

        /// <summary>注销接收消息并清空缓存，由大厅界面在销毁时调用。</summary>
        public static void Dispose()
        {
            if (!_initialized) return;
            _initialized = false;

            GameNet.Unregister(MessageIds.RoomStatePush);
            GameNet.Unregister(MessageIds.GameStartPush);

            Info = null;
            Room = null;
            InfoUpdated = null;
            RoomUpdated = null;
            GameStarted = null;
            RoomCreated = null;
            RequestFailed = null;
        }

        /// <summary>拉取大厅信息。</summary>
        public static void RequestLobbyInfo()
        {
            GameNet.Req<LobbyInfoResp>(MessageIds.LobbyInfoReq, new LobbyInfoReq(), OnLobbyInfo, Fail);
        }

        /// <summary>创建房间，成功后抛 <see cref="RoomCreated"/>。</summary>
        public static void CreateRoom(int baseScore, int rounds = 8)
        {
            if (!GameNet.IsConnected)
            {
                Fail("未连接服务器");
                return;
            }

            var request = new CreateRoomReq { BaseScore = baseScore, Rounds = rounds };
            GameNet.Req<CreateRoomResp>(MessageIds.CreateRoomReq, request, resp =>
            {
                if (resp.Result != 0)
                {
                    Fail(string.IsNullOrEmpty(resp.Message) ? "创建房间失败" : resp.Message);
                    return;
                }

                Room = resp.Room;
                PlayerData.PendingRoom = resp.Room;
                RoomCreated?.Invoke(resp.Room);
            }, Fail);
        }

        private static void OnLobbyInfo(LobbyInfoResp resp)
        {
            Info = resp;
            if (resp.Player != null) PlayerData.Apply(resp.Player);
            InfoUpdated?.Invoke(resp);
        }

        private static void OnRoomStatePush(RoomStatePush push)
        {
            if (push.Room == null) return;

            Room = push.Room;
            PlayerData.PendingRoom = push.Room;
            RoomUpdated?.Invoke(push.Room);
        }

        private static void OnGameStartPush(GameStartPush push)
        {
            if (push.Room == null) return;

            Room = push.Room;
            PlayerData.PendingRoom = push.Room;
            GameStarted?.Invoke(push.Room);
        }

        private static void Fail(string message)
        {
            Debug.LogWarning($"[Lobby] {message}");
            RequestFailed?.Invoke(message);
        }
    }
}
