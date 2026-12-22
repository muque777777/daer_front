namespace ChangPai.Net
{
    /// <summary>
    /// 协议命令号（Envelope.cmd）。命令号仅用于自定义 WebSocket 信封路由，
    /// 每个命令号的消息体都使用 Assets/Protos 下最新 proto 生成的消息类型。
    /// </summary>
    public static class MessageIds
    {
        // 登录（auth.proto）
        public const uint LoginReq = 1001;
        public const uint LoginResp = 1002;

        // 大厅（auth.proto: GetProfile）
        public const uint LobbyInfoReq = 1101;
        public const uint LobbyInfoResp = 1102;

        // 房间（room.proto）
        public const uint CreateRoomReq = 1201;
        public const uint CreateRoomResp = 1202;
        public const uint JoinRoomReq = 1203;
        public const uint JoinRoomResp = 1204;
        public const uint LeaveRoomReq = 1205;
        public const uint LeaveRoomResp = 1206;
        public const uint LocationConfirmReq = 1207;
        public const uint DissolveRoomReq = 1208;
        public const uint VoteDissolveReq = 1209;
        public const uint MatchRoomReq = 1210;
        /// <summary>换桌：匹配房重新进入匹配池（排除原房间）。</summary>
        public const uint ChangeTableReq = 1211;
        /// <summary>等待阶段发起/参与踢人投票。</summary>
        public const uint VoteKickReq = 1212;

        // 牌局（game.proto）
        public const uint ReadyReq = 1301;
        public const uint PlayCardsReq = 1302;
        public const uint PassReq = 1304;
        public const uint DeclareBaoReq = 1305;
        public const uint VoiceReq = 1306;
        public const uint ClaimChiReq = 1307;
        public const uint ClaimPengReq = 1308;
        public const uint ClaimZhaoReq = 1309;
        public const uint ClaimHuReq = 1310;
        public const uint SelfDrawWinReq = 1311;
        public const uint DeclareQuadReq = 1312;

        // 服务端推送（room.proto / game.proto）
        public const uint RoomStatePush = 2001;
        public const uint GameStartPush = 2002;
        public const uint LocationConflictPush = 2003;
        public const uint VoicePush = 2004;
        public const uint GameStatePush = 2005;
        public const uint GameResultPush = 2006;
        public const uint VoteResultPush = 2007;
        public const uint SessionResultPush = 2008;
        /// <summary>进房快照里携带的最近一场场结算（只用于回看，不自动弹窗）。</summary>
        public const uint LastSessionPush = 2009;
        /// <summary>踢人投票结束（通过或拒绝）。</summary>
        public const uint KickVoteResultPush = 2010;
        /// <summary>录音语音被撤回（举报或审核不通过）。</summary>
        public const uint VoiceRevokedPush = 2011;

        // 商城 / 钻石 / 充值（shop.proto）
        public const uint ShopWalletReq = 3101;
        public const uint ShopWalletResp = 3102;
        public const uint ShopProductsReq = 3103;
        public const uint ShopProductsResp = 3104;
        public const uint ShopRechargeCreateReq = 3105;
        public const uint ShopRechargeCreateResp = 3106;
        public const uint ShopRechargeGetReq = 3107;
        public const uint ShopRechargeGetResp = 3108;
        public const uint ShopRechargeListReq = 3109;
        public const uint ShopRechargeListResp = 3110;
        public const uint ShopInventoryReq = 3111;
        public const uint ShopInventoryResp = 3112;
        public const uint ShopItemPurchaseReq = 3113;
        public const uint ShopItemPurchaseResp = 3114;

        // 比赛（competition.proto）
        public const uint CompetitionListReq = 3201;
        public const uint CompetitionListResp = 3202;
        public const uint CompetitionCreateReq = 3203;
        public const uint CompetitionCreateResp = 3204;
        public const uint CompetitionDetailReq = 3205;
        public const uint CompetitionDetailResp = 3206;
        public const uint CompetitionApplyReq = 3207;
        public const uint CompetitionApplyResp = 3208;
        public const uint CompetitionReviewReq = 3209;
        public const uint CompetitionReviewResp = 3210;
        public const uint CompetitionLeaveReq = 3211;
        public const uint CompetitionLeaveResp = 3212;
        public const uint CompetitionRemoveMemberReq = 3213;
        public const uint CompetitionRemoveMemberResp = 3214;
        public const uint CompetitionEndReq = 3215;
        public const uint CompetitionEndResp = 3216;
        public const uint CompetitionLeaderboardReq = 3217;
        public const uint CompetitionLeaderboardResp = 3218;

        // 牌局历史（history.proto）
        public const uint HistoryListReq = 3301;
        public const uint HistoryListResp = 3302;
        public const uint HistoryGetReq = 3303;
        public const uint HistoryGetResp = 3304;

        // 心跳（transport.proto）
        public const uint HeartbeatReq = 9001;
        public const uint HeartbeatResp = 9002;

        // 断线重连（transport.proto）
        public const uint ReconnectReq = 9003;
        public const uint ReconnectResp = 9004;

        /// <summary>是否是请求-响应型命令（需要回包）。</summary>
        public static bool IsRequest(uint cmd)
        {
            switch (cmd)
            {
                case LoginReq:
                case LobbyInfoReq:
                case CreateRoomReq:
                case JoinRoomReq:
                case LeaveRoomReq:
                case ReconnectReq:
                    return true;
                default:
                    return false;
            }
        }
    }
}
