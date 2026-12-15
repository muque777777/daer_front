using System;
using System.Collections;
using System.IO;
using System.Text;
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
    /// 本局结算：爆牌类型、番型、各座位得失分与本场累计。
    /// 界面结构全部来自 Panel_GameResult.prefab，这里只负责填充文案与控制显隐。
    /// </summary>
    public sealed class GameResultPanel : UIPanel
    {
        /// <summary>结算参数：本局结果 + 「准备下一局」回调。</summary>
        public sealed class Args
        {
            public Api.GameResult Result;
            public bool CanReadyNext;
            public Action OnReadyNext;
        }

        private sealed class SeatRow
        {
            public RectTransform Root;
            public Text Name;
            public Text Delta;
            public Text Total;
        }

        private const string ContentPath = "Panel/Content/";

        private static readonly Color DeltaPositive = new Color32(0x86, 0xE0, 0xB8, 0xFF);
        private static readonly Color DeltaNegative = new Color32(0xE8, 0x97, 0x8C, 0xFF);

        private readonly SeatRow[] _rows = new SeatRow[3];

        private Text _emptyText;
        private Text _headText;
        private Text _detailText;
        private Text _scoreText;
        private Text _patternText;
        private Text _finalText;

        private Button _screenshotButton;
        private Button _closeButton;
        private Button _readyButton;
        private Button _continueButton;
        private Text _screenshotLabel;

        private Api.GameResult _result;
        private bool _canReadyNext;
        private Action _onReadyNext;
        private bool _savingScreenshot;

        protected override void Awake()
        {
            base.Awake();

            _emptyText = this.FindComponent<Text>(ContentPath + "_txtEmpty");
            _headText = this.FindComponent<Text>(ContentPath + "_txtHead");
            _detailText = this.FindComponent<Text>(ContentPath + "_txtDetail");
            _scoreText = this.FindComponent<Text>(ContentPath + "_txtScore");
            _patternText = this.FindComponent<Text>(ContentPath + "_txtPatterns");
            _finalText = this.FindComponent<Text>(ContentPath + "_txtFinal");

            for (int i = 0; i < _rows.Length; i++)
            {
                string rowPath = ContentPath + "Seat" + i;
                _rows[i] = new SeatRow
                {
                    Root = this.FindComponent<RectTransform>(rowPath),
                    Name = this.FindComponent<Text>(rowPath + "/Name"),
                    Delta = this.FindComponent<Text>(rowPath + "/Delta"),
                    Total = this.FindComponent<Text>(rowPath + "/Total"),
                };
            }

            _screenshotButton = this.FindComponent<Button>(ContentPath + "Actions/BtnScreenshot");
            _closeButton = this.FindComponent<Button>(ContentPath + "Actions/BtnClose");
            _readyButton = this.FindComponent<Button>(ContentPath + "Actions/BtnReadyNext");
            _continueButton = this.FindComponent<Button>(ContentPath + "Actions/BtnContinue");

            if (_screenshotButton != null)
            {
                _screenshotButton.onClick.AddListener(OnScreenshotClicked);
                _screenshotLabel = _screenshotButton.FindButtonLabel();
            }
            if (_closeButton != null) _closeButton.onClick.AddListener(Close);
            if (_readyButton != null) _readyButton.onClick.AddListener(OnReadyNextClicked);
            if (_continueButton != null) _continueButton.onClick.AddListener(Close);

            HideAll();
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

        private void HideAll()
        {
            Hide(_emptyText);
            Hide(_headText);
            Hide(_detailText);
            Hide(_scoreText);
            Hide(_patternText);
            Hide(_finalText);

            for (int i = 0; i < _rows.Length; i++)
            {
                if (_rows[i]?.Root != null) _rows[i].Root.gameObject.SetActive(false);
            }

            SetVisible(_closeButton, false);
            SetVisible(_readyButton, false);
            SetVisible(_continueButton, false);
        }

        private static void Hide(Text text)
        {
            if (text != null) text.gameObject.SetActive(false);
        }

        private void Render()
        {
            HideAll();

            float y = 460f;

            if (_result == null)
            {
                Show(_emptyText, y);
                LayoutButtons();
                return;
            }

            string reason = ReasonName(_result.Reason);
            string round = _result.Round > 0 ? $"第 {_result.Round} 局" : "本局";
            if (_headText != null)
            {
                _headText.text = $"{round} · {reason}";
                Show(_headText, y);
            }
            y -= 70f;

            var detail = new StringBuilder();
            if (_result.WinnerSeat >= 0) detail.Append("胡牌座位 ").Append(_result.WinnerSeat).Append("    ");
            if (_result.DiscarderSeat >= 0) detail.Append("点炮座位 ").Append(_result.DiscarderSeat).Append("    ");
            if (!string.IsNullOrEmpty(_result.BaoType)) detail.Append("爆牌 ").Append(_result.BaoType).Append("    ");
            if (!string.IsNullOrEmpty(_result.Special)) detail.Append("特殊胡 ").Append(_result.Special).Append("    ");
            if (!string.IsNullOrEmpty(_result.Tier)) detail.Append("台数 ").Append(_result.Tier);
            if (_detailText != null)
            {
                _detailText.text = detail.ToString();
                Show(_detailText, y);
            }
            y -= 56f;

            string score = $"番数 {_result.Fan}    胡数 {_result.HuShu}    底分 {_result.Points}";
            if (_result.RedCount > 0) score += $"    红牌 {_result.RedCount}";
            if (_scoreText != null)
            {
                _scoreText.text = score;
                Show(_scoreText, y);
            }
            y -= 60f;

            var seats = TableManager.Room != null ? TableManager.Room.Seats : null;
            int count = Mathf.Max(_result.Deltas.Count, _result.TotalDeltas.Count);
            for (int seat = 0; seat < _rows.Length && seat < count; seat++)
            {
                var row = _rows[seat];
                if (row?.Root == null) continue;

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

                if (row.Name != null) row.Name.text = $"{seat}号位  {nickname}";
                if (row.Delta != null)
                {
                    row.Delta.text = $"本局 {FormatDelta(delta)}";
                    row.Delta.color = delta >= 0 ? DeltaPositive : DeltaNegative;
                }
                if (row.Total != null) row.Total.text = $"本场累计 {FormatDelta(total)}";

                row.Root.gameObject.SetActive(true);
                row.Root.anchoredPosition = new Vector2(0f, y);
                y -= 108f;
            }

            if (_result.Patterns.Count > 0 && _patternText != null)
            {
                var patterns = new StringBuilder("番型：");
                bool first = true;
                foreach (var pattern in _result.Patterns)
                {
                    // 爆牌类型（天爆/地爆/顶爆）已在上方「爆牌」展示，番型里不再重复
                    if (pattern == "天爆" || pattern == "地爆" || pattern == "顶爆") continue;
                    if (!first) patterns.Append("、");
                    patterns.Append(PatternName(pattern));
                    first = false;
                }

                if (!first)
                {
                    _patternText.text = patterns.ToString();
                    Show(_patternText, y);
                    y -= 60f;
                }
            }

            if (_result.FinalRound && _finalText != null)
            {
                _finalText.gameObject.SetActive(true);
                _finalText.rectTransform.anchoredPosition = new Vector2(0f, y);
            }

            LayoutButtons();
        }

        private static void Show(Text text, float y)
        {
            if (text == null) return;
            text.gameObject.SetActive(true);
            text.rectTransform.anchoredPosition = new Vector2(0f, y);
        }

        private static void SetVisible(Button button, bool visible)
        {
            if (button != null) button.gameObject.SetActive(visible);
        }

        private void LayoutButtons()
        {
            bool triple = _canReadyNext;

            SetButton(_screenshotButton, true,
                triple ? new Vector2(-270f, -460f) : new Vector2(-140f, -460f),
                triple ? new Vector2(220f, 72f) : new Vector2(240f, 72f));
            SetButton(_closeButton, triple, new Vector2(0f, -460f), new Vector2(200f, 72f));
            SetButton(_readyButton, triple, new Vector2(270f, -460f), new Vector2(240f, 72f));
            SetButton(_continueButton, !triple, new Vector2(140f, -460f), new Vector2(240f, 72f));
        }

        private static void SetButton(Button button, bool visible, Vector2 position, Vector2 size)
        {
            if (button == null) return;

            button.gameObject.SetActive(visible);
            if (!visible) return;

            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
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

        // 结算名堂显示：名称后面直接接该名堂的番数（与服务端 scoring.go 一致）。
        private static readonly System.Collections.Generic.Dictionary<string, string> PatternLabels =
            new System.Collections.Generic.Dictionary<string, string>
            {
                { "self_draw", "自摸X1" },
                { "qia_hu", "恰胡" },
                { "luan_hu", "乱胡" },
                { "red_hu", "红胡X2" },
                { "black_hu", "黑胡X10" },
                { "gui", "归X2" },
                { "circle", "圈X2" },
                { "red_circle", "红圈X2" },
                { "air_fly", "天飞X2" },
                { "black_opening", "黑开X4" },
                { "three_long_four_kan", "三垅四坎" },
                { "three_zhao", "三招" },
                { "kun_hu", "坤胡X4" },
                { "kun_gui", "困归X4" },
                { "red_bottom", "红底X1" },
                { "red_bottom_follow", "红底跟X1" },
                { "hall_bottom_gui", "堂底归X2" },
                { "qr_code", "二维码X2" },
                { "bao_hu", "爆胡X2" },
                { "sha_bao", "杀爆X2" },
                { "ding_bao_hu", "顶爆胡X4" },
            };

        private static string PatternName(string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return "";
            return PatternLabels.TryGetValue(pattern, out var label) ? label : pattern;
        }
    }
}
