using System;
using System.Collections;
using System.IO;
using System.Text;
using ChangPai.Core;
using ChangPai.Game;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Game
{
    /// <summary>本局结算：爆牌类型、番型、各座位得失分与本场累计。</summary>
    public sealed class GameResultPanel : UIPanel
    {
        /// <summary>结算参数：本局结果 + 「准备下一局」回调。</summary>
        public sealed class Args
        {
            public Api.GameResult Result;
            public bool CanReadyNext;
            public Action OnReadyNext;
        }

        private RectTransform _content;
        private RectTransform _actionsRoot;
        private Api.GameResult _result;
        private bool _canReadyNext;
        private Action _onReadyNext;
        private bool _savingScreenshot;
        private Button _screenshotButton;
        private Text _screenshotLabel;

        protected override void Awake()
        {
            base.Awake();
            RuntimeUi.BuildModal(this, "本局结算", new Vector2(880f, 1200f), out _content);

            _actionsRoot = RuntimeUi.CreateRect("Actions", _content, Vector2.zero, Vector2.zero);
            _actionsRoot.anchorMin = Vector2.zero;
            _actionsRoot.anchorMax = Vector2.one;
            _actionsRoot.offsetMin = Vector2.zero;
            _actionsRoot.offsetMax = Vector2.zero;
        }

        protected override void OnOpen(object args)
        {
            var options = args as Args;
            if (options != null)
            {
                _result = options.Result;
                _canReadyNext = options.CanReadyNext;
                _onReadyNext = options.OnReadyNext;
            }
            else
            {
                _result = args as Api.GameResult;
                _canReadyNext = false;
                _onReadyNext = null;
            }

            Render();
        }

        private void Render()
        {
            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                var child = _content.GetChild(i);
                if (child == _actionsRoot) continue;
                RuntimeUi.Destroy(child.gameObject);
            }

            for (int i = _actionsRoot.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_actionsRoot.GetChild(i).gameObject);

            float y = 460f;

            if (_result == null)
            {
                RuntimeUi.CreateText("Empty", _content, "没有结算数据", 30, RuntimeUi.MutedColor,
                    TextAnchor.MiddleCenter, new Vector2(700f, 60f), new Vector2(0f, y));
                return;
            }

            string reason = ReasonName(_result.Reason);
            string round = _result.Round > 0 ? $"第 {_result.Round} 局" : "本局";
            RuntimeUi.CreateText("Head", _content, $"{round} · {reason}", 34, RuntimeUi.ButtonAccent,
                TextAnchor.MiddleCenter, new Vector2(760f, 60f), new Vector2(0f, y));
            y -= 70f;

            var detail = new StringBuilder();
            if (_result.WinnerSeat >= 0) detail.Append("胡牌座位 ").Append(_result.WinnerSeat).Append("    ");
            if (_result.DiscarderSeat >= 0) detail.Append("点炮座位 ").Append(_result.DiscarderSeat).Append("    ");
            if (!string.IsNullOrEmpty(_result.BaoType)) detail.Append("爆牌 ").Append(_result.BaoType).Append("    ");
            if (!string.IsNullOrEmpty(_result.Special)) detail.Append("特殊胡 ").Append(_result.Special).Append("    ");
            if (!string.IsNullOrEmpty(_result.Tier)) detail.Append("台数 ").Append(_result.Tier);
            RuntimeUi.CreateText("Detail", _content, detail.ToString(), 24, RuntimeUi.TextColor,
                TextAnchor.MiddleCenter, new Vector2(800f, 50f), new Vector2(0f, y));
            y -= 56f;

            string score = $"番数 {_result.Fan}    胡数 {_result.HuShu}    底分 {_result.Points}";
            if (_result.RedCount > 0) score += $"    红牌 {_result.RedCount}";
            RuntimeUi.CreateText("Score", _content, score, 24, RuntimeUi.MutedColor,
                TextAnchor.MiddleCenter, new Vector2(800f, 44f), new Vector2(0f, y));
            y -= 60f;

            var seats = TableManager.Room != null ? TableManager.Room.Seats : null;
            int count = Mathf.Max(_result.Deltas.Count, _result.TotalDeltas.Count);
            for (int seat = 0; seat < count; seat++)
            {
                int delta = seat < _result.Deltas.Count ? _result.Deltas[seat] : 0;
                int total = seat < _result.TotalDeltas.Count ? _result.TotalDeltas[seat] : 0;

                string nickname = $"座位 {seat}";
                if (seats != null)
                {
                    foreach (var item in seats)
                    {
                        if (item.Seat != seat || string.IsNullOrEmpty(item.Nickname)) continue;
                        nickname = item.Nickname;
                        break;
                    }
                }

                var row = RuntimeUi.CreateImage("Seat" + seat, _content, new Color(1f, 1f, 1f, 0.07f),
                    new Vector2(760f, 96f), new Vector2(0f, y));
                RuntimeUi.CreateText("Name", row.transform, $"{seat}号位  {nickname}", 28, RuntimeUi.TextColor,
                    TextAnchor.MiddleLeft, new Vector2(420f, 40f), new Vector2(-140f, 18f));
                RuntimeUi.CreateText("Delta", row.transform, $"本局 {FormatDelta(delta)}", 26,
                    delta >= 0 ? new Color32(0x86, 0xE0, 0xB8, 0xFF) : new Color32(0xE8, 0x97, 0x8C, 0xFF),
                    TextAnchor.MiddleRight, new Vector2(240f, 40f), new Vector2(200f, 18f));
                RuntimeUi.CreateText("Total", row.transform, $"本场累计 {FormatDelta(total)}", 22, RuntimeUi.MutedColor,
                    TextAnchor.MiddleRight, new Vector2(260f, 34f), new Vector2(200f, -22f));

                y -= 108f;
            }

            if (_result.Patterns.Count > 0)
            {
                var patterns = new StringBuilder("番型：");
                for (int i = 0; i < _result.Patterns.Count; i++)
                {
                    if (i > 0) patterns.Append("、");
                    patterns.Append(PatternName(_result.Patterns[i]));
                }
                RuntimeUi.CreateText("Patterns", _content, patterns.ToString(), 24, RuntimeUi.MutedColor,
                    TextAnchor.MiddleCenter, new Vector2(800f, 60f), new Vector2(0f, y), true);
                y -= 60f;
            }

            if (_result.FinalRound)
            {
                RuntimeUi.CreateText("Final", _content, "本场已结束", 28, RuntimeUi.ButtonAccent,
                    TextAnchor.MiddleCenter, new Vector2(500f, 50f), new Vector2(0f, y));
            }

            if (_canReadyNext)
            {
                _screenshotButton = RuntimeUi.CreateButton("Screenshot", _actionsRoot, "保存截图", 26,
                    new Vector2(220f, 72f), new Vector2(-270f, -460f), OnScreenshotClicked,
                    new Color32(0x3A, 0x7B, 0xD5, 0xFF));
                RuntimeUi.CreateButton("Close", _actionsRoot, "关闭", 28, new Vector2(200f, 72f),
                    new Vector2(0f, -460f), Close, RuntimeUi.ButtonColor);
                RuntimeUi.CreateButton("ReadyNext", _actionsRoot, "准备下一局", 26, new Vector2(240f, 72f),
                    new Vector2(270f, -460f), OnReadyNextClicked, RuntimeUi.ButtonAccent);
            }
            else
            {
                _screenshotButton = RuntimeUi.CreateButton("Screenshot", _actionsRoot, "保存截图", 26,
                    new Vector2(240f, 72f), new Vector2(-140f, -460f), OnScreenshotClicked,
                    new Color32(0x3A, 0x7B, 0xD5, 0xFF));
                RuntimeUi.CreateButton("Continue", _actionsRoot, "关闭", 28, new Vector2(240f, 72f),
                    new Vector2(140f, -460f), Close, RuntimeUi.ButtonAccent);
            }

            _screenshotLabel = _screenshotButton != null
                ? _screenshotButton.GetComponentInChildren<Text>()
                : null;
        }

        /// <summary>点击「保存截图」：截取当前画面并保存到手机相册（微信环境）或本地目录（编辑器）。</summary>
        private void OnScreenshotClicked()
        {
            if (_savingScreenshot) return;
            StartCoroutine(CaptureAndSaveScreenshot());
        }

        private IEnumerator CaptureAndSaveScreenshot()
        {
            _savingScreenshot = true;
            SetScreenshotButtonState("保存中…", false);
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
                SetScreenshotButtonState("已保存", false);
                AppBootstrap.ShowToast("截图已保存");
                // 冷却 2 秒，避免连续点击保存多张
                yield return new WaitForSecondsRealtime(2f);
            }
            else
            {
                AppBootstrap.ShowToast("保存失败：" + (string.IsNullOrEmpty(error) ? "请重试" : error));
            }

            SetScreenshotButtonState("保存截图", true);
            _savingScreenshot = false;
        }

        private void SetScreenshotButtonState(string label, bool interactable)
        {
            if (_screenshotButton != null) _screenshotButton.interactable = interactable;
            if (_screenshotLabel != null) _screenshotLabel.text = label;
        }

        private static string ScreenshotFileName()
        {
            return "changpai_jiesuan_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
        }

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        /// <summary>
        /// 写入微信用户目录后调用保存到相册接口。
        /// 注意：微信回调里不能直接操作 Unity UI（可能非主线程导致提示不显示），
        /// 因此这里只负责发起保存，成功提示由外层协程在主线程统一给出。
        /// </summary>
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
        /// <summary>编辑器/非微信平台兜底：保存到 persistentDataPath。</summary>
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

        /// <summary>关闭结算并立即准备下一局（与 H5 一致：关闭弹窗 + 发送 ready）。</summary>
        private void OnReadyNextClicked()
        {
            var callback = _onReadyNext;
            Close();
            callback?.Invoke();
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
                default: return string.IsNullOrEmpty(reason) ? "结算" : reason;
            }
        }

        // 结算名堂显示：名称后面直接接该名堂的倍数（来自名堂倍数表）。
        private static readonly System.Collections.Generic.Dictionary<string, string> PatternLabels =
            new System.Collections.Generic.Dictionary<string, string>
            {
                { "self_draw", "自摸X2" },
                { "qia_hu", "恰胡" },
                { "luan_hu", "乱胡" },
                { "red_hu", "红胡X2" },
                { "black_hu", "黑胡X8/10" },
                { "gui", "归X2" },
                { "circle", "圈X2" },
                { "red_circle", "红圈" },
                { "air_fly", "天飞X2" },
                { "black_opening", "黑开X32/256/40/512" },
                { "three_long_four_kan", "三垅四坎" },
                { "three_zhao", "三招" },
                { "kun_hu", "坤胡X4" },
                { "kun_gui", "困归" },
                { "red_bottom", "红底X2" },
                { "red_bottom_follow", "红底跟" },
                { "hall_bottom_gui", "堂底归" },
                { "qr_code", "二维码X2" },
                { "bao_hu", "爆胡X2" },
                { "sha_bao", "杀爆X2" },
                { "ding_bao_hu", "顶爆胡X2" },
            };

        private static string PatternName(string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return "";
            return PatternLabels.TryGetValue(pattern, out var label) ? label : pattern;
        }
    }
}
