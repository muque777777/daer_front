using System;
using Api = Daer.Api;

namespace ChangPai.Net
{
    /// <summary>比赛 RPC：列表、创建、详情、申请、审批、退出、移除、结束与排行榜。</summary>
    public static class CompetitionReq
    {
        public static void List(Action<Api.ListCompetitionsResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionListReq, new Api.ListCompetitionsRequest(), onSuccess, onError);
        }

        public static void Create(Action<Api.CreateCompetitionResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionCreateReq, new Api.CreateCompetitionRequest(), onSuccess, onError);
        }

        public static void Detail(string competitionId, Action<Api.GetCompetitionResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionDetailReq, new Api.GetCompetitionRequest { CompetitionId = competitionId }, onSuccess, onError);
        }

        public static void Apply(string competitionId, Action<Api.ApplyCompetitionResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionApplyReq, new Api.ApplyCompetitionRequest { CompetitionId = competitionId }, onSuccess, onError);
        }

        public static void Review(string competitionId, string userId, bool approve, Action<Api.ReviewCompetitionResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionReviewReq, new Api.ReviewCompetitionRequest
            {
                CompetitionId = competitionId,
                UserId = userId,
                Approve = approve,
            }, onSuccess, onError);
        }

        public static void Leave(string competitionId, Action<Api.LeaveCompetitionResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionLeaveReq, new Api.LeaveCompetitionRequest { CompetitionId = competitionId }, onSuccess, onError);
        }

        public static void RemoveMember(string competitionId, string userId, Action<Api.RemoveCompetitionMemberResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionRemoveMemberReq, new Api.RemoveCompetitionMemberRequest
            {
                CompetitionId = competitionId,
                UserId = userId,
            }, onSuccess, onError);
        }

        public static void End(string competitionId, Action<Api.EndCompetitionResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionEndReq, new Api.EndCompetitionRequest { CompetitionId = competitionId }, onSuccess, onError);
        }

        public static void Leaderboard(string competitionId, Action<Api.CompetitionLeaderboardResponse> onSuccess, Action<string> onError = null)
        {
            GameNet.Req(MessageIds.CompetitionLeaderboardReq, new Api.CompetitionLeaderboardRequest
            {
                CompetitionId = competitionId,
            }, onSuccess, onError);
        }
    }
}
