using System.Collections.Generic;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>本场结算：本场已完成局数与各玩家名次、本场净得分（界面骨架由 Panel_SessionResult 预制件提供）。</summary>
    public sealed class SessionResultPanel : UIPanel
    {
        private static readonly Color AccentColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        private static readonly Color TextColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        private static readonly Color PositiveColor = new Color32(0x86, 0xE0, 0xB8, 0xFF);
        private static readonly Color NegativeColor = new Color32(0xE8, 0x97, 0x8C, 0xFF);

        private Text _subtitle;
        private Text _empty;
        private RectTransform _scoreRoot;
        private RectTransform _rowTemplate;

        protected override void Awake()
        {
            base.Awake();

            _subtitle = this.FindComponent<Text>("Panel/Content/_txtSubtitle");
            _empty = this.FindComponent<Text>("Panel/Content/_txtEmpty");
            _scoreRoot = this.FindComponent<RectTransform>("Panel/Content/_scoreRoot");
            _rowTemplate = this.FindComponent<RectTransform>("Templates/ScoreRow");

            var closeButton = this.FindComponent<Button>("Panel/Content/_btnClose");
            if (closeButton != null) closeButton.onClick.AddListener(Close);

            if (_scoreRoot == null || _rowTemplate == null)
                Debug.LogError("[SessionResultPanel] 未在 Panel_SessionResult 预制件中找到列表节点，请检查预制件配置");
        }

        protected override void OnOpen(object args)
        {
            Render(args as Api.SessionResult);
        }

        private void Render(Api.SessionResult result)
        {
            ClearRows();

            if (result == null)
            {
                SetSubtitle(string.Empty);
                SetEmpty("暂无战绩", true);
                return;
            }

            string subtitle = $"已完成 {result.CompletedRounds}/{result.TotalRounds} 局" +
                              (result.Aborted ? "（本场中断）" : string.Empty);
            SetSubtitle(subtitle);

            // 与 H5 一致：按名次升序，未参与（名次 0）排最后，再按座位号稳定排序。
            var scores = new List<Api.PlayerScore>();
            foreach (var score in result.Scores)
                if (score != null) scores.Add(score);
            scores.Sort((a, b) =>
            {
                int rankA = RankOf(result, a.Seat);
                int rankB = RankOf(result, b.Seat);
                int keyA = rankA > 0 ? rankA : 99;
                int keyB = rankB > 0 ? rankB : 99;
                if (keyA != keyB) return keyA.CompareTo(keyB);
                return a.Seat.CompareTo(b.Seat);
            });

            float y = 300f;
            foreach (var score in scores)
            {
                int rank = RankOf(result, score.Seat);
                string name = string.IsNullOrEmpty(score.Nickname)
                    ? (string.IsNullOrEmpty(score.UserId) ? "玩家" : score.UserId)
                    : score.Nickname;
                string left = rank > 0 ? $"第 {rank} 名    {name}" : name;

                var row = Instantiate(_rowTemplate, _scoreRoot, false);
                row.name = "Score_" + score.Seat;
                row.gameObject.SetActive(true);
                row.anchoredPosition = new Vector2(0f, y);

                var nameLabel = row.FindComponent<Text>("Name");
                if (nameLabel != null)
                {
                    nameLabel.text = left;
                    nameLabel.color = rank == 1 ? AccentColor : TextColor;
                }

                var deltaLabel = row.FindComponent<Text>("Delta");
                if (deltaLabel != null)
                {
                    int delta = score.Delta;
                    deltaLabel.text = FormatDelta(delta);
                    deltaLabel.color = delta >= 0 ? PositiveColor : NegativeColor;
                }

                y -= 120f;
            }

            if (scores.Count == 0)
            {
                SetEmpty("--", true);
            }
            else
            {
                SetEmpty(string.Empty, false);
            }
        }

        private void ClearRows()
        {
            if (_scoreRoot == null) return;
            for (int i = _scoreRoot.childCount - 1; i >= 0; i--)
                Destroy(_scoreRoot.GetChild(i).gameObject);
        }

        private void SetSubtitle(string text)
        {
            if (_subtitle != null) _subtitle.text = text;
        }

        private void SetEmpty(string text, bool visible)
        {
            if (_empty == null) return;
            _empty.text = text;
            _empty.gameObject.SetActive(visible);
        }

        private static int RankOf(Api.SessionResult result, int seat)
        {
            if (result.Ranks == null || seat < 0 || seat >= result.Ranks.Count) return 0;
            return result.Ranks[seat];
        }

        private static string FormatDelta(int delta)
        {
            return delta > 0 ? "+" + delta : delta.ToString();
        }
    }
}
