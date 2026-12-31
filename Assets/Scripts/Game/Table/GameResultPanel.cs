using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ChangPai.Core;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Api = Daer.Api;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Game
{
    /// <summary>
    /// 单局结算：按「结算/Mockup.png」效果图排版。
    /// 左侧三张玩家信息卡（当前胡牌/得分最高座位用橙色高亮 + 堂出角标），
    /// 右侧胡息面板显示胡息/番数/名堂，底部为分享与继续游戏按钮。
    /// 界面结构全部来自 Panel_GameResult.prefab，这里只负责填充文案与控制显隐。
    /// </summary>
    public sealed class GameResultPanel : UIPanel, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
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
            public Image CardImage;
            public Image Avatar;
            public Text Name;
            public Text Delta;
            public GameObject[] Badges;
        }

        private const string ContentPath = "Panel/Content/";
        private const string CallsPath = "";

        private static readonly Color NameBlue = new Color32(0x2B, 0x57, 0xA3, 0xFF);
        private static readonly Color NameActive = new Color32(0xA3, 0x3D, 0x1C, 0xFF);

        private readonly SeatRow[] _rows = new SeatRow[3];

        private Image _imgBg;
        private Image _huxiBg;
        private Text _emptyText;
        private Text _hintText;
        private Text _txtHuShu;
        private Text _txtFan;
        private Text _txtMing;

        private Button _screenshotButton;
        private Button _closeButton;
        private Button _readyButton;
        private Button _continueButton;

        private Api.GameResult _result;
        private bool _canReadyNext;
        private Action _onReadyNext;
        private bool _savingScreenshot;

        // 长按空白处查看牌局详情：按住超过阈值后隐藏结算内容露出牌桌，松手恢复。
        private const float LongPressSeconds = 0.2f;
        private bool _pressHeld;
        private float _pressStartTime;
        private bool _peeking;
        private readonly List<GameObject> _peekHidden = new List<GameObject>();

        protected override void Awake()
        {
            base.Awake();

            // 根节点挂一张全屏透明图接收空白处点击，子节点按钮会优先响应自身点击。
            var hit = GetComponent<Image>();
            if (hit == null) hit = gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;

            _imgBg = this.FindComponent<Image>(CallsPath + "_imgBg");
            _huxiBg = this.FindComponent<Image>(CallsPath + "_trHuxi");
            _emptyText = this.FindComponent<Text>(CallsPath + "_txtEmpty");
            _hintText = this.FindComponent<Text>(CallsPath + "_txtHint");
            _txtHuShu = this.FindComponent<Text>(CallsPath + "_trHuxi/TxtHuShu");
            _txtFan = this.FindComponent<Text>(CallsPath + "_trHuxi/TxtFan");
            _txtMing = this.FindComponent<Text>(CallsPath + "_trHuxi/TxtMing");

            for (int i = 0; i < _rows.Length; i++)
            {
                string rowPath = CallsPath + "_trCards/Seat" + i;
                var root = this.FindComponent<RectTransform>(rowPath);
                var badge = root != null ? root.Find("Badge") : null;
                var badgeText = root != null ? root.Find("BadgeText") : null;
                _rows[i] = new SeatRow
                {
                    Root = root,
                    CardImage = root != null ? root.GetComponent<Image>() : null,
                    Avatar = this.FindComponent<Image>(rowPath + "/Avatar"),
                    Name = this.FindComponent<Text>(rowPath + "/Name"),
                    Delta = this.FindComponent<Text>(rowPath + "/Delta"),
                    Badges = new[]
                    {
                        badge != null ? badge.gameObject : null,
                        badgeText != null ? badgeText.gameObject : null,
                    },
                };
            }

            _screenshotButton = this.FindComponent<Button>(CallsPath + "Actions/BtnScreenshot");
            _closeButton = this.FindComponent<Button>(CallsPath + "Actions/BtnClose");
            _readyButton = this.FindComponent<Button>(CallsPath + "Actions/BtnReadyNext");
            _continueButton = this.FindComponent<Button>(CallsPath + "Actions/BtnContinue");

            if (_screenshotButton != null) _screenshotButton.onClick.AddListener(OnScreenshotClicked);
            if (_closeButton != null) _closeButton.onClick.AddListener(Close);
            if (_readyButton != null) _readyButton.onClick.AddListener(OnReadyNextClicked);
            if (_continueButton != null) _continueButton.onClick.AddListener(Close);

            ApplyLayout();
            HideAll();
        }

        /// <summary>
        /// 按效果图（Result/Mockup.png）在运行时固定文字/图标位置：
        /// 名字在头像右侧左对齐、分数在卡片内右侧右对齐、堂出角标贴卡片左上角、胡息面板数值紧跟各自标签右侧。
        /// 不依赖预制件里容易写错的锚点偏移，保证运行时一定对齐。
        /// </summary>
        private void ApplyLayout()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                var row = _rows[i];
                if (row?.Root == null) continue;
                float halfW = row.Root.sizeDelta.x * 0.5f;
                float halfH = row.Root.sizeDelta.y * 0.5f;

                if (row.Avatar != null)
                {
                    row.Avatar.rectTransform.anchoredPosition = new Vector2(-146.7f, 0.5f);
                    row.Avatar.rectTransform.sizeDelta = new Vector2(90f, 90f);
                }
                var frame = row.Root.Find("AvatarFrame") as RectTransform;
                if (frame != null)
                {
                    frame.anchoredPosition = new Vector2(-146.7f, 0.5f);
                    frame.sizeDelta = new Vector2(100f, 100f);
                }
                var coin = row.Root.Find("Coin") as RectTransform;
                if (coin != null) coin.anchoredPosition = new Vector2(-62f, -23.5f);

                if (row.Name != null)
                {
                    row.Name.alignment = TextAnchor.MiddleLeft;
                    row.Name.fontSize = 30;
                    row.Name.rectTransform.anchoredPosition = new Vector2(halfW - 80f, 30f);
                }
                if (row.Delta != null)
                {
                    row.Delta.alignment = TextAnchor.MiddleRight;
                    row.Delta.fontSize = 60;
                    row.Delta.rectTransform.anchoredPosition = new Vector2(192f - halfW, -27f);
                }

                var badge = row.Root.Find("Badge") as RectTransform;
                if (badge != null) badge.anchoredPosition = new Vector2(-182.7f, halfH - 25.65f);
                var badgeText = row.Root.Find("BadgeText") as RectTransform;
                if (badgeText != null) badgeText.anchoredPosition = new Vector2(-182.7f, halfH - 25.65f);
            }

            if (_txtHuShu != null)
            {
                _txtHuShu.alignment = TextAnchor.MiddleLeft;
                _txtHuShu.fontSize = 32;
                _txtHuShu.rectTransform.anchoredPosition = new Vector2(131.9f, 267.9f);
            }
            if (_txtFan != null)
            {
                _txtFan.alignment = TextAnchor.MiddleLeft;
                _txtFan.fontSize = 32;
                _txtFan.rectTransform.anchoredPosition = new Vector2(331.1f, 267.9f);
            }
            if (_txtMing != null)
            {
                _txtMing.alignment = TextAnchor.MiddleLeft;
                _txtMing.fontSize = 32;
                _txtMing.rectTransform.anchoredPosition = new Vector2(131.9f, 196.6f);
            }
            if (_hintText != null)
            {
                _hintText.alignment = TextAnchor.MiddleCenter;
                _hintText.rectTransform.anchoredPosition = new Vector2(0f, -372f);
            }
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

            _pressHeld = false;
            EndPeek();
            Render();
        }

        protected override void Update()
        {
            base.Update();
            if (_pressHeld && !_peeking && Time.unscaledTime - _pressStartTime >= LongPressSeconds)
            {
                BeginPeek();
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsOpen || _peeking || _result == null) return;
            _pressHeld = true;
            _pressStartTime = Time.unscaledTime;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressHeld = false;
            if (_peeking) EndPeek();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _pressHeld = false;
            if (_peeking) EndPeek();
        }

        /// <summary>长按空白处：暂时隐藏结算界面所有内容，露出底下的牌桌和已摊开的手牌。</summary>
        private void BeginPeek()
        {
            if (_peeking) return;
            _peeking = true;
            _peekHidden.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i).gameObject;
                if (!child.activeSelf) continue;
                _peekHidden.Add(child);
                child.SetActive(false);
            }
        }

        /// <summary>松手：恢复结算界面内容。</summary>
        private void EndPeek()
        {
            if (!_peeking) return;
            _peeking = false;
            for (int i = 0; i < _peekHidden.Count; i++)
            {
                if (_peekHidden[i] != null) _peekHidden[i].SetActive(true);
            }
            _peekHidden.Clear();
        }

        protected override void OnClose()
        {
            _pressHeld = false;
            EndPeek();
        }

        private void HideAll()
        {
            Hide(_emptyText);
            Hide(_hintText);
            Hide(_txtHuShu);
            Hide(_txtFan);
            Hide(_txtMing);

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
            LayoutButtons();

            if (_result == null)
            {
                ApplyTheme(false);
                if (_emptyText != null) _emptyText.gameObject.SetActive(true);
                return;
            }

            ApplyTheme(IsSelfLose(_result));

            var seats = TableManager.Room != null ? TableManager.Room.Seats : null;
            int count = Mathf.Max(_result.Deltas.Count, _result.TotalDeltas.Count);
            if (count < _rows.Length) count = _rows.Length;

            int activeSeat = ResolveActiveSeat();

            for (int seat = 0; seat < _rows.Length && seat < count; seat++)
            {
                var row = _rows[seat];
                if (row?.Root == null) continue;

                int delta = seat < _result.Deltas.Count ? _result.Deltas[seat] : 0;
                bool active = seat == activeSeat;

                string nickname = $"座位 {seat}";
                string avatarUrl = null;
                if (seats != null)
                {
                    foreach (var item in seats)
                    {
                        if (item.Seat != seat) continue;
                        if (!string.IsNullOrEmpty(item.Nickname)) nickname = item.Nickname;
                        avatarUrl = item.AvatarUrl;
                        break;
                    }
                }

                if (row.CardImage != null)
                {
                    // 高亮卡美术比普通卡大一圈（含外发光），按美术比例切换行尺寸，避免拉伸变形。
                    row.Root.sizeDelta = active ? new Vector2(452.3f, 170.5f) : new Vector2(436.7f, 154.8f);
                    GameArt.Apply(row.CardImage, active ? "Result/ResultPlayerCardActive" : "Result/ResultPlayerCard");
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
                    row.Name.text = nickname;
                    row.Name.color = active ? NameActive : NameBlue;
                }
                if (row.Delta != null)
                {
                    row.Delta.text = FormatDelta(delta);
                    row.Delta.color = active ? NameActive : NameBlue;
                }
                if (row.Badges != null)
                {
                    foreach (var badge in row.Badges)
                    {
                        if (badge != null) badge.SetActive(active);
                    }
                }

                row.Root.gameObject.SetActive(true);
            }

            // 行尺寸随高亮状态变化，重新按卡片尺寸对齐行内元素。
            ApplyLayout();

            if (_txtHuShu != null)
            {
                _txtHuShu.text = _result.HuShu.ToString();
                _txtHuShu.gameObject.SetActive(true);
            }
            if (_txtFan != null)
            {
                _txtFan.text = _result.Fan.ToString();
                _txtFan.gameObject.SetActive(true);
            }
            if (_txtMing != null)
            {
                _txtMing.text = BuildMingTang();
                _txtMing.gameObject.SetActive(true);
            }
            if (_hintText != null) _hintText.gameObject.SetActive(true);
        }

        /// <summary>根据自己本局得失分切换橙色（赢）或蓝色（输）结算主题。</summary>
        private void ApplyTheme(bool lose)
        {
            if (_imgBg != null)
                GameArt.Apply(_imgBg, lose ? "Result/LoseResultBg" : "Result/ResultBg");
            if (_huxiBg != null)
                GameArt.Apply(_huxiBg, lose ? "Result/LoseResultHuxiBg" : "Result/ResultHuxiBg");
        }

        private static bool IsSelfLose(Api.GameResult result)
        {
            if (result == null || result.Deltas == null) return false;
            long myId = PlayerData.Info != null ? PlayerData.Info.PlayerId : 0;
            if (myId == 0) return false;

            var room = TableManager.Room;
            if (room == null || room.Seats == null) return false;
            int selfSeat = -1;
            foreach (var seat in room.Seats)
            {
                if (seat.PlayerId == myId)
                {
                    selfSeat = seat.Seat;
                    break;
                }
            }
            if (selfSeat < 0 || selfSeat >= result.Deltas.Count) return false;
            return result.Deltas[selfSeat] < 0;
        }

        /// <summary>胡牌座位优先；黄庄/流局时取本局得分最高的正分座位；否则不高亮。</summary>
        private int ResolveActiveSeat()
        {
            if (_result.WinnerSeat >= 0) return _result.WinnerSeat;
            int bestSeat = -1;
            int bestDelta = 0;
            for (int seat = 0; seat < _result.Deltas.Count && seat < _rows.Length; seat++)
            {
                if (_result.Deltas[seat] > bestDelta)
                {
                    bestDelta = _result.Deltas[seat];
                    bestSeat = seat;
                }
            }
            return bestSeat;
        }

        private string BuildMingTang()
        {
            var sb = new StringBuilder();
            bool first = true;
            if (_result.Patterns != null)
            {
                foreach (var pattern in _result.Patterns)
                {
                    // 爆牌类型已并入本面板名堂展示，不再单独显示
                    if (string.IsNullOrEmpty(pattern)) continue;
                    if (!first) sb.Append("  ");
                    sb.Append(PatternName(pattern));
                    first = false;
                }
            }
            if (!string.IsNullOrEmpty(_result.BaoType))
            {
                if (!first) sb.Append("  ");
                sb.Append(_result.BaoType);
                first = false;
            }
            if (!string.IsNullOrEmpty(_result.Special))
            {
                if (!first) sb.Append("  ");
                sb.Append(_result.Special);
                first = false;
            }
            if (first) sb.Append("—");
            return sb.ToString();
        }

        private static void SetVisible(Button button, bool visible)
        {
            if (button != null) button.gameObject.SetActive(visible);
        }

        /// <summary>底部固定两个按钮：分享 + 继续游戏；可准备下一局时「继续游戏」位置改用 BtnReadyNext。</summary>
        private void LayoutButtons()
        {
            SetVisible(_screenshotButton, true);
            SetVisible(_closeButton, false);
            if (_canReadyNext)
            {
                SetVisible(_continueButton, false);
                SetVisible(_readyButton, true);
            }
            else
            {
                SetVisible(_continueButton, true);
                SetVisible(_readyButton, false);
            }
        }

        /// <summary>点击「分享」：截取当前画面并保存到手机相册（微信环境）或本地目录（编辑器）。</summary>
        private void OnScreenshotClicked()
        {
            if (_savingScreenshot) return;
            StartCoroutine(CaptureAndSaveScreenshot());
        }

        private IEnumerator CaptureAndSaveScreenshot()
        {
            _savingScreenshot = true;
            SetScreenshotButtonState(false);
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
                // 冷却 2 秒，避免连续点击保存多张
                yield return new WaitForSecondsRealtime(2f);
            }
            else
            {
                AppBootstrap.ShowToast("保存失败：" + (string.IsNullOrEmpty(error) ? "请重试" : error));
            }

            SetScreenshotButtonState(true);
            _savingScreenshot = false;
        }

        private void SetScreenshotButtonState(bool interactable)
        {
            if (_screenshotButton != null) _screenshotButton.interactable = interactable;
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

        // 结算名堂显示：名称后面直接接该名堂的番数（与服务端 scoring.go 一致）。
        private static readonly Dictionary<string, string> PatternLabels =
            new Dictionary<string, string>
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
