using System.Text;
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
        /// <summary>本次登录请求使用的昵称，回包处理时复用。</summary>
        public static string PendingNickname { get; private set; } = string.Empty;

        /// <summary>本次登录请求使用的微信头像地址，回包处理时复用。</summary>
        public static string PendingAvatarUrl { get; private set; } = string.Empty;

        /// <summary>
        /// 发起微信登录。code 由 wx.login 获取；为空时（编辑器/PC）退回设备登录，保证本地可联调。
        /// </summary>
        public static void LoginWithWechat(string code, string nickname, string avatarUrl)
        {
            bool wechat = !string.IsNullOrEmpty(code);
            // 未走微信 code 登录时（UseWechatLogin=false）也可能已经从 wx.getUserInfo 拿到昵称/头像，不能丢。
            PendingNickname = SanitizeNickname(nickname);
            PendingAvatarUrl = TrimAvatarUrl(avatarUrl);

            var request = new Api.WechatLoginRequest
            {
                Code = wechat ? code : UnityEngine.SystemInfo.deviceUniqueIdentifier,
                Nickname = PendingNickname,
                AvatarUrl = PendingAvatarUrl,
            };

            GameNet.Req(MessageIds.LoginReq, request);
        }

        /// <summary>
        /// 与服务端资料校验保持一致：昵称只保留字母/数字/空白与常用连接符，最多 32 个字符。
        /// 微信昵称里的 emoji 会导致服务端资料校验失败。
        /// </summary>
        private static string SanitizeNickname(string nickname)
        {
            if (string.IsNullOrEmpty(nickname)) return string.Empty;

            var builder = new StringBuilder(32);
            foreach (char c in nickname)
            {
                if (builder.Length >= 32) break;
                if (char.IsLetterOrDigit(c) || char.IsWhiteSpace(c)
                    || c == '_' || c == '-' || c == '·' || c == '.' || c == '。' || c == '・')
                {
                    builder.Append(c);
                }
            }

            return builder.ToString().Trim();
        }

        private static string TrimAvatarUrl(string avatarUrl)
        {
            string value = (avatarUrl ?? string.Empty).Trim();
            return value.Length > 512 ? value.Substring(0, 512) : value;
        }
    }
}
