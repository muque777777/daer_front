using System.Collections.Generic;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 房间解散结算：行牌中解散/超时等中断场回到大厅后展示本场汇总
    /// （标题、解散原因、已完成局数与各玩家净得分，与 H5 的 RoomClosed 汇总弹窗一致）。
    /// 界面结构全部来自 Panel_RoomClosed.prefab，这里只负责填充文案与控制显隐。
    /// </summary>
    public sealed class RoomClosedPanel : UIPanel
    {
        public sealed class Args
        {
            public Api.RoomClosed Closed;
        }

        private const string ContentPath = "Panel/Content/";

        private static readonly Color DeltaPositive = new Color32(0x86, 0xE0, 0xB8, 0xFF);
        private static readonly Color DeltaNegative = new Color32(0xE8, 0x97, 0x8C, 0xFF);

        private Text _titleText;
        private Text _reasonText;
        private Text _roundsText;
        private Text _emptyText;
        private RectTransform _rowTemplate;
        private readonly List<GameObject> _rows = new List<GameObject>();

        protected override void Awake()
        {
            base.Awake();

            _titleText = this.FindComponent<Text>("Panel/TitleBar/Title");
            _reasonText = this.FindComponent<Text>(ContentPath + "Reason");
            _roundsText = this.FindComponent<Text>(ContentPath + "Rounds");
            _emptyText = this.FindComponent<Text>(ContentPath + "Empty");
            _rowTemplate = this.FindComponent<RectTransform>(ContentPath + "ScoreRowTemplate");

            var closeButton = this.FindComponent<Button>(ContentPath + "BtnClose");
            if (closeButton != null) closeButton.onClick.AddListener(Close);

            if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
            if (_reasonText != null) _reasonText.gameObject.SetActive(false);
            if (_roundsText != null) _roundsText.gameObject.SetActive(false);
            if (_emptyText != null) _emptyText.gameObject.SetActive(false);
        }

        protected override void OnOpen(object args)
        {
            var options = args as Args;
            var closed = options != null ? options.Closed : args as Api.RoomClosed;
            Render(closed);
        }

        private void Render(Api.RoomClosed closed)
        {
            ClearRows();

            if (_titleText != null)
                _titleText.text = closed != null && closed.Reason == "finished" ? "本场已结束" : "房间已解散";

            if (_reasonText != null)
            {
                _reasonText.text = ReasonText(closed != null ? closed.Reason : null);
                _reasonText.gameObject.SetActive(true);
            }

            var summary = closed != null ? closed.Summary : null;
            if (summary == null)
            {
                if (_roundsText != null) _roundsText.gameObject.SetActive(false);
                ShowEmpty("暂无战绩");
                return;
            }

            if (_roundsText != null)
            {
                _roundsText.text = summary.Aborted
                    ? $"已完成 {summary.CompletedRounds}/{summary.TotalRounds} 局（当前局未结算）"
                    : $"已完成 {summary.CompletedRounds}/{summary.TotalRounds} 局";
                _roundsText.gameObject.SetActive(true);
            }

            // 与 H5 一致：按座位顺序展示，不显示名次。
            var scores = new List<Api.PlayerScore>();
            foreach (var score in summary.Scores)
                if (score != null) scores.Add(score);
            scores.Sort((a, b) => a.Seat.CompareTo(b.Seat));

            if (scores.Count == 0)
            {
                ShowEmpty("--");
                return;
            }

            if (_emptyText != null) _emptyText.gameObject.SetActive(false);
            if (_rowTemplate == null) return;

            float y = 240f;
            foreach (var score in scores)
            {
                var row = Instantiate(_rowTemplate, _rowTemplate.parent);
                row.gameObject.SetActive(true);
                row.name = "Score_" + score.Seat;
                row.anchoredPosition = new Vector2(0f, y);
                _rows.Add(row.gameObject);

                string name = string.IsNullOrEmpty(score.Nickname)
                    ? (string.IsNullOrEmpty(score.UserId) ? "玩家" : score.UserId)
                    : score.Nickname;

                var nameLabel = FindText(row, "Name");
                if (nameLabel != null)
                {
                    nameLabel.text = name;
                    nameLabel.resizeTextForBestFit = true;
                    nameLabel.resizeTextMinSize = 18;
                    nameLabel.resizeTextMaxSize = 30;
                }

                var deltaLabel = FindText(row, "Delta");
                if (deltaLabel != null)
                {
                    deltaLabel.text = FormatDelta(score.Delta);
                    deltaLabel.color = score.Delta >= 0 ? DeltaPositive : DeltaNegative;
                    deltaLabel.resizeTextForBestFit = true;
                    deltaLabel.resizeTextMinSize = 18;
                    deltaLabel.resizeTextMaxSize = 32;
                }

                y -= 120f;
            }
        }

        private void ShowEmpty(string text)
        {
            if (_emptyText == null) return;
            _emptyText.text = text;
            _emptyText.gameObject.SetActive(true);
        }

        private static Text FindText(Transform root, string name)
        {
            var child = root.Find(name);
            return child != null ? child.GetComponent<Text>() : null;
        }

        private void ClearRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i] != null) Destroy(_rows[i]);
            }
            _rows.Clear();
        }

        /// <summary>解散原因文案（与 H5 的 ROOM_CLOSED_REASON 一致）。</summary>
        public static string ReasonText(string reason)
        {
            switch (reason)
            {
                case "finished": return "本场已结束";
                case "dissolved": return "房主解散了房间";
                case "voted": return "全员同意解散，房间已关闭";
                case "owner_offline": return "房主掉线超时，房间已解散";
                case "timeout": return "房间长时间无行动，已自动解散";
                case "banned": return "有玩家因账号封禁，牌局已结束";
                case "kicked": return "你已被房间投票请出";
                default: return "房间已关闭，已返回大厅";
            }
        }

        private static string FormatDelta(int delta)
        {
            return delta > 0 ? "+" + delta : delta.ToString();
        }
    }
}
