using System;
using UnityEngine;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Core
{
    /// <summary>微信授权得到的用户资料。</summary>
    public sealed class WxUserProfile
    {
        public string Nickname = string.Empty;
        public string AvatarUrl = string.Empty;
    }

    /// <summary>
    /// 微信小游戏登录与用户信息授权：
    /// 1) 启动时自动发起隐私授权并检查 userInfo 授权状态；
    /// 2) 已授权过时直接用 wx.getUserInfo 取昵称/头像；
    /// 3) 未授权时在登录按钮位置覆盖透明授权按钮，点击登录按钮即拉起头像昵称授权；
    /// 4) wx.login 换取一次性 code，由服务端 jscode2session 换 openid。
    /// 编辑器/PC 环境不访问微信接口，调用方按设备登录兜底。
    /// </summary>
    public static class WxUserAuth
    {
        public static bool IsMiniGameRuntime
        {
            get
            {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// 一键修复：清理本地会话后重启小游戏，回到干净的启动流程。
        /// 编辑器/PC 没有微信环境，调用方自行做重连兜底。
        /// </summary>
        public static void RestartMiniGame()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                WX.RestartMiniProgram(new RestartMiniProgramOption());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WxAuth] 重启小游戏失败: " + e.Message);
            }
#endif
        }

        /// <summary>
        /// 登录界面启动时调用：自动发起隐私授权并准备用户资料。
        /// 已授权：读取昵称/头像后通过 onProfile 回调；
        /// 未授权：在登录按钮位置创建透明授权按钮，用户点击登录按钮时由微信拉起头像昵称授权，
        /// 授权完成后通过 onProfile 回调，同时通过 onTap 通知界面继续登录。
        /// </summary>
        public static void Prepare(Rect buttonRect, Action<WxUserProfile> onProfile, Action onTap)
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                WX.RequirePrivacyAuthorize(new RequirePrivacyAuthorizeOption
                {
                    success = _ => ReadSetting(buttonRect, onProfile, onTap),
                    fail = result =>
                    {
                        Debug.LogWarning("[WxAuth] 隐私授权失败: " + (result != null ? result.errMsg : "unknown"));
                        onProfile?.Invoke(new WxUserProfile());
                    },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WxAuth] 用户信息授权异常: " + e.Message);
                onProfile?.Invoke(new WxUserProfile());
            }
#else
            onProfile?.Invoke(new WxUserProfile());
#endif
        }

        /// <summary>wx.login 获取一次性登录 code。</summary>
        public static void Login(Action<string> onSuccess, Action<string> onFail)
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                WX.Login(new LoginOption
                {
                    success = result =>
                    {
                        if (result == null || string.IsNullOrEmpty(result.code))
                            onFail?.Invoke("微信登录失败：未返回 code");
                        else
                            onSuccess?.Invoke(result.code);
                    },
                    fail = result =>
                    {
                        string error = result != null && !string.IsNullOrEmpty(result.errMsg)
                            ? result.errMsg
                            : "微信登录失败";
                        Debug.LogWarning("[WxAuth] wx.login 失败: " + error);
                        onFail?.Invoke(error);
                    },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WxAuth] wx.login 异常: " + e.Message);
                onFail?.Invoke("微信登录失败");
            }
#else
            onFail?.Invoke("当前环境不支持微信登录");
#endif
        }

        /// <summary>销毁尚未点击的授权按钮（离开登录界面时调用）。</summary>
        public static void CancelPending()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            DestroyButton();
#endif
        }

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        private static WXUserInfoButton _button;

        private static void ReadSetting(Rect buttonRect, Action<WxUserProfile> onProfile, Action onTap)
        {
            WX.GetSetting(new GetSettingOption
            {
                success = result =>
                {
                    bool authorized = result != null
                        && result.authSetting != null
                        && result.authSetting.TryGetValue("scope.userInfo", out bool granted)
                        && granted;

                    Debug.Log("[WxAuth] scope.userInfo 已授权=" + authorized);
                    if (authorized) ReadUserInfo(onProfile);
                    else CreateAuthButton(buttonRect, onProfile, onTap);
                },
                fail = result =>
                {
                    Debug.LogWarning("[WxAuth] 读取授权状态失败: " + (result != null ? result.errMsg : "unknown"));
                    onProfile?.Invoke(new WxUserProfile());
                },
            });
        }

        private static void ReadUserInfo(Action<WxUserProfile> onDone)
        {
            WX.GetUserInfo(new GetUserInfoOption
            {
                lang = "zh_CN",
                withCredentials = false,
                success = result =>
                {
                    var profile = result != null ? ToProfile(result.userInfo) : new WxUserProfile();
                    LogProfile("getUserInfo", profile);
                    onDone?.Invoke(profile);
                },
                fail = result =>
                {
                    Debug.LogWarning("[WxAuth] 获取用户信息失败: " + (result != null ? result.errMsg : "unknown"));
                    onDone?.Invoke(new WxUserProfile());
                },
            });
        }

        /// <summary>在登录按钮位置创建透明的微信授权按钮，用户点击登录按钮时拉起头像昵称授权。</summary>
        private static void CreateAuthButton(Rect buttonRect, Action<WxUserProfile> onProfile, Action onTap)
        {
            DestroyButton();

            int width = Mathf.Max(1, Mathf.RoundToInt(buttonRect.width));
            int height = Mathf.Max(1, Mathf.RoundToInt(buttonRect.height));
            int x = Mathf.RoundToInt(buttonRect.xMin);
            // 微信按钮以屏幕左上角为原点，Unity 屏幕坐标以左下角为原点。
            int y = Mathf.RoundToInt(Screen.height - buttonRect.yMax);

            try
            {
                _button = WXBase.CreateUserInfoButton(x, y, width, height, "zh_CN", false);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WxAuth] 创建授权按钮失败: " + e.Message);
                _button = null;
            }

            if (_button == null)
            {
                Debug.LogWarning("[WxAuth] 当前基础库不支持用户信息授权按钮");
                onProfile?.Invoke(new WxUserProfile());
                return;
            }

            _button.OnTap(result =>
            {
                DestroyButton();
                var profile = result != null ? ToProfile(result.userInfo) : new WxUserProfile();
                LogProfile("userInfoButton", profile);
                // 首次授权时按钮回调可能只返回昵称、头像为空；此时 scope.userInfo 已生效，
                // 再取一次 userInfo（老账号“已授权”分支走的就是这条路径，通常能拿到头像）。
                RefreshMissingAvatar(profile, onProfile, onTap);
            });
            _button.Show();
        }

        private static void RefreshMissingAvatar(WxUserProfile fallback, Action<WxUserProfile> onProfile, Action onTap)
        {
            if (!string.IsNullOrEmpty(fallback.AvatarUrl))
            {
                onProfile?.Invoke(fallback);
                onTap?.Invoke();
                return;
            }

            try
            {
                WX.GetUserInfo(new GetUserInfoOption
                {
                    lang = "zh_CN",
                    withCredentials = false,
                    success = result =>
                    {
                        var refreshed = result != null ? ToProfile(result.userInfo) : fallback;
                        if (string.IsNullOrEmpty(refreshed.Nickname)) refreshed.Nickname = fallback.Nickname;
                        LogProfile("getUserInfoAfterTap", refreshed);

                        // 仍为空时保留按钮回调的昵称，避免被匿名昵称覆盖。
                        onProfile?.Invoke(string.IsNullOrEmpty(refreshed.AvatarUrl) ? fallback : refreshed);
                        onTap?.Invoke();
                    },
                    fail = _ =>
                    {
                        onProfile?.Invoke(fallback);
                        onTap?.Invoke();
                    },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WxAuth] 补取用户信息异常: " + e.Message);
                onProfile?.Invoke(fallback);
                onTap?.Invoke();
            }
        }

        private static void DestroyButton()
        {
            if (_button == null) return;

            try { _button.OffTap(); } catch { }
            try { _button.Destroy(); } catch { }
            _button = null;
        }

        /// <summary>打印实际拿到的昵称/头像，便于在 vConsole 里判断微信是否返回了脱敏数据。</summary>
        private static void LogProfile(string source, WxUserProfile profile)
        {
            Debug.Log($"[WxAuth] {source} 昵称={profile.Nickname} 头像={(string.IsNullOrEmpty(profile.AvatarUrl) ? "空" : profile.AvatarUrl)}");
        }

        private static WxUserProfile ToProfile(UserInfo info)
        {
            if (info == null) return new WxUserProfile();
            return new WxUserProfile
            {
                Nickname = info.nickName ?? string.Empty,
                AvatarUrl = info.avatarUrl ?? string.Empty,
            };
        }

        private static WxUserProfile ToProfile(WXUserInfo info)
        {
            return new WxUserProfile
            {
                Nickname = info.nickName ?? string.Empty,
                AvatarUrl = info.avatarUrl ?? string.Empty,
            };
        }
#endif
    }
}
