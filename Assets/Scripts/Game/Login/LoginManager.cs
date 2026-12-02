using System;
using ChangPai.Net;
using ChangPai.Proto;

namespace ChangPai.Game
{
    /// <summary>
    /// 登录业务管理器：统一发送登录请求并处理回包，
    /// 成功后写入会话与玩家数据，再通过事件通知登录界面。
    /// </summary>
    public static class LoginManager
    {
        /// <summary>登录成功。</summary>
        public static event Action<LoginResp> LoginSucceeded;

        /// <summary>登录失败，参数为可直接展示的错误文案。</summary>
        public static event Action<string> LoginFailed;

        /// <summary>发起登录请求。</summary>
        public static void Login(LoginType type, string account, string password)
        {
            var request = new LoginReq
            {
                LoginType = type,
                Account = account,
                Password = password,
                DeviceId = UnityEngine.SystemInfo.deviceUniqueIdentifier,
            };

            GameNet.Req<LoginResp>(MessageIds.LoginReq, request, resp =>
            {
                PlayerData.SetSession(resp.Token, resp.PlayerId);
                PlayerData.Apply(resp.Player);

                var net = NetworkManager.Instance;
                if (net != null)
                {
                    net.SessionToken = resp.Token;
                    net.PlayerId = resp.PlayerId;
                }

                LoginSucceeded?.Invoke(resp);
            }, error => LoginFailed?.Invoke(error));
        }

        /// <summary>清空事件订阅，由登录界面在销毁时调用。</summary>
        public static void Dispose()
        {
            LoginSucceeded = null;
            LoginFailed = null;
        }
    }
}
