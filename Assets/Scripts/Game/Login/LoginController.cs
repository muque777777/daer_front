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
    /// 登录界面（预制件 UI/Panel_Login）：账号/游客/微信（占位）登录，成功后进入大厅。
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

            if (_loginButton != null) _loginButton.onClick.AddListener(() => Submit(LoginType.Account));
            if (_guestButton != null) _guestButton.onClick.AddListener(() => Submit(LoginType.Guest));
            if (_wechatButton != null) _wechatButton.onClick.AddListener(OnWechatClicked);

            if (_versionText != null) _versionText.text = "v1.0.0  Demo";
            SetStatus("输入账号或直接游客登录");

            LoginManager.Init();
            LoginManager.LoginSucceeded += OnLoginSucceeded;
            LoginManager.LoginFailed += OnLoginFailed;
        }

        protected override void OnEnable()
        {
        }

        protected override void Start()
        {
        }

        protected override void Update()
        {
        }

        protected override void OnDisable()
        {
        }

        protected override void OnDestroy()
        {
            LoginManager.LoginSucceeded -= OnLoginSucceeded;
            LoginManager.LoginFailed -= OnLoginFailed;
            LoginManager.Dispose();
        }

        private void OnWechatClicked()
        {
            AppBootstrap.ShowToast("微信授权需接入 WX SDK，先用游客登录");
            Submit(LoginType.Guest);
        }

        private void Submit(LoginType type)
        {
            if (_busy) return;

            string account = _accountInput != null ? _accountInput.text.Trim() : string.Empty;
            string password = _passwordInput != null ? _passwordInput.text : string.Empty;

            if (type == LoginType.Account && string.IsNullOrEmpty(account))
            {
                SetStatus("请输入账号");
                return;
            }

            StartCoroutine(ConnectThenLogin(type, account, password));
        }

        private IEnumerator ConnectThenLogin(LoginType type, string account, string password)
        {
            _busy = true;
            SetButtons(false);

            var net = NetworkManager.Instance;
            if (net == null)
            {
                SetStatus("网络未初始化");
                _busy = false;
                SetButtons(true);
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
                _busy = false;
                SetButtons(true);
                yield break;
            }

            SetStatus("登录中...");
            LoginReq.Login(type, account, password);
        }

        private void OnLoginSucceeded(LoginResp resp)
        {
            SetStatus("登录成功，正在进入大厅...");
            SceneFlow.LoadLobby();
        }

        private void OnLoginFailed(string error)
        {
            SetStatus(error);
            _busy = false;
            SetButtons(true);
        }

        private void SetButtons(bool interactable)
        {
            if (_loginButton != null) _loginButton.interactable = interactable;
            if (_guestButton != null) _guestButton.interactable = interactable;
            if (_wechatButton != null) _wechatButton.interactable = interactable;
        }

        private void SetStatus(string message)
        {
            if (_statusText != null) _statusText.text = message;
        }
    }
}
