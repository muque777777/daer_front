using System;
using System.Text;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>我的战绩：最近 30 天牌局列表与单局详情（行牌流水）。</summary>
    public sealed class HistoryPanel : UIPanel
    {
        private static readonly string[] LowerRanks = { "", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
        private static readonly string[] UpperRanks = { "", "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖", "拾" };

        private RectTransform _content;
        private RectTransform _headerRoot;
        private RectTransform _actionsRoot;
        private Text _feedback;
        private ScrollRect _scroll;
        private RectTransform _listContent;

        protected override void Awake()
        {
            base.Awake();
            RuntimeUi.BuildModal(this, "我的战绩", new Vector2(900f, 1420f), out _content);

            _headerRoot = CreateFill("Header", _content);
            _actionsRoot = CreateFill("Actions", _content);

            _feedback = RuntimeUi.CreateText("Feedback", _content, string.Empty, 24, RuntimeUi.MutedColor,
                TextAnchor.MiddleCenter, new Vector2(840f, 44f), new Vector2(0f, 600f));

            RuntimeUi.CreateButton("Refresh", _headerRoot, "刷新", 26, new Vector2(170f, 62f),
                new Vector2(320f, 530f), ShowList);

            _scroll = RuntimeUi.CreateScrollView("HistoryScroll", _content, new Vector2(840f, 1000f),
                new Vector2(0f, -80f), out _listContent);
        }

        protected override void OnOpen(object args)
        {
            ShowList();
        }

        private static RectTransform CreateFill(string name, Transform parent)
        {
            var rect = RuntimeUi.CreateRect(name, parent, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private void ShowList()
        {
            SetHeaderVisible(true);
            ClearActions();
            SetFeedback(string.Empty);

            HistoryReq.List(30, string.Empty, 0, 0, string.Empty, resp =>
            {
                ClearList();
                float y = -20f;

                if (resp.Rounds.Count == 0)
                {
                    AddText("最近 30 天暂无牌局记录", 28, RuntimeUi.MutedColor, ref y);
                }
                else
                {
                    foreach (var round in resp.Rounds)
                        AddRoundRow(round, ref y);
                }

                ResizeList(y);
            }, OnError);
        }

        private void AddRoundRow(Api.GameHistoryRound round, ref float y)
        {
            var row = AddRow("Round_" + round.RoundId, 140f, ref y);
            AddTextTo(row, $"房间 {round.RoomId}    第 {round.Round}/{round.Rounds} 局    {ReasonName(round.Reason)}",
                28, RuntimeUi.TextColor, TextAnchor.MiddleLeft, new Vector2(620f, 42f), new Vector2(-80f, 34f));
            AddTextTo(row,
                $"{FormatTime(round.FinishedAt)}    座位 {round.MySeat}    本局 {FormatDelta(round.MyDelta)}    累计 {FormatDelta(round.MyMatchTotal)}",
                23, RuntimeUi.MutedColor, TextAnchor.MiddleLeft, new Vector2(620f, 36f), new Vector2(-80f, -12f));

            if (!string.IsNullOrEmpty(round.CompetitionId))
            {
                AddTextTo(row, $"比赛 {round.CompetitionId}", 22, RuntimeUi.ButtonAccent,
                    TextAnchor.MiddleLeft, new Vector2(300f, 30f), new Vector2(-240f, -48f));
            }

            RuntimeUi.CreateButton("Open", row.transform, "详情", 24, new Vector2(120f, 58f),
                new Vector2(300f, 0f), () => OpenDetail(round.RoundId));
        }

        private void OpenDetail(string roundId)
        {
            if (string.IsNullOrEmpty(roundId)) return;
            SetHeaderVisible(false);
            ClearActions(); 
            ClearList();

            HistoryReq.Get(roundId, resp =>
            {
                ClearList();
                ClearActions();
                AddActionButton("返回列表", new Vector2(-320f, 530f), ShowList);
                RenderDetail(resp);
            }, OnError);
        }

        private void RenderDetail(Api.GameHistoryGetResponse detail)
        {
            float y = -20f;

            var summary = detail.Summary;
            if (summary != null)
            {
                AddText($"房间 {summary.RoomId}    第 {summary.Round}/{summary.Rounds} 局    {ReasonName(summary.Reason)}",
                    30, RuntimeUi.ButtonAccent, ref y);
                AddText($"{FormatTime(summary.FinishedAt)}    我的座位 {summary.MySeat}    本局 {FormatDelta(summary.MyDelta)}    累计 {FormatDelta(summary.MyMatchTotal)}",
                    24, RuntimeUi.MutedColor, ref y);
            }
            else
            {
                AddText("牌局详情", 30, RuntimeUi.ButtonAccent, ref y);
            }

            var extra = new StringBuilder();
            extra.Append("庄家座位 ").Append(detail.DealerSeat).Append("    胡数 ").Append(detail.HuShu);
            if (!string.IsNullOrEmpty(detail.Special)) extra.Append("    特殊胡 ").Append(detail.Special);
            if (!string.IsNullOrEmpty(detail.BaoType)) extra.Append("    爆牌 ").Append(detail.BaoType);
            AddText(extra.ToString(), 24, RuntimeUi.MutedColor, ref y);
            if (detail.StartedAt > 0)
                AddText("开始时间 " + FormatTime(detail.StartedAt), 23, RuntimeUi.MutedColor, ref y);

            AddText("玩家得分", 30, RuntimeUi.ButtonAccent, ref y);
            foreach (var player in detail.Players)
            {
                var row = AddRow("P_" + player.Seat, 88f, ref y);
                AddTextTo(row, $"座位 {player.Seat}  {player.Nickname}", 26, RuntimeUi.TextColor,
                    TextAnchor.MiddleLeft, new Vector2(400f, 40f), new Vector2(-170f, 0f));
                AddTextTo(row, $"本局 {FormatDelta(player.Delta)}    累计 {FormatDelta(player.MatchTotal)}",
                    24, RuntimeUi.MutedColor, TextAnchor.MiddleRight, new Vector2(360f, 40f), new Vector2(200f, 0f));
            }

            AddText("行牌记录", 30, RuntimeUi.ButtonAccent, ref y);
            foreach (var action in detail.Actions)
            {
                var cards = FormatCards(action.Cards);
                var line = new StringBuilder();
                line.Append(action.Seq).Append(". ").Append(ActionName(action.Type));
                if (action.Seat >= 0) line.Append("  座位 ").Append(action.Seat);
                if (!string.IsNullOrEmpty(cards)) line.Append("  ").Append(cards);
                if (!string.IsNullOrEmpty(action.Detail)) line.Append("  ").Append(action.Detail);
                AddText(line.ToString(), 23, RuntimeUi.TextColor, ref y);
            }

            ResizeList(y);
        }

        // ============================== 列表构建 ==============================

        private void ClearList()
        {
            if (_listContent == null) return;
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_listContent.GetChild(i).gameObject);
        }

        private void ResizeList(float y)
        {
            if (_listContent == null) return;
            _listContent.sizeDelta = new Vector2(0f, Mathf.Max(1000f, -y + 40f));
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        private RectTransform AddRow(string name, float height, ref float y)
        {
            var row = RuntimeUi.CreateImage(name, _listContent, new Color(1f, 1f, 1f, 0.06f),
                new Vector2(800f, height), new Vector2(0f, y - height * 0.5f));
            row.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            row.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            row.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            y -= height + 10f;
            return row.rectTransform;
        }

        private void AddText(string text, int size, Color color, ref float y)
        {
            RuntimeUi.CreateText("Line", _listContent, text, size, color, TextAnchor.MiddleLeft,
                new Vector2(800f, 50f), new Vector2(0f, y - 25f));
            y -= 58f;
        }

        private static void AddTextTo(RectTransform row, string text, int size, Color color, TextAnchor anchor,
            Vector2 sizeDelta, Vector2 position)
        {
            RuntimeUi.CreateText("Text", row, text, size, color, anchor, sizeDelta, position);
        }

        private void AddActionButton(string label, Vector2 position, Action action)
        {
            RuntimeUi.CreateButton("Action_" + label, _actionsRoot, label, 26, new Vector2(200f, 60f),
                position, action);
        }

        private void ClearActions()
        {
            if (_actionsRoot == null) return;
            for (int i = _actionsRoot.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_actionsRoot.GetChild(i).gameObject);
        }

        private void SetHeaderVisible(bool visible)
        {
            if (_headerRoot != null) _headerRoot.gameObject.SetActive(visible);
        }

        private void SetFeedback(string message)
        {
            if (_feedback != null) _feedback.text = message ?? string.Empty;
        }

        private void OnError(string message)
        {
            SetFeedback(message);
            AppBootstrap.ShowToast(string.IsNullOrEmpty(message) ? "请求失败" : message);
        }

        // ============================== 格式化 ==============================

        private static string FormatTime(long unixSeconds)
        {
            if (unixSeconds <= 0) return "-";
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime().ToString("MM-dd HH:mm");
        }

        private static string FormatDelta(int delta)
        {
            return delta > 0 ? "+" + delta : delta.ToString();
        }

        private static string ReasonName(string reason)
        {
            switch (reason)
            {
                case "hu": return "有人胡牌";
                case "draw": return "黄庄/流局";
                default: return string.IsNullOrEmpty(reason) ? "-" : reason;
            }
        }

        private static string ActionName(string type)
        {
            switch (type)
            {
                case "start": return "开局";
                case "draw": return "摸牌";
                case "discard": return "打牌";
                case "quad": return "招/垅";
                case "peng": return "碰";
                case "zhao": return "招";
                case "chi": return "吃";
                case "pass": return "过牌";
                case "hu": return "胡牌";
                case "draw_result": return "黄庄";
                default: return string.IsNullOrEmpty(type) ? "-" : type;
            }
        }

        private static string FormatCards(System.Collections.Generic.IList<Api.Card> cards)
        {
            if (cards == null || cards.Count == 0) return string.Empty;

            var builder = new StringBuilder();
            for (int i = 0; i < cards.Count; i++)
            {
                if (i > 0) builder.Append(' ');
                builder.Append(CardName(cards[i]));
            }
            return builder.ToString();
        }

        private static string CardName(Api.Card card)
        {
            if (card == null) return string.Empty;
            int rank = Mathf.Clamp(card.Rank, 0, 10);
            if (card.Suit == Api.Suit.Upper) return UpperRanks[rank];
            return LowerRanks[rank];
        }
    }
}
