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
    /// <summary>我的战绩：最近 30 天牌局列表与单局详情（行牌流水）。界面骨架与列表行模板由面板预制件 Panel_History 提供。</summary>
    public sealed class HistoryPanel : UIPanel
    {
        private static readonly string[] LowerRanks = { "", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
        private static readonly string[] UpperRanks = { "", "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖", "拾" };

        private static readonly Color TextColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        private static readonly Color MutedColor = new Color32(0x9F, 0xB8, 0xAE, 0xFF);
        private static readonly Color AccentColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);

        private RectTransform _headerRoot;
        private RectTransform _actionsRoot;
        private Text _feedback;
        private ScrollRect _scroll;
        private RectTransform _listContent;

        private RectTransform _textLineTemplate;
        private RectTransform _roundRowTemplate;
        private RectTransform _playerRowTemplate;
        private Button _actionButtonTemplate;

        protected override void Awake()
        {
            base.Awake();

            _headerRoot = this.FindComponent<RectTransform>("Panel/Content/Header");
            _actionsRoot = this.FindComponent<RectTransform>("Panel/Content/Actions");
            _feedback = this.FindComponent<Text>("Panel/Content/_txtFeedback");
            _scroll = this.FindComponent<ScrollRect>("Panel/Content/HistoryScroll");
            _listContent = this.FindComponent<RectTransform>("Panel/Content/HistoryScroll/Viewport/Content");

            _textLineTemplate = this.FindComponent<RectTransform>("Templates/TextLine");
            _roundRowTemplate = this.FindComponent<RectTransform>("Templates/RoundRow");
            _playerRowTemplate = this.FindComponent<RectTransform>("Templates/PlayerRow");
            _actionButtonTemplate = this.FindComponent<Button>("Templates/ActionButton");

            var refreshButton = this.FindComponent<Button>("Panel/Content/Header/_btnRefresh");
            if (refreshButton != null) refreshButton.onClick.AddListener(ShowList);

            if (_listContent == null || _scroll == null || _textLineTemplate == null
                || _roundRowTemplate == null || _playerRowTemplate == null || _actionButtonTemplate == null)
                Debug.LogError("[HistoryPanel] 未在 Panel_History 预制件中找到所需节点，请检查 UIManager.panelPrefabs 是否已登记 Panel_History");
        }

        protected override void OnOpen(object args)
        {
            ShowList();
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
                    AddText("最近 30 天暂无牌局记录", 28, MutedColor, ref y);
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
            var row = InstantiateRow("Round_" + round.RoundId, _roundRowTemplate, 122f, ref y);

            var main = row.FindComponent<Text>("_txtMain");
            if (main != null)
                main.text = $"房间 {round.RoomId}    第 {round.Round}/{round.Rounds} 局    {ReasonName(round.Reason)}";

            var sub = row.FindComponent<Text>("_txtSub");
            if (sub != null)
                sub.text = $"{FormatTime(round.FinishedAt)}    座位 {round.MySeat}    本局 {FormatDelta(round.MyDelta)}    累计 {FormatDelta(round.MyMatchTotal)}";

            var competition = row.FindComponent<Text>("_txtCompetition");
            if (competition != null)
            {
                bool hasCompetition = !string.IsNullOrEmpty(round.CompetitionId);
                competition.gameObject.SetActive(hasCompetition);
                if (hasCompetition) competition.text = $"比赛 {round.CompetitionId}";
            }

            var open = row.FindComponent<Button>("_btnOpen");
            if (open != null) open.onClick.AddListener(() => OpenDetail(round.RoundId));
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
                AddActionButton("回放", new Vector2(320f, -614f), () => PlayReplay(resp));
                RenderDetail(resp);
            }, OnError);
        }

        /// <summary>用本局行牌记录进入牌桌回放；回放界面由牌桌预制件 + 回放控制条组成。</summary>
        private void PlayReplay(Api.GameHistoryGetResponse detail)
        {
            if (detail == null || detail.Actions.Count == 0)
            {
                SetFeedback("本局没有可回放的行牌记录");
                return;
            }

            ReplaySession.Load(detail);
            Close();
            SceneFlow.LoadReplay();
        }

        private void RenderDetail(Api.GameHistoryGetResponse detail)
        {
            float y = -20f;

            var summary = detail.Summary;
            if (summary != null)
            {
                AddText($"房间 {summary.RoomId}    第 {summary.Round}/{summary.Rounds} 局    {ReasonName(summary.Reason)}",
                    30, AccentColor, ref y);
                AddText($"{FormatTime(summary.FinishedAt)}    我的座位 {summary.MySeat}    本局 {FormatDelta(summary.MyDelta)}    累计 {FormatDelta(summary.MyMatchTotal)}",
                    24, MutedColor, ref y);
            }
            else
            {
                AddText("牌局详情", 30, AccentColor, ref y);
            }

            var extra = new StringBuilder();
            extra.Append("庄家座位 ").Append(detail.DealerSeat).Append("    胡数 ").Append(detail.HuShu);
            if (!string.IsNullOrEmpty(detail.Special)) extra.Append("    特殊胡 ").Append(detail.Special);
            if (!string.IsNullOrEmpty(detail.BaoType)) extra.Append("    爆牌 ").Append(detail.BaoType);
            AddText(extra.ToString(), 24, MutedColor, ref y);
            if (detail.StartedAt > 0)
                AddText("开始时间 " + FormatTime(detail.StartedAt), 23, MutedColor, ref y);

            AddText("玩家得分", 30, AccentColor, ref y);
            foreach (var player in detail.Players)
            {
                var row = InstantiateRow("P_" + player.Seat, _playerRowTemplate, 76f, ref y);
                var left = row.FindComponent<Text>("_txtLeft");
                if (left != null) left.text = $"座位 {player.Seat}  {player.Nickname}";
                var right = row.FindComponent<Text>("_txtRight");
                if (right != null)
                    right.text = $"本局 {FormatDelta(player.Delta)}    累计 {FormatDelta(player.MatchTotal)}";
            }

            AddText("行牌记录", 30, AccentColor, ref y);
            // 行牌记录里用昵称代替座位号，先按座位建昵称表。
            var seatNames = new System.Collections.Generic.Dictionary<int, string>();
            foreach (var player in detail.Players)
                seatNames[player.Seat] = player.Nickname;

            foreach (var action in detail.Actions)
            {
                var cards = FormatCards(action.Cards);
                var line = new StringBuilder();
                line.Append(action.Seq).Append(". ").Append(ActionName(action.Type));
                if (action.Seat >= 0) line.Append("  ").Append(SeatName(seatNames, action.Seat));
                if (!string.IsNullOrEmpty(cards)) line.Append("  ").Append(cards);
                if (!string.IsNullOrEmpty(action.Detail)) line.Append("  ").Append(action.Detail);
                AddText(line.ToString(), 23, TextColor, ref y);
            }

            ResizeList(y);
        }

        // ============================== 列表构建 ==============================

        private void ClearList()
        {
            if (_listContent == null) return;
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);
        }

        private void ResizeList(float y)
        {
            if (_listContent == null) return;
            // 严格按实际排版高度设置，不再强撑到 1000，避免内容下方出现大片空白和可拖动的假区间。
            _listContent.sizeDelta = new Vector2(0f, Mathf.Max(1f, -y + 32f));
            if (_scroll != null)
            {
                _scroll.StopMovement();
                Canvas.ForceUpdateCanvases();
                _scroll.verticalNormalizedPosition = 1f;
            }
        }

        private RectTransform InstantiateRow(string name, RectTransform template, float height, ref float y)
        {
            var row = Instantiate(template, _listContent, false);
            row.name = name;
            row.gameObject.SetActive(true);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.anchoredPosition = new Vector2(0f, y - height * 0.5f);
            y -= height + 8f;
            return row;
        }

        private void AddText(string text, int size, Color color, ref float y)
        {
            // 单行放不下时自动换行，并按行数给足高度，避免长行被遮罩裁掉看不到结尾。
            const float width = 780f;
            float height = EstimateHeight(text, size, width);
            var label = Instantiate(_textLineTemplate, _listContent, false);
            label.name = "Line";
            label.gameObject.SetActive(true);
            label.anchorMin = new Vector2(0.5f, 1f);
            label.anchorMax = new Vector2(0.5f, 1f);
            label.pivot = new Vector2(0.5f, 0.5f);
            label.sizeDelta = new Vector2(width, height);
            label.anchoredPosition = new Vector2(0f, y - height * 0.5f);

            var textComp = label.GetComponent<Text>();
            if (textComp != null)
            {
                textComp.text = text;
                textComp.fontSize = size;
                textComp.color = color;
                textComp.verticalOverflow = VerticalWrapMode.Overflow;
            }

            y -= height + 6f;
        }

        /// <summary>按字符宽度粗估换行后的行数，给文本留出足够高度。</summary>
        private static float EstimateHeight(string text, int size, float width)
        {
            if (string.IsNullOrEmpty(text)) return size + 10f;

            float used = 0f;
            int lines = 1;
            foreach (char c in text)
            {
                float w = c > 0x2E80 ? size : size * 0.56f;
                if (used + w > width)
                {
                    lines++;
                    used = w;
                }
                else
                {
                    used += w;
                }
            }
            return lines * (size + 8f) + 4f;
        }

        private void AddActionButton(string label, Vector2 position, Action action)
        {
            // 操作按钮浮在列表之上，避免被滚动区域视口挡住点击。
            _actionsRoot.SetAsLastSibling();
            var button = Instantiate(_actionButtonTemplate, _actionsRoot, false);
            button.name = "Action_" + label;
            button.gameObject.SetActive(true);
            button.GetComponent<RectTransform>().anchoredPosition = position;
            var caption = button.FindButtonLabel();
            if (caption != null) caption.text = label;
            button.onClick.AddListener(() => action?.Invoke());
        }

        private void ClearActions()
        {
            if (_actionsRoot == null) return;
            for (int i = _actionsRoot.childCount - 1; i >= 0; i--)
                Destroy(_actionsRoot.GetChild(i).gameObject);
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

        private static string SeatName(System.Collections.Generic.Dictionary<int, string> names, int seat)
        {
            if (names != null && names.TryGetValue(seat, out var name) && !string.IsNullOrEmpty(name))
                return name;
            return "玩家" + seat;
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
