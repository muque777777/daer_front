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
    /// </summary>
    public sealed class RoomClosedPanel : UIPanel
    {
        public sealed class Args
        {
            public Api.RoomClosed Closed;
        }

        private RectTransform _content;

        protected override void Awake()
        {
            base.Awake();
            RuntimeUi.BuildModal(this, "房间已解散", new Vector2(880f, 1200f), out _content);
        }

        protected override void OnOpen(object args)
        {
            var options = args as Args;
            var closed = options != null ? options.Closed : args as Api.RoomClosed;
            Render(closed);
        }

        private void Render(Api.RoomClosed closed)
        {
            for (int i = _content.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_content.GetChild(i).gameObject);

            SetTitle(closed != null && closed.Reason == "finished" ? "本场已结束" : "房间已解散");

            RuntimeUi.CreateText("Reason", _content, ReasonText(closed != null ? closed.Reason : null), 28,
                RuntimeUi.MutedColor, TextAnchor.MiddleCenter, new Vector2(760f, 60f), new Vector2(0f, 400f));

            var summary = closed != null ? closed.Summary : null;
            if (summary == null)
            {
                RuntimeUi.CreateText("Empty", _content, "暂无战绩", 30, RuntimeUi.MutedColor,
                    TextAnchor.MiddleCenter, new Vector2(700f, 60f), new Vector2(0f, 280f));
            }
            else
            {
                string roundText = summary.Aborted
                    ? $"已完成 {summary.CompletedRounds}/{summary.TotalRounds} 局（当前局未结算）"
                    : $"已完成 {summary.CompletedRounds}/{summary.TotalRounds} 局";
                RuntimeUi.CreateText("Rounds", _content, roundText, 26, RuntimeUi.MutedColor,
                    TextAnchor.MiddleCenter, new Vector2(760f, 50f), new Vector2(0f, 320f));

                // 与 H5 一致：按座位顺序展示，不显示名次。
                var scores = new List<Api.PlayerScore>();
                foreach (var score in summary.Scores)
                    if (score != null) scores.Add(score);
                scores.Sort((a, b) => a.Seat.CompareTo(b.Seat));

                float y = 240f;
                foreach (var score in scores)
                {
                    string name = string.IsNullOrEmpty(score.Nickname)
                        ? (string.IsNullOrEmpty(score.UserId) ? "玩家" : score.UserId)
                        : score.Nickname;
                    int delta = score.Delta;

                    var row = RuntimeUi.CreateImage("Score_" + score.Seat, _content, new Color(1f, 1f, 1f, 0.07f),
                        new Vector2(760f, 104f), new Vector2(0f, y));
                    var nameLabel = RuntimeUi.CreateText("Name", row.transform, name, 30, RuntimeUi.TextColor,
                        TextAnchor.MiddleLeft, new Vector2(520f, 48f), new Vector2(-100f, 0f));
                    nameLabel.resizeTextForBestFit = true;
                    nameLabel.resizeTextMinSize = 18;
                    nameLabel.resizeTextMaxSize = 30;

                    var deltaLabel = RuntimeUi.CreateText("Delta", row.transform, FormatDelta(delta), 32,
                        delta >= 0 ? new Color32(0x86, 0xE0, 0xB8, 0xFF) : new Color32(0xE8, 0x97, 0x8C, 0xFF),
                        TextAnchor.MiddleRight, new Vector2(220f, 48f), new Vector2(270f, 0f));
                    deltaLabel.resizeTextForBestFit = true;
                    deltaLabel.resizeTextMinSize = 18;
                    deltaLabel.resizeTextMaxSize = 32;

                    y -= 120f;
                }

                if (scores.Count == 0)
                {
                    RuntimeUi.CreateText("Empty", _content, "--", 30, RuntimeUi.MutedColor,
                        TextAnchor.MiddleCenter, new Vector2(700f, 60f), new Vector2(0f, 240f));
                }
            }

            RuntimeUi.CreateButton("Close", _content, "返回大厅", 30, new Vector2(300f, 76f),
                new Vector2(0f, -460f), Close, RuntimeUi.ButtonAccent);
        }

        private void SetTitle(string title)
        {
            var node = transform.Find("Panel/Title");
            var label = node != null ? node.GetComponent<Text>() : null;
            if (label != null) label.text = title;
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
                default: return "房间已关闭，已返回大厅";
            }
        }

        private static string FormatDelta(int delta)
        {
            return delta > 0 ? "+" + delta : delta.ToString();
        }
    }
}
