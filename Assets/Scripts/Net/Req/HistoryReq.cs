using System;
using Api = Daer.Api;

namespace ChangPai.Net
{
    /// <summary>牌局历史 RPC：列表与单局详情。</summary>
    public static class HistoryReq
    {
        public static void List(int limit, string cursor, long startMs, long endMs, string competitionId,
            Action<Api.GameHistoryListResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.HistoryListReq, new Api.GameHistoryListRequest
            {
                Limit = limit,
                Cursor = cursor ?? string.Empty,
                StartMs = startMs,
                EndMs = endMs,
                CompetitionId = competitionId ?? string.Empty,
            }, onSuccess, onError);
        }

        public static void Get(string roundId, Action<Api.GameHistoryGetResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.HistoryGetReq, new Api.GameHistoryGetRequest { RoundId = roundId }, onSuccess, onError);
        }
    }
}
