using System.Collections.Generic;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>本场结算：本场已完成局数与各玩家名次、本场净得分（与 H5 场结算弹窗一致）。</summary>
    public sealed class SessionResultPanel : UIPanel
    {
        private RectTransform _content;

        protected override void Awake()
        {
            base.Awake();
            RuntimeUi.BuildModal(this, "本场结算", new Vector2(880f, 1200f), out _content);
        }

        protected override void OnOpen(object args)
        {
            Render(args as Api.SessionResult);
        }

        private void Render(Api.SessionResult result)
        {
            for (int i = _content.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_content.GetChild(i).gameObject);

            if (result == null)
            {
                RuntimeUi.CreateText("Empty", _content, "暂无战绩", 30, RuntimeUi.MutedColor,
                    TextAnchor.MiddleCenter, new Vector2(700f, 60f), new Vector2(0f, 0f));
                return;
            }

            string subtitle = $"已完成 {result.CompletedRounds}/{result.TotalRounds} 局" +
                              (result.Aborted ? "（本场中断）" : string.Empty);
            RuntimeUi.CreateText("Subtitle", _content, subtitle, 28, RuntimeUi.MutedColor,
                TextAnchor.MiddleCenter, new Vector2(760f, 60f), new Vector2(0f, 400f));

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

                var row = RuntimeUi.CreateImage("Score_" + score.Seat, _content, new Color(1f, 1f, 1f, 0.07f),
                    new Vector2(760f, 104f), new Vector2(0f, y));
                var nameLabel = RuntimeUi.CreateText("Name", row.transform, left, 30,
                    rank == 1 ? RuntimeUi.ButtonAccent : RuntimeUi.TextColor,
                    TextAnchor.MiddleLeft, new Vector2(520f, 48f), new Vector2(-100f, 0f));
                nameLabel.resizeTextForBestFit = true;
                nameLabel.resizeTextMinSize = 18;
                nameLabel.resizeTextMaxSize = 30;

                int delta = score.Delta;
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

            RuntimeUi.CreateButton("Close", _content, "返回准备", 30, new Vector2(300f, 76f),
                new Vector2(0f, -460f), Close, RuntimeUi.ButtonAccent);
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
