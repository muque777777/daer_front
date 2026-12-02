using System.Collections.Generic;

namespace ChangPai.Proto
{
    /// <summary>
    /// RoomState 的运行时扩展：用于记录每张牌的归属座位。
    /// protobuf 的 TableCards 只存牌 Id 列表，本类通过扩展方法 + 静态字典维护归属。
    /// 由 TableManager / TableController 在收到 RoomStatePush 或演示出牌时维护。
    /// </summary>
    public static class RoomStateRuntimeExtensions
    {
        /// <summary>每个 RoomState 实例的卡片归属映射：CardId → Seat(0~3)。</summary>
        private static readonly Dictionary<RoomState, Dictionary<int, int>> _mapPerRoom =
            new Dictionary<RoomState, Dictionary<int, int>>();

        /// <summary>取/创建该 room 的归属映射。</summary>
        public static Dictionary<int, int> GetPlayedSeatMap(this RoomState room)
        {
            if (room == null) return null;
            if (!_mapPerRoom.TryGetValue(room, out var dict))
            {
                dict = new Dictionary<int, int>();
                _mapPerRoom[room] = dict;
            }
            return dict;
        }

        /// <summary>向归属映射追加若干张牌。</summary>
        public static void AppendPlayed(this RoomState room, int seat, params int[] cardIds)
        {
            if (room == null || cardIds == null || cardIds.Length == 0) return;
            var dict = room.GetPlayedSeatMap();
            for (int i = 0; i < cardIds.Length; i++)
            {
                if (cardIds[i] > 0) dict[cardIds[i]] = seat;
            }
        }

        /// <summary>IEnumerable 版本：方便 TableController 直接传 ids 列表。</summary>
        public static void AppendPlayed(this RoomState room, int seat, IEnumerable<int> cardIds)
        {
            if (room == null || cardIds == null) return;
            var dict = room.GetPlayedSeatMap();
            foreach (var id in cardIds)
            {
                if (id > 0) dict[id] = seat;
            }
        }

        /// <summary>清除归属映射（换局时调用）。</summary>
        public static void ClearPlayed(this RoomState room)
        {
            if (room == null) return;
            _mapPerRoom.Remove(room);
        }
    }
}
