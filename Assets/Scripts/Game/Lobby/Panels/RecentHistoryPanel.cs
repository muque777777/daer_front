using System;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 近期战绩弹窗（侧边栏「战绩」入口）：今日得分、今日战绩列表与底部入口。
    /// 3 日/7 日得分按效果图保持「未知」占位（开通 VIP 后解锁）。
    /// </summary>
    public sealed class RecentHistoryPanel : UIPanel
    {
        private const float RowHeight = 40f;
        private const float RowGap = 2f;

        private static readonly Color PositiveColor = new Color32(0x2E, 0x8A, 0x55, 0xFF);
        private static readonly Color NegativeColor = new Color32(0xD2, 0x45, 0x3A, 0xFF);
        private static readonly Color NeutralColor = new Color32(0x2A, 0x7A, 0x62, 0xFF);
        private static readonly Color RowTextColor = new Color32(0x6E, 0x2A, 0x0E, 0xFF);

        private Text _todayScoreText;
        private Text _feedbackText;
        private ScrollRect _scroll;
        private RectTransform _listContent;
        private RectTransform _rowTemplate;

        protected override void Awake()
        {
            base.Awake();

            _todayScoreText = this.FindComponent<Text>("Panel/Content/Stats/_statToday/Circle/_txtValue");
            _feedbackText = this.FindComponent<Text>("Panel/Content/_txtFeedback");
            _scroll = this.FindComponent<ScrollRect>("Panel/Content/Scroll");
            _listContent = this.FindComponent<RectTransform>("Panel/Content/Scroll/Viewport/Content");
            _rowTemplate = this.FindComponent<RectTransform>("Templates/RecentRow");

            var vipButton = this.FindComponent<Button>("Panel/Content/_btnVip");
            if (vipButton != null)
                vipButton.onClick.AddListener(() => AppBootstrap.ShowToast("开通VIP功能暂未开放"));

            var statsButton = this.FindComponent<Button>("Panel/Content/_btnStats");
            if (statsButton != null)
            {
                statsButton.onClick.AddListener(() =>
                {
                    if (UIManager.Instance != null) UIManager.Instance.Show<HistoryPanel>();
                });
            }

            if (_listContent == null || _scroll == null || _rowTemplate == null)
                Debug.LogError("[RecentHistoryPanel] 未在 Panel_RecentHistory 预制件中找到所需节点");
        }

        protected override void OnOpen(object args)
        {
            ClearList();
            SetFeedback("加载中...");
            if (_todayScoreText != null)
            {
                _todayScoreText.text = "0";
                _todayScoreText.color = NeutralColor;
            }

            var now = DateTimeOffset.Now;
            var todayStart = new DateTimeOffset(now.Year, now.Month, now.Day, 0, 0, 0, now.Offset);
            HistoryReq.List(100, string.Empty, todayStart.ToUnixTimeMilliseconds(), now.ToUnixTimeMilliseconds(),
                string.Empty, OnListLoaded, OnError);
        }

        private void OnListLoaded(Api.GameHistoryListResponse resp)
        {
            ClearList();
            if (resp == null || resp.Rounds == null || resp.Rounds.Count == 0)
            {
                if (_todayScoreText != null)
                {
                    _todayScoreText.text = "0";
                    _todayScoreText.color = NeutralColor;
                }
                SetFeedback("今日暂无战绩");
                ResizeList(0);
                return;
            }

            int total = 0;
            for (int i = 0; i < resp.Rounds.Count; i++)
            {
                if (resp.Rounds[i] != null) total += resp.Rounds[i].MyDelta;
            }

            if (_todayScoreText != null)
            {
                _todayScoreText.text = FormatDelta(total);
                _todayScoreText.color = total > 0 ? PositiveColor : (total < 0 ? NegativeColor : NeutralColor);
            }

            SetFeedback(string.Empty);
            float y = 0f;
            for (int i = 0; i < resp.Rounds.Count; i++)
            {
                var round = resp.Rounds[i];
                if (round == null) continue;
                AddRow(round, ref y);
            }
            ResizeList(y);
        }

        private void OnError(string message)
        {
            ClearList();
            SetFeedback(string.IsNullOrEmpty(message) ? "加载失败" : message);
            ResizeList(0);
        }

        private void AddRow(Api.GameHistoryRound round, ref float y)
        {
            var row = Instantiate(_rowTemplate, _listContent, false);
            row.name = "Round_" + round.RoundId;
            row.gameObject.SetActive(true);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.sizeDelta = new Vector2(0f, RowHeight);
            row.anchoredPosition = new Vector2(0f, y - RowHeight * 0.5f);

            var mode = row.FindComponent<Text>("_txtMode");
            if (mode != null) mode.text = ModeName(round.GameMode);

            var time = row.FindComponent<Text>("_txtTime");
            if (time != null) time.text = FormatClock(round.FinishedAt);

            var score = row.FindComponent<Text>("_txtScore");
            if (score != null)
            {
                score.text = FormatDelta(round.MyDelta);
                score.color = round.MyDelta > 0 ? PositiveColor : (round.MyDelta < 0 ? NegativeColor : RowTextColor);
            }

            y -= RowHeight + RowGap;
        }

        private void ClearList()
        {
            if (_listContent == null) return;
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                Destroy(_listContent.GetChild(i).gameObject);
        }

        private void ResizeList(float y)
        {
            if (_listContent == null) return;
            _listContent.sizeDelta = new Vector2(0f, Mathf.Max(1f, -y + 8f));
            if (_scroll != null)
            {
                _scroll.StopMovement();
                Canvas.ForceUpdateCanvases();
                _scroll.verticalNormalizedPosition = 1f;
            }
        }

        private void SetFeedback(string message)
        {
            if (_feedbackText != null)
            {
                _feedbackText.text = message ?? string.Empty;
                _feedbackText.gameObject.SetActive(!string.IsNullOrEmpty(message));
            }
        }

        private static string FormatDelta(int delta)
        {
            return delta > 0 ? "+" + delta : delta.ToString();
        }

        private static string FormatClock(long unixSeconds)
        {
            if (unixSeconds <= 0) return "-";
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime().ToString("HH:mm:ss");
        }

        private static string ModeName(string gameMode)
        {
            if (string.IsNullOrEmpty(gameMode) || gameMode == "classic") return "兴文大贰";
            return gameMode;
        }
    }
}
