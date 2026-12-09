using System;
using ChangPai.Net;
using ChangPai.Proto;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 登录回包管理器：注册 auth.proto 登录回包的 Resp 处理器，
    /// 收到后写入会话与玩家数据，再通过事件抛给登录界面。
    /// 发送请调用 <see cref="LoginReq"/>。
    /// </summary>
    public static class LoginManager
    {
        /// <summary>登录成功。</summary>
        public static event Action<LoginResp> LoginSucceeded;

        /// <summary>登录失败，参数为可直接展示的错误文案。</summary>
        public static event Action<string> LoginFailed;

        private static bool _initialized;

        /// <summary>注册登录回包处理器，由登录界面在显示时调用。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            GameNet.Resp<Api.WechatLoginResponse>(MessageIds.LoginResp, OnLoginResponse,
                error => LoginFailed?.Invoke(error));
        }

        private static void OnLoginResponse(Api.WechatLoginResponse resp)
        {
            long playerId = ProtoMapper.ParseUserId(resp.UserId);
            var info = ProtoMapper.ToPlayer(resp, LoginReq.PendingNickname, PlayerData.Info);
            if (!string.IsNullOrEmpty(LoginReq.PendingAvatarUrl))
                info.AvatarUrl = LoginReq.PendingAvatarUrl;

            PlayerData.SetSession(resp.Token, playerId);
            PlayerData.Apply(info);

            var net = NetworkManager.Instance;
            if (net != null)
            {
                net.SessionToken = resp.Token;
                net.PlayerId = playerId;
            }

            LoginSucceeded?.Invoke(new LoginResp
            {
                Token = resp.Token,
                PlayerId = playerId,
                Player = info,
            });

            // 登录成功后提前取一次定位，创建/加入房间时随请求上报给服务端做同位置判定。
            ChangPai.Core.LocationService.WarmUp();
        }

        /// <summary>注销回包处理器并清空事件订阅，由登录界面在销毁时调用。</summary>
        public static void Dispose()
        {
            if (_initialized)
            {
                _initialized = false;
                GameNet.Unregister(MessageIds.LoginResp);
            }

            LoginSucceeded = null;
            LoginFailed = null;
        }
    }
}
