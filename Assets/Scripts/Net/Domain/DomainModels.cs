using System.Collections.Generic;

namespace ChangPai.Proto
{
    // 说明：
    // 网络层已经全部改用 Assets/Protos 下最新的 proto（命名空间 Daer.Api）。
    // 这里保留的是一层“界面视图模型”（普通 C# 类），字段名与旧界面代码保持一致，
    // 由 ProtoMapper 在 Daer.Api 协议对象与本层之间做转换，界面代码无需改动。

    public enum LoginType
    {
        Unknown = 0,
        Account = 1,
        Guest = 2,
        Wechat = 3,
    }

    /// <summary>玩家资料视图模型。</summary>
    public sealed class PlayerInfo
    {
        public long PlayerId;
        public string Nickname = string.Empty;
        /// <summary>微信头像地址（用于大厅顶栏等展示）。</summary>
        public string AvatarUrl = string.Empty;
        public int Level = 1;
        public int Star = 1;
        public long Gold;
        public long Diamond;
        public int WinCount;
        public int LoseCount;
    }

    /// <summary>牌面视图模型：Id 为界面内部唯一编号，Rank=1~10，Suit=0 小写 / 1 大写。</summary>
    public sealed class CardInfo
    {
        public int Id;
        public int Rank;
        public int Suit;
        public bool Wild;
    }

    /// <summary>副露（碰/坎/招/垅/吃）视图模型。</summary>
    public sealed class MeldInfo
    {
        public int Kind;
        /// <summary>副露来源座位：碰/吃/招取走他家牌时为该家座位；坎/垅、比牌整列为 -1。</summary>
        public int FromSeat = -1;
        public readonly List<CardInfo> Cards = new List<CardInfo>();
    }

    /// <summary>一种吃法：两张手牌 + 可选的比牌整列。</summary>
    public sealed class ChiOptionInfo
    {
        public CardInfo First;
        public CardInfo Second;
        public readonly List<List<CardInfo>> CompareOptions = new List<List<CardInfo>>();
    }

    /// <summary>当前可执行的响应操作（来自 GameState.claim_options）。</summary>
    public sealed class ClaimOptionsInfo
    {
        public bool CanHu;
        public bool CanPeng;
        public bool CanZhao;
        public bool CanChi;
        public bool MustClaim;
        public readonly List<ChiOptionInfo> ChiOptions = new List<ChiOptionInfo>();

        public bool Any => CanHu || CanPeng || CanZhao || CanChi;
    }

    /// <summary>服务端推荐的下一步操作。</summary>
    public sealed class RecommendationInfo
    {
        public string Action = string.Empty;
        public CardInfo Card;
        public readonly List<CardInfo> Cards = new List<CardInfo>();
        public readonly List<CardInfo> CompareCards = new List<CardInfo>();
        public string Reason = string.Empty;
        public int Score;
    }

    /// <summary>座位视图模型。</summary>
    public sealed class SeatInfo
    {
        public int Seat;
        public long PlayerId;
        public string Nickname = string.Empty;
        /// <summary>座位头像地址（服务端下发，可能为空；为空时展示占位图）。</summary>
        public string AvatarUrl = string.Empty;
        public long Gold;
        public int Score;
        public bool Ready;
        public bool Online = true;
        public int CardCount;
        public bool IsDealer;
        public bool Out;
        public int ZhaoCount;
        public readonly List<MeldInfo> Melds = new List<MeldInfo>();
        /// <summary>本局结束（phase=finished）时服务端公示的剩余手牌；行牌中为空。</summary>
        public readonly List<CardInfo> Hand = new List<CardInfo>();
        /// <summary>最近上报的定位纬度（gcj02）；0 表示未授权定位。</summary>
        public double Latitude;
        /// <summary>最近上报的定位经度（gcj02）。</summary>
        public double Longitude;
        /// <summary>服务端用户 id（定位冲突按字符串 id 匹配）。</summary>
        public string UserId = string.Empty;
        /// <summary>位置相近冲突中是否已点「确认继续」。</summary>
        public bool LocationConfirmed;
        /// <summary>本局是否已声明爆牌。</summary>
        public bool Bao;
        /// <summary>本轮声明阶段是否已响应（爆牌或过）。</summary>
        public bool DeclareResponded;
        /// <summary>是否处于托管状态。</summary>
        public bool Trustee;
        /// <summary>匹配房中已主动退出但保留座位，本场由服务端普通托管代打。</summary>
        public bool Left;
    }

    /// <summary>两个座位的位置相近冲突（无向）。</summary>
    public sealed class LocationConflictPair
    {
        public string UserIdA = string.Empty;
        public string UserIdB = string.Empty;
    }

    /// <summary>冲突参与者坐标（服务端只下发冲突者）。</summary>
    public sealed class PlayerLocationInfo
    {
        public string UserId = string.Empty;
        public double Latitude;
        public double Longitude;
    }

    /// <summary>行牌中的解散投票状态。</summary>
    public sealed class DissolveVoteInfo
    {
        public int InitiatorSeat;
        public readonly List<int> AgreeSeats = new List<int>();
        public readonly List<int> PendingSeats = new List<int>();
    }

    /// <summary>等待阶段的踢人投票状态；目标玩家没有投票权。</summary>
    public sealed class KickVoteInfo
    {
        public int InitiatorSeat;
        public int TargetSeat;
        public string TargetUserId = string.Empty;
        public readonly List<int> AgreeSeats = new List<int>();
        public readonly List<int> PendingSeats = new List<int>();
    }

    /// <summary>牌桌/房间视图模型。</summary>
    public sealed class RoomState
    {
        public long RoomId;
        /// <summary>房主 user_id；只有房主可以发起解散。</summary>
        public string OwnerId = string.Empty;
        public string CompetitionId = string.Empty;
        public int BaseScore;
        public int RoundIndex = 1;
        public int TotalRounds;
        public int State;
        /// <summary>是否为 3 人匹配房（无房主）。</summary>
        public bool Matchmaking;
        /// <summary>是否为训练房（1 真人 + 2 机器人）。</summary>
        public bool Training;
        public int CurrentSeat;
        public int CountdownMs;
        /// <summary>匹配场结算后的等待截止时间（Unix 毫秒），0 表示未计时；到点服务端解散房间。</summary>
        public long WaitDeadlineMs;
        public long Pot;

        /// <summary>服务端阶段：playing / claiming / finished。</summary>
        public string Phase = string.Empty;
        public int WallRemain;
        public int DealerSeat = -1;
        public int LastDiscardSeat = -1;
        public bool LastCardIsDraw;
        public readonly List<CardInfo> LastDiscard = new List<CardInfo>();
        public string RulesText = string.Empty;

        public readonly List<SeatInfo> Seats = new List<SeatInfo>();
        public readonly List<CardInfo> MyCards = new List<CardInfo>();
        public readonly List<int> TableCards = new List<int>();
        /// <summary>牌河里每张牌是否为「翻牌自动过」；键为 TableCards 中的牌 Id，缺省表示主动打出。</summary>
        public readonly Dictionary<int, bool> TableCardFlips = new Dictionary<int, bool>();

        /// <summary>位置相近但尚未确认的在线玩家数；&gt;0 时不能开局。</summary>
        public int LocationConfirmPending;
        /// <summary>位置相近的座位对（无向）。</summary>
        public readonly List<LocationConflictPair> LocationConflicts = new List<LocationConflictPair>();
        /// <summary>冲突参与者坐标，供确认弹窗展示大致位置。</summary>
        public readonly List<PlayerLocationInfo> ConflictLocations = new List<PlayerLocationInfo>();
        /// <summary>房间内所有已上报定位的玩家坐标（无论是否位置相近），供距离展示使用。</summary>
        public readonly List<PlayerLocationInfo> Locations = new List<PlayerLocationInfo>();

        /// <summary>是否处于爆牌声明阶段。</summary>
        public bool Declaring;
        /// <summary>自己当前是否可以先爆牌。</summary>
        public bool SelfCanDeclareBao;
        /// <summary>自己当前是否可以起手特殊胡（黑开等）。</summary>
        public bool SelfCanSpecialWin;
        /// <summary>本次声明截止时间（客户端本地毫秒时间戳）。</summary>
        public long DeclareDeadlineMs;
        /// <summary>当前阶段的服务端截止时间（Unix 毫秒）；0 表示不限时。</summary>
        public long DeadlineAtMs;
        /// <summary>当前可执行的响应操作。</summary>
        public ClaimOptionsInfo ClaimOptions = new ClaimOptionsInfo();
        /// <summary>服务端推荐操作；null 表示没有推荐。</summary>
        public RecommendationInfo Recommendation;
        /// <summary>当前可以提/垅的牌。</summary>
        public readonly List<CardInfo> SelfQuadCards = new List<CardInfo>();
        /// <summary>翻牌后是否需要本家确认出牌。</summary>
        public bool DrawAckRequired;
        /// <summary>本局结算序号（血战多次胡时用于去重）。</summary>
        public int ResultSeq;

        /// <summary>行牌中的解散投票；null 表示没有进行中的投票。</summary>
        public DissolveVoteInfo DissolveVote;
        /// <summary>等待阶段的踢人投票；null 表示没有进行中的投票。</summary>
        public KickVoteInfo KickVote;
        /// <summary>下一轮解散投票最早可发起时间（Unix 毫秒）；0 表示可立即发起。</summary>
        public long VoteCooldownUntilMs;
    }

    /// <summary>大厅推荐房间。</summary>
    public sealed class RoomInfo
    {
        public long RoomId;
        public string Title = string.Empty;
        public int BaseScore;
        public int PlayerCount;
        public int MaxPlayer;
        public int Status;
    }

    /// <summary>大厅信息视图模型。</summary>
    public sealed class LobbyInfoResp
    {
        public PlayerInfo Player;
        public string Notice = string.Empty;
        public string Marquee = string.Empty;
        public string Version = string.Empty;
        public readonly List<RoomInfo> HotRooms = new List<RoomInfo>();
    }

    /// <summary>登录成功后的视图模型。</summary>
    public sealed class LoginResp
    {
        public string Token = string.Empty;
        public long PlayerId;
        public PlayerInfo Player;
    }

    /// <summary>断线重连结果视图模型。</summary>
    public sealed class ReconnectResp
    {
        public int Result;
        public string Message = string.Empty;
        public string Scene = string.Empty;
        public PlayerInfo Player;
        public RoomState Room;
    }
}
