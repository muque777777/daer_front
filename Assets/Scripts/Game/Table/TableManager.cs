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

        /// <summary>收到服务器推送的 GameStartEvent，此时才允许开始本局行牌。</summary>
        public static event Action<RoomState> GameStarted;

        /// <summary>收到位置相近冲突事件。</summary>
        public static event Action<Api.LocationConflictEvent> LocationConflict;

        /// <summary>收到快捷语音。</summary>
        public static event Action<Api.VoiceEvent> VoiceReceived;

        /// <summary>收到本局结算推送。</summary>
        public static event Action<Api.GameResult> GameResultReceived;

        /// <summary>收到一轮解散投票结束的通知。</summary>
        public static event Action<Api.DissolveVoteResult> VoteResultReceived;

        /// <summary>收到一轮踢人投票结束的通知。</summary>
        public static event Action<Api.KickVoteResult> KickVoteResultReceived;

        /// <summary>录音语音被服务端撤回（举报或审核不通过）。</summary>
        public static event Action<Api.VoiceRevokedEvent> VoiceRevokedReceived;

        /// <summary>收到场结算推送（一场打满或中途终止）。</summary>
        public static event Action<Api.SessionResult> SessionResultReceived;

        /// <summary>最近一场场结算缓存发生变化（推送或进房快照），供界面刷新「上场战绩」入口。</summary>
        public static event Action LastSessionUpdated;

        /// <summary>最近一场场结算；为空表示本场尚无战绩。</summary>
        public static Api.SessionResult LastSession { get; private set; }

        /// <summary>操作失败，参数为可直接展示的错误文案。</summary>
        public static event Action<string> ActionFailed;

        /// <summary>已退出房间。</summary>
        public static event Action LeftRoom;

        private static bool _initialized;
        // 记录本界面注册的处理器 token，销毁时只注销自己注册的，避免与大厅场景切换时的销毁顺序互相误删。
        private static readonly System.Collections.Generic.Dictionary<uint, int> Tokens =
            new System.Collections.Generic.Dictionary<uint, int>();

        /// <summary>是否已真正收到服务器推送的 GameStartEvent；未收到前不进入行牌阶段。</summary>
        private static bool _gameStarted;

        /// <summary>供界面换预制件（横竖屏）时沿用开局状态。</summary>
        public static bool IsGameStarted => _gameStarted;

        /// <summary>GameStartEvent 之前提前到达的牌局数据，收到开局事件后再应用。</summary>
        private static Api.GameState _pendingGameState;

        /// <summary>注册牌桌相关的接收消息，由牌桌界面在进入时调用。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            Tokens[MessageIds.RoomStatePush] = GameNet.Resp<Api.RoomState>(MessageIds.RoomStatePush, push =>
            {
                PrepareRoom(push.RoomId);
                // 只有行牌中的房间状态才视为已开局；等待/局间必须重新等 GameStartEvent
                if (push.Status != "playing")
                {
                    _gameStarted = false;
                    _pendingGameState = null;
                }
                Room = ProtoMapper.ToDomainRoom(push, Room);
                SetRoom(Room);
            });

            // 进房/同步房间：回包只带房间基础信息，玩家列表随后由 RoomStatePush 补齐
            Tokens[MessageIds.JoinRoomResp] = GameNet.Resp<Api.JoinRoomResponse>(MessageIds.JoinRoomResp, resp =>
            {
                PrepareRoom(resp.RoomId);
                if (resp.Status != "playing")
                {
                    _gameStarted = false;
                    _pendingGameState = null;
                }
                Room = ProtoMapper.ToDomainRoom(resp, Room);
                SetRoom(Room);
            }, message => Debug.LogWarning($"[Table] 加入房间失败: {message}"));

            Tokens[MessageIds.GameStartPush] = GameNet.Resp<Api.GameStartEvent>(MessageIds.GameStartPush, push =>
            {
                PrepareRoom(push.RoomId);
                _gameStarted = true;
                Room = ProtoMapper.ToDomainRoom(push, Room);
                if (Room != null)
                {
                    Room.MyCards.Clear();
                    Room.TableCards.Clear();
                    Room.TableCardFlips.Clear();
                    Room.LastDiscard.Clear();
                    Room.LastDiscardSeat = -1;
                    Room.LastCardIsDraw = false;
                    Room.ClearPlayed();
                }

                Debug.Log($"[Table] 收到 GameStartEvent：房间 {push.RoomId}，第 {push.CurrentRound} 局，{push.Players.Count} 名玩家");

                // 开局前提前到达的牌局数据，在收到开局事件后再应用
                if (_pendingGameState != null)
                {
                    Room = ProtoMapper.ApplyGameState(_pendingGameState, Room);
                    _pendingGameState = null;
                }

                GameStarted?.Invoke(Room);
                SetRoom(Room);
            });

            Tokens[MessageIds.GameStatePush] = GameNet.Resp<Api.GameState>(MessageIds.GameStatePush, push =>
            {
                // 严格等服务器推 GameStartEvent；没收到就先缓存，绝不提前开局
                if (!_gameStarted)
                {
                    if (push.Phase == "playing") _pendingGameState = push;
                    if (push.Phase != "finished")
                    {
                        Debug.Log("[Table] 尚未收到 GameStartEvent，已缓存 GameState，等待开局事件");
                        return;
                    }
                    // 结算推送（finished）即使晚于房间状态到达也必须应用，否则结算公示手牌会丢失。
                }

                PrepareRoom(push.RoomId);
                Room = ProtoMapper.ApplyGameState(push, Room);
                SetRoom(Room);
            });

            Tokens[MessageIds.LeaveRoomResp] = GameNet.Resp<Api.DissolveRoomResponse>(MessageIds.LeaveRoomResp,
                _ => LeftRoom?.Invoke(), _ => LeftRoom?.Invoke());

            Tokens[MessageIds.LocationConflictPush] = GameNet.Resp<Api.LocationConflictEvent>(MessageIds.LocationConflictPush,
                push => LocationConflict?.Invoke(push));

            Tokens[MessageIds.VoicePush] = GameNet.Resp<Api.VoiceEvent>(MessageIds.VoicePush,
                push => VoiceReceived?.Invoke(push));

            Tokens[MessageIds.GameResultPush] = GameNet.Resp<Api.GameResult>(MessageIds.GameResultPush,
                push => GameResultReceived?.Invoke(push),
                message => Debug.LogWarning($"[Table] 结算推送处理失败: {message}"));

            Tokens[MessageIds.VoteResultPush] = GameNet.Resp<Api.DissolveVoteResult>(MessageIds.VoteResultPush,
                push => VoteResultReceived?.Invoke(push),
                message => Debug.LogWarning($"[Table] 投票结果处理失败: {message}"));

            Tokens[MessageIds.KickVoteResultPush] = GameNet.Resp<Api.KickVoteResult>(MessageIds.KickVoteResultPush,
                push => KickVoteResultReceived?.Invoke(push),
                message => Debug.LogWarning($"[Table] 踢人投票结果处理失败: {message}"));

            Tokens[MessageIds.VoiceRevokedPush] = GameNet.Resp<Api.VoiceRevokedEvent>(MessageIds.VoiceRevokedPush,
                push => VoiceRevokedReceived?.Invoke(push),
                message => Debug.LogWarning($"[Table] 语音撤回处理失败: {message}"));

            Tokens[MessageIds.SessionResultPush] = GameNet.Resp<Api.SessionResult>(MessageIds.SessionResultPush,
                push =>
                {
                    LastSession = push;
                    SessionResultReceived?.Invoke(push);
                    LastSessionUpdated?.Invoke();
                },
                message => Debug.LogWarning($"[Table] 场结算处理失败: {message}"));

            // 进房/重连快照里的最近一场场结算：只缓存，不自动弹窗。
            Tokens[MessageIds.LastSessionPush] = GameNet.Resp<Api.SessionResult>(MessageIds.LastSessionPush,
                push =>
                {
                    LastSession = push;
                    LastSessionUpdated?.Invoke();
                },
                message => Debug.LogWarning($"[Table] 场结算快照处理失败: {message}"));

            if (NetworkManager.Exists) NetworkManager.Instance.WireError += OnWireError;
        }

        private static void OnWireError(int code, string message)
        {
            if (!string.IsNullOrEmpty(message)) ActionFailed?.Invoke(message);
        }

        /// <summary>注销接收消息并清空缓存，由牌桌界面在销毁时调用。</summary>
        public static void Dispose()
        {
            if (_initialized)
            {
                _initialized = false;

                if (NetworkManager.Exists) NetworkManager.Instance.WireError -= OnWireError;
            }

            foreach (var pair in Tokens)
                GameNet.Unregister(pair.Key, pair.Value);
            Tokens.Clear();

            Room = null;
            LastSession = null;
            RoomUpdated = null;
            GameStarted = null;
            LocationConflict = null;
            VoiceReceived = null;
            GameResultReceived = null;
            VoteResultReceived = null;
            KickVoteResultReceived = null;
            VoiceRevokedReceived = null;
            SessionResultReceived = null;
            LastSessionUpdated = null;
            ActionFailed = null;
            LeftRoom = null;
            _gameStarted = false;
            _pendingGameState = null;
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
            {
                Room = new RoomState { RoomId = id, TotalRounds = 1, RoundIndex = 1 };
                _gameStarted = false;
                _pendingGameState = null;
            }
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
