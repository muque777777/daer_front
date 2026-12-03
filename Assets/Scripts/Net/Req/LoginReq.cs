using Api = Daer.Api;
using ChangPai.Proto;

namespace ChangPai.Net
{
    /// <summary>
    /// 登录请求发送端：只负责构建并发送 Req。
    /// 回包由 <see cref="ChangPai.Game.LoginManager"/> 注册 Resp 处理，处理完通过事件抛给界面。
    /// </summary>
    public static class LoginReq
    {
        /// <summary>本次登录请求使用的昵称，回包处理时复用（游客登录为空）。</summary>
        public static string PendingNickname { get; private set; } = string.Empty;

        /// <summary>发起登录请求（账号/游客登录都转换为微信登录的临时 code）。</summary>
        public static void Login(LoginType type, string account, string password)
        {
            string nickname = type == LoginType.Account ? account : string.Empty;
            PendingNickname = nickname;

            var request = new Api.WechatLoginRequest
            {
                Code = string.IsNullOrEmpty(account)
                    ? UnityEngine.SystemInfo.deviceUniqueIdentifier
                    : account,
                Nickname = nickname,
                AvatarUrl = string.Empty,
            };

            GameNet.Req(MessageIds.LoginReq, request);
        }
    }
}
