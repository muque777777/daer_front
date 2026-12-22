using System;
using System.Collections.Generic;
using Api = Daer.Api;
using ChangPai.Proto;

namespace ChangPai.Net
{
    /// <summary>
    /// 牌桌请求发送端：只负责构建并发送 Req。
    /// 回包由 <see cref="ChangPai.Game.TableManager"/> 注册 Resp 处理并抛事件。
    /// </summary>
    public static class TableReq
    {
        /// <summary>准备 / 取消准备。</summary>
        public static void Ready(bool ready, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.ReadyReq, new Api.ReadyRequest { Ready = ready });
        }

        /// <summary>出牌。</summary>
        public static void PlayCards(RoomState room, IList<int> cardIds, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            if (cardIds == null || cardIds.Count == 0)
            {
                onError?.Invoke("请先选择要出的牌");
                return;
            }

            var card = new Api.Card();
            var selected = room != null ? room.MyCards.Find(c => c.Id == cardIds[0]) : null;
            if (selected != null)
            {
                card.Rank = selected.Rank;
                card.Suit = ProtoMapper.SuitToProto(selected.Suit);
            }
            else
            {
                card.Rank = cardIds[0];
                card.Suit = Api.Suit.Lower;
            }

            GameNet.Req(MessageIds.PlayCardsReq, new Api.DiscardRequest { Card = card });
        }

        /// <summary>过牌。</summary>
        public static void Pass(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.PassReq, new Api.PassRequest());
        }

        /// <summary>碰。</summary>
        public static void ClaimPeng(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.ClaimPengReq, new Api.ClaimPengRequest());
        }

        /// <summary>招（明杠）。</summary>
        public static void ClaimZhao(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.ClaimZhaoReq, new Api.ClaimZhaoRequest());
        }

        /// <summary>胡（响应别人打出的牌）。</summary>
        public static void ClaimHu(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.ClaimHuReq, new Api.ClaimHuRequest());
        }

        /// <summary>自摸/起手胡。</summary>
        public static void SelfDrawWin(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.SelfDrawWinReq, new Api.SelfDrawWinRequest());
        }

        /// <summary>提/垅（暗杠）：card 必须来自 self_quad_cards。</summary>
        public static void DeclareQuad(CardInfo card, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.DeclareQuadReq,
                new Api.DeclareQuadRequest { Card = ToProtoCard(card) });
        }

        /// <summary>吃：cards 为两张手牌，compareCards 为可选的三张比牌整列。</summary>
        public static void ClaimChi(IList<CardInfo> cards, IList<CardInfo> compareCards, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            if (cards == null || cards.Count != 2)
            {
                onError?.Invoke("吃牌数据错误");
                return;
            }

            var request = new Api.ClaimChiRequest();
            request.Cards.Add(ToProtoCard(cards[0]));
            request.Cards.Add(ToProtoCard(cards[1]));
            if (compareCards != null)
            {
                foreach (var card in compareCards)
                    request.CompareCards.Add(ToProtoCard(card));
            }

            GameNet.Req(MessageIds.ClaimChiReq, request);
        }

        private static Api.Card ToProtoCard(CardInfo card)
        {
            if (card == null) return new Api.Card();
            return new Api.Card
            {
                Rank = card.Rank,
                Suit = ProtoMapper.SuitToProto(card.Suit),
            };
        }

        /// <summary>位置相近确认：继续游戏。</summary>
        public static void ConfirmLocation(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.LocationConfirmReq, new Api.LocationConfirmRequest());
        }

        /// <summary>爆牌声明阶段：声明爆牌（不爆请发 Pass）。</summary>
        public static void DeclareBao(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.DeclareBaoReq, new Api.DeclareBaoRequest());
        }

        /// <summary>发送预设快捷语音。</summary>
        public static void SendVoice(int voiceId, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.VoiceReq, new Api.VoiceRequest { VoiceId = voiceId });
        }

        /// <summary>发送已上传的录音语音；voiceKey 由 voice_upload 返回。</summary>
        public static void SendVoiceKey(string voiceKey, int durationMs, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }
            if (string.IsNullOrEmpty(voiceKey))
            {
                onError?.Invoke("语音编号为空");
                return;
            }

            GameNet.Req(MessageIds.VoiceReq,
                new Api.VoiceRequest { VoiceKey = voiceKey, DurationMs = durationMs });
        }

        /// <summary>退出房间；返回 false 表示当前未连接（调用方可直接本地返回大厅）。</summary>
        public static bool LeaveRoom(string roomId)
        {
            if (!GameNet.IsConnected) return false;

            GameNet.Req(MessageIds.LeaveRoomReq,
                new Api.LeaveRoomRequest { RoomId = roomId ?? string.Empty });
            return true;
        }

        /// <summary>换桌：仅匹配房可用，服务端会让玩家重新进入匹配池（排除原房间）。</summary>
        public static void ChangeTable(Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.ChangeTableReq, new Api.ChangeTableRequest());
        }

        /// <summary>房主解散房间；仅等待/局间状态可用，行牌中需走解散投票。</summary>
        public static void Dissolve(string roomId, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.DissolveRoomReq,
                new Api.DissolveRoomRequest { RoomId = roomId ?? string.Empty });
        }

        /// <summary>行牌中发起或参与解散投票：agree=true 发起/同意，false 拒绝。</summary>
        public static void VoteDissolve(string roomId, bool agree, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.VoteDissolveReq,
                new Api.VoteDissolveRequest { RoomId = roomId ?? string.Empty, Agree = agree });
        }

        /// <summary>
        /// 等待阶段投票踢人：targetUserId 为空表示参与进行中的投票；
        /// agree=true 发起/同意，false 拒绝。
        /// </summary>
        public static void VoteKick(string roomId, string targetUserId, bool agree, Action<string> onError = null)
        {
            if (!GameNet.IsConnected)
            {
                onError?.Invoke("未连接服务器");
                return;
            }

            GameNet.Req(MessageIds.VoteKickReq, new Api.VoteKickRequest
            {
                RoomId = roomId ?? string.Empty,
                TargetUserId = targetUserId ?? string.Empty,
                Agree = agree,
            });
        }
    }
}
