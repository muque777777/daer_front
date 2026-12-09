using System.Collections;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 登录界面（预制件 UI/Panel_Login）：只保留「微信登录」入口。
    /// 编辑器/PC 下没有微信环境，点击后按设备登录兜底，方便本地联调。
    /// 控件字段与获取代码由 PanelScriptGenerator 按 _btn / _txt / _input 前缀生成，
    /// 放在「自动生成」区域中，可直接用 Inspector 的「刷新组件获取」重新生成。
    /// </summary>
    public class LoginController : UIPanel
    {
        #region 自动生成：控件引用（刷新会整体替换）
        /// <summary>控件：LoginCard/_inputAccount（InputField），用途：待补充。</summary>
        private InputField _accountInput;
        /// <summary>控件：LoginCard/_inputPassword（InputField），用途：待补充。</summary>
        private InputField _passwordInput;
        /// <summary>控件：LoginCard/_btnLogin（Button），用途：待补充。</summary>
        private Button _loginButton;
        /// <summary>控件：LoginCard/_btnGuest（Button），用途：待补充。</summary>
        private Button _guestButton;
        /// <summary>控件：LoginCard/_btnWechat（Button），用途：待补充。</summary>
        private Button _wechatButton;
        /// <summary>控件：LoginCard/_txtStatus（Text），用途：待补充。</summary>
        private Text _statusText;
        /// <summary>控件：_txtVersion（Text），用途：待补充。</summary>
        private Text _versionText;
        #endregion

        private bool _busy;
        private WxUserProfile _profile;
        private bool _profilePrepared;

        protected override void Awake()
        {
            base.Awake();

            #region 自动生成：控件获取（刷新会整体替换）
            _accountInput = this.FindComponent<InputField>("LoginCard/_inputAccount");
            _passwordInput = this.FindComponent<InputField>("LoginCard/_inputPassword");
            _loginButton = this.FindComponent<Button>("LoginCard/_btnLogin");
            _guestButton = this.FindComponent<Button>("LoginCard/_btnGuest");
            _wechatButton = this.FindComponent<Button>("LoginCard/_btnWechat");
            _statusText = this.FindComponent<Text>("LoginCard/_txtStatus");
            _versionText = this.FindComponent<Text>("_txtVersion");
            #endregion

            // 小游戏只保留微信登录：隐藏账号、密码、账号登录和游客登录入口。
            HideControl(_accountInput);
            HideControl(_passwordInput);
            HideControl(_loginButton);
            HideControl(_guestButton);
            CenterWechatButton();

            if (_wechatButton != null) _wechatButton.onClick.AddListener(OnWechatClicked);

            if (_versionText != null) _versionText.text = "v1.0.0  Demo";
            SetStatus("点击「微信登录」进入游戏");

            LoginManager.Init();
            LoginManager.LoginSucceeded += OnLoginSucceeded;
            LoginManager.LoginFailed += OnLoginFailed;
        }

        protected override void OnEnable()
        {
        }

        protected override void Start()
        {
            // 启动即发起隐私授权：已授权时预取昵称/头像，未授权时在登录按钮上准备头像昵称授权。
            if (WxUserAuth.IsMiniGameRuntime) StartCoroutine(PrepareWechatRoutine());
        }

        protected override void Update()
        {
        }

        protected override void OnDisable()
        {
        }

        protected override void OnDestroy()
        {
            WxUserAuth.CancelPending();
            LoginManager.LoginSucceeded -= OnLoginSucceeded;
            LoginManager.LoginFailed -= OnLoginFailed;
            LoginManager.Dispose();
        }

        /// <summary>启动后自动发起微信隐私授权，并在登录按钮位置准备头像昵称授权。</summary>
        private IEnumerator PrepareWechatRoutine()
        {
            // 等一帧确保按钮布局完成，透明授权按钮才能准确覆盖登录按钮。
            yield return null;

            _profile = null;
            _profilePrepared = false;
            WxUserAuth.Prepare(GetWechatButtonRect(),
                profile =>
                {
                    _profile = profile;
                    _profilePrepared = true;
                },
                OnWechatClicked);
        }

        private void OnWechatClicked()
        {
            if (_busy) return;
            StartCoroutine(WechatLoginRoutine());
        }

        private IEnumerator WechatLoginRoutine()
        {
            _busy = true;
            SetButtons(false);

            var net = NetworkManager.Instance;
            if (net == null)
            {
                SetStatus("网络未初始化");
                ResetBusy();
                yield break;
            }

            if (!net.IsConnected)
            {
                SetStatus("正在连接服务器...");
                net.Connect();

                float waited = 0f;
                while (!net.IsConnected && waited < 10f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            if (!net.IsConnected)
            {
                SetStatus("连接服务器失败，请稍后重试");
                ResetBusy();
                yield break;
            }

            // 昵称/头像由启动时的授权流程准备：已授权则已预取；未授权则点击登录按钮时由微信授权返回。
            if (WxUserAuth.IsMiniGameRuntime)
            {
                float waited = 0f;
                while (!_profilePrepared && waited < 5f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            string code = string.Empty;
            string codeError = null;
            if (WxUserAuth.IsMiniGameRuntime)
            {
                SetStatus("正在微信登录...");
                bool codeDone = false;
                WxUserAuth.Login(result =>
                {
                    code = result;
                    codeDone = true;
                }, error =>
                {
                    codeError = error;
                    codeDone = true;
                });
                while (!codeDone) yield return null;

                if (string.IsNullOrEmpty(code))
                {
                    SetStatus(string.IsNullOrEmpty(codeError) ? "微信登录失败，请重试" : codeError);
                    ResetBusy();
                    yield break;
                }
            }

            SetStatus("登录中...");
            LoginReq.LoginWithWechat(code, _profile != null ? _profile.Nickname : string.Empty,
                _profile != null ? _profile.AvatarUrl : string.Empty);
        }

        private void OnLoginSucceeded(LoginResp resp)
        {
            SetStatus("登录成功，正在进入大厅...");
            SceneFlow.LoadLobby();
        }

        private void OnLoginFailed(string error)
        {
            SetStatus(error);
            ResetBusy();
        }

        private void ResetBusy()
        {
            _busy = false;
            SetButtons(true);
        }

        private void SetButtons(bool interactable)
        {
            if (_wechatButton != null) _wechatButton.interactable = interactable;
        }

        private void SetStatus(string message)
        {
            if (_statusText != null) _statusText.text = message;
        }

        private static void HideControl(Component control)
        {
            if (control != null) control.gameObject.SetActive(false);
        }

        /// <summary>其余入口隐藏后，把微信登录按钮移到卡片中间（卡片高 920，按钮高 118）。</summary>
        private void CenterWechatButton()
        {
            var rect = _wechatButton != null ? _wechatButton.transform as RectTransform : null;
            if (rect != null) rect.anchoredPosition = new Vector2(0f, -400f);
        }

        /// <summary>微信透明授权按钮需要覆盖在 Unity 登录按钮上，这里换算成屏幕坐标区域。</summary>
        private Rect GetWechatButtonRect()
        {
            var rect = _wechatButton != null ? _wechatButton.transform as RectTransform : null;
            if (rect == null)
                return new Rect(Screen.width * 0.5f - 200f, Screen.height * 0.35f, 400f, 96f);

            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);

            var canvas = rect.GetComponentInParent<Canvas>();
            var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;

            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
