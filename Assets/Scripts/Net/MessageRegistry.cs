using System.Collections.Generic;
using Daer.Api;
using Google.Protobuf;

namespace ChangPai.Net
{
    /// <summary>命令号 -> 最新 proto 消息解析器，供通用收包接口使用。</summary>
    public static class MessageRegistry
    {
        private static readonly Dictionary<uint, MessageParser> Parsers = new Dictionary<uint, MessageParser>
        {
            { MessageIds.LoginResp, WechatLoginResponse.Parser },
            { MessageIds.LobbyInfoResp, GetProfileResponse.Parser },
            { MessageIds.CreateRoomResp, CreateRoomResponse.Parser },
            { MessageIds.JoinRoomResp, JoinRoomResponse.Parser },
            { MessageIds.LeaveRoomResp, DissolveRoomResponse.Parser },
            { MessageIds.RoomStatePush, RoomState.Parser },
            { MessageIds.GameStartPush, GameStartEvent.Parser },
            { MessageIds.LocationConflictPush, LocationConflictEvent.Parser },
            { MessageIds.VoicePush, VoiceEvent.Parser },
            { MessageIds.GameStatePush, GameState.Parser },
            { MessageIds.GameResultPush, GameResult.Parser },
            { MessageIds.VoteResultPush, DissolveVoteResult.Parser },
            { MessageIds.SessionResultPush, SessionResult.Parser },
            { MessageIds.LastSessionPush, SessionResult.Parser },
            { MessageIds.KickVoteResultPush, KickVoteResult.Parser },
            { MessageIds.VoiceRevokedPush, VoiceRevokedEvent.Parser },
            { MessageIds.HeartbeatResp, HeartbeatResp.Parser },
            { MessageIds.ReconnectResp, ReconnectResp.Parser },

            // 商城
            { MessageIds.ShopWalletResp, GetWalletResponse.Parser },
            { MessageIds.ShopProductsResp, ListShopProductsResponse.Parser },
            { MessageIds.ShopRechargeCreateResp, CreateRechargeOrderResponse.Parser },
            { MessageIds.ShopRechargeGetResp, GetRechargeOrderResponse.Parser },
            { MessageIds.ShopRechargeListResp, ListRechargeOrdersResponse.Parser },
            { MessageIds.ShopInventoryResp, ListInventoryResponse.Parser },
            { MessageIds.ShopItemPurchaseResp, PurchaseItemResponse.Parser },

            // 比赛
            { MessageIds.CompetitionListResp, ListCompetitionsResponse.Parser },
            { MessageIds.CompetitionCreateResp, CreateCompetitionResponse.Parser },
            { MessageIds.CompetitionDetailResp, GetCompetitionResponse.Parser },
            { MessageIds.CompetitionApplyResp, ApplyCompetitionResponse.Parser },
            { MessageIds.CompetitionReviewResp, ReviewCompetitionResponse.Parser },
            { MessageIds.CompetitionLeaveResp, LeaveCompetitionResponse.Parser },
            { MessageIds.CompetitionRemoveMemberResp, RemoveCompetitionMemberResponse.Parser },
            { MessageIds.CompetitionEndResp, EndCompetitionResponse.Parser },
            { MessageIds.CompetitionLeaderboardResp, CompetitionLeaderboardResponse.Parser },

            // 战绩
            { MessageIds.HistoryListResp, GameHistoryListResponse.Parser },
            { MessageIds.HistoryGetResp, GameHistoryGetResponse.Parser },
        };

        public static bool TryGetParser(uint cmd, out MessageParser parser)
        {
            return Parsers.TryGetValue(cmd, out parser);
        }
    }
}
