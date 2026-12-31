using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Game
{
    /// <summary>
    /// 本场总结算：按「Result/MockupSession.png」效果图排版。
    /// 顶部显示比赛编号与总局数，中间三行玩家信息卡（上家/本家/下家，第一名橙色高亮 + 堂出角标），
    /// 底部为分享/再来一局/截图三个按钮及关闭按钮。
    /// </summary>
    public sealed class SessionResultPanel : UIPanel
    {
        private sealed class PlayerRow
        {
            public RectTransform Root;
            public Image CardImage;
            public Image Avatar;
            public Text Name;
            public Text Role;
            public Text Delta;
            public GameObject Badge;
        }

        private static readonly Color NameBlue = new Color32(0x2B, 0x57, 0xA3, 0xFF);
        private static readonly Color NameActive = new Color32(0x9A, 0x2E, 0x14, 0xFF);
        private static readonly Color RoleColor = new Color32(0x8C, 0x2E, 0x12, 0xFF);

        private const string ContentPath = "Panel/Content/";
        private const float CardNormalW = 902f / 1.1496f;
        private const float CardNormalH = 178f / 1.1496f;
        private const float CardActiveW = 915f / 1.1496f;
        private const float CardActiveH = 196f / 1.1496f;
        private const float BadgeLeftOffset = 80f / 1.1496f;
        private const float BadgeTopOffset = 23f;

        private readonly PlayerRow[] _rows = new PlayerRow[3];

        private Text _matchIdText;
        private Text _roundsText;
        private Text _emptyText;
        private Button _shareButton;
        private Button _againButton;
        private Button _screenshotButton;
        private Button _closeButton;

        public Action OnPlayAgain;

        private bool _savingScreenshot;

        protected override void Awake()
        {
            base.Awake();

            _matchIdText = this.FindComponent<Text>(ContentPath + "_txtMatchId");
            _roundsText = this.FindComponent<Text>(ContentPath + "_txtRounds");
            _emptyText = this.FindComponent<Text>(ContentPath + "_txtEmpty");

            for (int i = 0; i < _rows.Length; i++)
            {
                string rowPath = ContentPath + "Seat" + i;
                var root = this.FindComponent<RectTransform>(rowPath);
                _rows[i] = new PlayerRow
                {
                    Root = root,
                    CardImage = root != null ? root.GetComponent<Image>() : null,
                    Avatar = this.FindComponent<Image>(rowPath + "/Avatar"),
                    Name = this.FindComponent<Text>(rowPath + "/Name"),
                    Role = this.FindComponent<Text>(rowPath + "/Role"),
                    Delta = this.FindComponent<Text>(rowPath + "/Delta"),
                    Badge = root != null && root.Find("Badge") != null ? root.Find("Badge").gameObject : null,
                };
            }

            _shareButton = this.FindComponent<Button>(ContentPath + "_btnShare");
            _againButton = this.FindComponent<Button>(ContentPath + "_btnAgain");
            _screenshotButton = this.FindComponent<Button>(ContentPath + "_btnScreenshot");
            _closeButton = this.FindComponent<Button>(ContentPath + "_btnClose");

            if (_shareButton != null) _shareButton.onClick.AddListener(OnScreenshotClicked);
            if (_screenshotButton != null) _screenshotButton.onClick.AddListener(OnScreenshotClicked);
            if (_againButton != null) _againButton.onClick.AddListener(OnAgainClicked);
            if (_closeButton != null) _closeButton.onClick.AddListener(Close);
        }

        protected override void OnOpen(object args)
        {
            Render(args as Api.SessionResult);
        }

        private void Render(Api.SessionResult result)
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                if (_rows[i]?.Root != null) _rows[i].Root.gameObject.SetActive(false);
            }
            if (_emptyText != null) _emptyText.gameObject.SetActive(false);

            if (result == null)
            {
                if (_matchIdText != null) _matchIdText.text = "比赛编号：—";
                if (_roundsText != null) _roundsText.text = "共0局";
                if (_emptyText != null) _emptyText.gameObject.SetActive(true);
                return;
            }

            if (_matchIdText != null) _matchIdText.text = "比赛编号：" + result.RoomId;
            int rounds = result.TotalRounds > 0 ? result.TotalRounds : result.CompletedRounds;
            if (_roundsText != null) _roundsText.text = "共" + rounds + "局";

            var scores = new List<Api.PlayerScore>();
            if (result.Scores != null)
            {
                foreach (var score in result.Scores)
                {
                    if (score != null) scores.Add(score);
                }
            }

            if (scores.Count == 0)
            {
                if (_emptyText != null) _emptyText.gameObject.SetActive(true);
                return;
            }

            int selfSeat = ResolveSelfSeat(scores);
            var ordered = BuildOrder(scores, selfSeat, out var roles);
            int winnerSeat = ResolveWinnerSeat(result, scores);

            var seats = TableManager.Room != null ? TableManager.Room.Seats : null;
            for (int i = 0; i < _rows.Length && i < ordered.Count; i++)
            {
                var row = _rows[i];
                if (row?.Root == null) continue;

                var score = ordered[i];
                bool active = score.Seat == winnerSeat;

                if (row.CardImage != null)
                {
                    row.Root.sizeDelta = active
                        ? new Vector2(CardActiveW, CardActiveH)
                        : new Vector2(CardNormalW, CardNormalH);
                    GameArt.Apply(row.CardImage, active
                        ? "Result/SummaryPlayerCardActive"
                        : "Result/SummaryPlayerCard");
                }

                string avatarUrl = null;
                if (seats != null)
                {
                    var seatInfo = seats.Find(s => s.Seat == score.Seat);
                    if (seatInfo != null) avatarUrl = seatInfo.AvatarUrl;
                }
                if (row.Avatar != null)
                {
                    if (string.IsNullOrEmpty(avatarUrl))
                    {
                        var sprite = GameArt.Load("Opening/DefaultAvatar");
                        if (sprite != null) row.Avatar.sprite = sprite;
                        row.Avatar.color = Color.white;
                    }
                    else
                    {
                        AvatarLoader.Load(avatarUrl, row.Avatar);
                    }
                }

                if (row.Name != null)
                {
                    string nickname = string.IsNullOrEmpty(score.Nickname)
                        ? (string.IsNullOrEmpty(score.UserId) ? "玩家" : score.UserId)
                        : score.Nickname;
                    row.Name.text = nickname;
                    row.Name.color = active ? NameActive : NameBlue;
                }
                if (row.Role != null)
                {
                    row.Role.text = i < roles.Count ? roles[i] : string.Empty;
                    row.Role.color = RoleColor;
                }
                if (row.Delta != null)
                {
                    row.Delta.text = FormatDelta(score.Delta);
                    row.Delta.color = active ? NameActive : NameBlue;
                }
                if (row.Badge != null)
                {
                    row.Badge.SetActive(active);
                    var badgeRect = row.Badge.transform as RectTransform;
                    if (badgeRect != null)
                    {
                        float halfW = row.Root.sizeDelta.x * 0.5f;
                        float halfH = row.Root.sizeDelta.y * 0.5f;
                        badgeRect.anchoredPosition = new Vector2(-halfW + BadgeLeftOffset, halfH - BadgeTopOffset);
                    }
                }

                row.Root.gameObject.SetActive(true);
            }
        }

        private static int ResolveSelfSeat(List<Api.PlayerScore> scores)
        {
            long myId = PlayerData.Info != null ? PlayerData.Info.PlayerId : 0;
            if (myId != 0)
            {
                string idText = myId.ToString();
                foreach (var score in scores)
                {
                    if (string.Equals(score.UserId, idText)) return score.Seat;
                }
            }

            var room = TableManager.Room;
            if (room != null && room.Seats != null && myId != 0)
            {
                var self = room.Seats.Find(s => s.PlayerId == myId);
                if (self != null) return self.Seat;
            }
            return scores[0].Seat;
        }

        private static List<Api.PlayerScore> FindBySeat(List<Api.PlayerScore> scores, int seat)
        {
            foreach (var score in scores)
            {
                if (score.Seat == seat) return new List<Api.PlayerScore> { score };
            }
            return null;
        }

        /// <summary>按上家/本家/下家顺序排列三名玩家；人数不是三人时按座位号兜底。</summary>
        private static List<Api.PlayerScore> BuildOrder(List<Api.PlayerScore> scores, int selfSeat, out List<string> roles)
        {
            var ordered = new List<Api.PlayerScore>();
            roles = new List<string>();

            if (scores.Count == 3)
            {
                var prev = FindBySeat(scores, (selfSeat + 2) % 3);
                var self = FindBySeat(scores, selfSeat % 3);
                var next = FindBySeat(scores, (selfSeat + 1) % 3);
                if (prev != null && self != null && next != null)
                {
                    ordered.Add(prev[0]);
                    ordered.Add(self[0]);
                    ordered.Add(next[0]);
                    roles.Add("上家");
                    roles.Add("本家");
                    roles.Add("下家");
                    return ordered;
                }
            }

            var sorted = new List<Api.PlayerScore>(scores);
            sorted.Sort((a, b) => a.Seat.CompareTo(b.Seat));
            foreach (var score in sorted)
            {
                ordered.Add(score);
                if (score.Seat == selfSeat) roles.Add("本家");
                else if (score.Seat < selfSeat) roles.Add("上家");
                else roles.Add("下家");
            }
            return ordered;
        }

        private static int ResolveWinnerSeat(Api.SessionResult result, List<Api.PlayerScore> scores)
        {
            if (result.Ranks != null)
            {
                for (int seat = 0; seat < result.Ranks.Count; seat++)
                {
                    if (result.Ranks[seat] == 1) return seat;
                }
            }

            int bestSeat = -1;
            int bestDelta = 0;
            foreach (var score in scores)
            {
                if (score.Delta > bestDelta)
                {
                    bestDelta = score.Delta;
                    bestSeat = score.Seat;
                }
            }
            return bestSeat;
        }

        private void OnAgainClicked()
        {
            var callback = OnPlayAgain;
            Close();
            callback?.Invoke();
        }

        private void OnScreenshotClicked()
        {
            if (_savingScreenshot) return;
            StartCoroutine(CaptureAndSaveScreenshot());
        }

        private IEnumerator CaptureAndSaveScreenshot()
        {
            _savingScreenshot = true;
            SetButtonsInteractable(false);
            yield return new WaitForEndOfFrame();

            Texture2D shot = null;
            bool success = false;
            string error = null;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (shot == null)
                {
                    error = "截图失败，请重试";
                }
                else
                {
                    byte[] png = shot.EncodeToPNG();
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
                    success = SaveScreenshotToAlbum(png);
#else
                    success = SaveScreenshotToLocal(png, out error);
#endif
                }
            }
            catch (Exception e)
            {
                error = e.Message;
                Debug.LogWarning("[Screenshot] 截图异常: " + e);
            }
            finally
            {
                if (shot != null) Destroy(shot);
            }

            if (success)
            {
                AppBootstrap.ShowToast("截图已保存");
                yield return new WaitForSecondsRealtime(2f);
            }
            else
            {
                AppBootstrap.ShowToast("保存失败：" + (string.IsNullOrEmpty(error) ? "请重试" : error));
            }

            SetButtonsInteractable(true);
            _savingScreenshot = false;
        }

        private void SetButtonsInteractable(bool interactable)
        {
            if (_shareButton != null) _shareButton.interactable = interactable;
            if (_screenshotButton != null) _screenshotButton.interactable = interactable;
        }

        private static string ScreenshotFileName()
        {
            return "changpai_zongjiesuan_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
        }

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        private static bool SaveScreenshotToAlbum(byte[] png)
        {
            try
            {
                string path = WX.env.USER_DATA_PATH + "/" + ScreenshotFileName();
                WX.GetFileSystemManager().WriteFileSync(path, png);
                WX.SaveImageToPhotosAlbum(new SaveImageToPhotosAlbumOption
                {
                    filePath = path,
                    fail = res => Debug.LogWarning("[Screenshot] 保存相册失败: " +
                                                   (res != null ? res.errMsg : "未知错误")),
                });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Screenshot] 保存相册异常: " + e);
                return false;
            }
        }
#else
        private static bool SaveScreenshotToLocal(byte[] png, out string error)
        {
            error = null;
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "Screenshots");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, ScreenshotFileName());
                File.WriteAllBytes(path, png);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                Debug.LogWarning("[Screenshot] 保存截图异常: " + e);
                return false;
            }
        }
#endif

        private static string FormatDelta(int delta)
        {
            return delta > 0 ? "+" + delta : delta.ToString();
        }
    }
}
