using System;
using ChangPai.Net;
using ChangPai.Proto;
using Api = Daer.Api;
using UnityEngine;

namespace ChangPai.Game
{
    /// <summary>
    /// 大厅回包管理器：注册大厅资料/创建房间/房间推送的 Resp 处理器，
    /// 转换为界面视图模型后通过事件抛给大厅界面。发送请调用 <see cref="LobbyReq"/>。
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

        /// <summary>加入房间成功（含房内每个玩家的经纬度）。</summary>
        public static event Action<RoomState> RoomJoined;

        /// <summary>请求失败，参数为可直接展示的错误文案。</summary>
        public static event Action<string> RequestFailed;

        private static bool _initialized;
        // 记录本界面注册的处理器 token，销毁时只注销自己注册的，避免误删牌桌刚注册的同命令处理器。
        private static readonly System.Collections.Generic.Dictionary<uint, int> Tokens =
            new System.Collections.Generic.Dictionary<uint, int>();

        /// <summary>注册大厅相关的接收消息，由大厅界面在进入时调用。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            Tokens[MessageIds.LobbyInfoResp] =
                GameNet.Resp<Api.GetProfileResponse>(MessageIds.LobbyInfoResp, OnLobbyProfile, Fail);
            Tokens[MessageIds.CreateRoomResp] =
                GameNet.Resp<Api.CreateRoomResponse>(MessageIds.CreateRoomResp, OnCreateRoomResponse, Fail);
            Tokens[MessageIds.JoinRoomResp] =
                GameNet.Resp<Api.JoinRoomResponse>(MessageIds.JoinRoomResp, OnJoinRoomResponse, Fail);
            Tokens[MessageIds.RoomStatePush] =
                GameNet.Resp<Api.RoomState>(MessageIds.RoomStatePush, OnRoomStatePush);
            Tokens[MessageIds.GameStartPush] =
                GameNet.Resp<Api.GameStartEvent>(MessageIds.GameStartPush, OnGameStartPush);

            if (NetworkManager.Exists) NetworkManager.Instance.WireError += OnWireError;
        }

        private static void OnWireError(int code, string message)
        {
            if (!string.IsNullOrEmpty(message)) RequestFailed?.Invoke(message);
        }

        /// <summary>注销接收消息并清空缓存，由大厅界面在销毁时调用。</summary>
        public static void Dispose()
        {
            if (!_initialized) return;
            _initialized = false;

            foreach (var pair in Tokens)
                GameNet.Unregister(pair.Key, pair.Value);
            Tokens.Clear();

            if (NetworkManager.Exists) NetworkManager.Instance.WireError -= OnWireError;

            Info = null;
            Room = null;
            InfoUpdated = null;
            RoomUpdated = null;
            GameStarted = null;
            RoomCreated = null;
            RoomJoined = null;
            RequestFailed = null;
        }

        private static void OnCreateRoomResponse(Api.CreateRoomResponse resp)
        {
            int baseScore = resp.Rules != null && resp.Rules.BaseScore > 0
                ? resp.Rules.BaseScore
                : LobbyReq.PendingBaseScore;
            int state = resp.Status == "playing" ? 2 : resp.Status == "between_rounds" ? 3 : 1;

            // 创建成功后只进入等待房间，不本地伪造玩家；房间与玩家列表以服务端推送为准
            var room = new RoomState
            {
                RoomId = ProtoMapper.ParseRoomId(resp.RoomId),
                BaseScore = baseScore,
                RoundIndex = 1,
                TotalRounds = Math.Max(1, LobbyReq.PendingRounds),
                State = state,
                CurrentSeat = -1,
                CountdownMs = 0,
                Pot = 0,
            };

            Room = room;
            PlayerData.PendingRoom = room;
            RoomCreated?.Invoke(room);
        }

        private static void OnJoinRoomResponse(Api.JoinRoomResponse resp)
        {
            var room = ProtoMapper.ToDomainRoom(resp, Room);
            room.RoundIndex = Math.Max(1, room.RoundIndex);
            room.TotalRounds = Math.Max(1, room.TotalRounds);

            Room = room;
            PlayerData.PendingRoom = room;
            RoomJoined?.Invoke(room);
        }

        private static void OnLobbyProfile(Api.GetProfileResponse resp)
        {
            var info = new LobbyInfoResp
            {
                Player = ProtoMapper.ToPlayer(resp, PlayerData.Info),
                Notice = "欢迎来到长牌！",
                Marquee = "恭喜 玩家*** 在常德跑胡子中级场胡牌 +6000 豆",
                Version = "1.0.0",
            };

            info.HotRooms.Add(new RoomInfo { RoomId = 10001, Title = "初级场", BaseScore = 200, PlayerCount = 2, MaxPlayer = 4, Status = 0 });
            info.HotRooms.Add(new RoomInfo { RoomId = 10002, Title = "中级场", BaseScore = 1200, PlayerCount = 3, MaxPlayer = 4, Status = 0 });
            info.HotRooms.Add(new RoomInfo { RoomId = 10003, Title = "高级场", BaseScore = 5000, PlayerCount = 1, MaxPlayer = 4, Status = 0 });

            Info = info;
            if (info.Player != null) PlayerData.Apply(info.Player);
            InfoUpdated?.Invoke(info);
        }

        private static void OnRoomStatePush(Api.RoomState push)
        {
            Room = ProtoMapper.ToDomainRoom(push, Room);
            PlayerData.PendingRoom = Room;
            RoomUpdated?.Invoke(Room);
        }

        private static void OnGameStartPush(Api.GameStartEvent push)
        {
            Room = ProtoMapper.ToDomainRoom(push, Room);
            PlayerData.PendingRoom = Room;
            GameStarted?.Invoke(Room);
        }

        private static void Fail(string message)
        {
            Debug.LogWarning($"[Lobby] {message}");
            RequestFailed?.Invoke(message);
        }
    }
}
