using System;
using System.Collections.Generic;
using ChangPai.Net;
using ChangPai.Proto;
using UnityEngine;

namespace ChangPai.Game
{
    /// <summary>
    /// 牌桌业务管理器：统一发送出牌/过牌/退出请求，接收并处理牌局推送与回包，
    /// 处理完成后通过事件把结果抛给界面，界面只负责显示与交互。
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

            GameNet.Resp<RoomStatePush>(MessageIds.RoomStatePush, push => SetRoom(push.Room));
            GameNet.Resp<GameStartPush>(MessageIds.GameStartPush, push => SetRoom(push.Room));
        }

        /// <summary>注销接收消息并清空缓存，由牌桌界面在销毁时调用。</summary>
        public static void Dispose()
        {
            if (!_initialized) return;
            _initialized = false;

            GameNet.Unregister(MessageIds.RoomStatePush);
            GameNet.Unregister(MessageIds.GameStartPush);

            Room = null;
            RoomUpdated = null;
            ActionFailed = null;
            LeftRoom = null;
        }

        /// <summary>写入并广播牌局状态（供推送与断线重连复用）。</summary>
        public static void SetRoom(RoomState room)
        {
            if (room == null) return;

            // 维护每张牌的归属座位（非序列化运行时映射）。
            var previous = Room;
            if (previous == null || previous.RoundIndex != room.RoundIndex)
            {
                room.ClearPlayed();
            }
            else
            {
                int prevCount = previous.TableCards.Count;
                int newCount = room.TableCards.Count;
                if (newCount < prevCount)
                {
                    // 服务器清空了桌面牌（换局/结算），直接重置。
                    room.ClearPlayed();
                }
                else if (newCount > prevCount)
                {
                    var previousIds = new HashSet<int>(previous.TableCards);
                    int count = newCount - prevCount;
                    // current_seat 表示“轮到的座位”：出牌后服务器会把它推进到下一位，
                    // 所以刚出牌的座位是旧状态里的 current_seat，而不是新状态里的。
                    int seat = previous.CurrentSeat;
                    int appended = 0;
                    for (int i = prevCount; i < newCount; i++)
                    {
                        room.AppendPlayed(seat, room.TableCards[i]);
                        appended++;
                        if (appended >= count) break;
                    }
                }
            }

            Room = room;
            PlayerData.PendingRoom = room;
            RoomUpdated?.Invoke(room);
        }

        /// <summary>出牌。</summary>
        public static void RequestPlayCards(IList<int> cardIds)
        {
            if (!GameNet.IsConnected)
            {
                Fail("未连接服务器");
                return;
            }

            var request = new PlayCardsReq();
            request.CardIds.AddRange(cardIds);

            GameNet.Req<PlayCardsResp>(MessageIds.PlayCardsReq, request, resp =>
            {
                if (resp.Result != 0)
                {
                    Fail(string.IsNullOrEmpty(resp.Message) ? "出牌失败" : resp.Message);
                    return;
                }

                SetRoom(resp.Room);
            }, Fail);
        }

        /// <summary>过牌。</summary>
        public static void RequestPass()
        {
            if (!GameNet.IsConnected)
            {
                Fail("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.PassReq, new PassReq());
        }

        /// <summary>退出房间，回包后抛 <see cref="LeftRoom"/>。</summary>
        public static void RequestLeaveRoom()
        {
            if (!GameNet.IsConnected)
            {
                LeftRoom?.Invoke();
                return;
            }

            GameNet.Req<LeaveRoomResp>(MessageIds.LeaveRoomReq, new LeaveRoomReq(),
                _ => LeftRoom?.Invoke(), _ => LeftRoom?.Invoke());
        }

        private static void Fail(string message)
        {
            Debug.LogWarning($"[Table] {message}");
            ActionFailed?.Invoke(message);
        }
    }
}
