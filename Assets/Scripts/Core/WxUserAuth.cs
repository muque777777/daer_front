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
    /// 1) 已授权过时直接用 wx.getUserInfo 取昵称/头像；
    /// 2) 未授权时在登录按钮位置创建透明授权按钮，用户点击后再取；
    /// 3) wx.login 换取一次性 code，由服务端 jscode2session 换 openid。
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
        /// 获取微信用户资料；无论成功失败都会回调（失败时返回空资料，不影响登录）。
        /// buttonRect 为 Unity 屏幕坐标下的登录按钮区域，用于摆放透明授权按钮；
        /// 需要用户再点一次授权按钮时通过 onNeedTap 通知界面刷新提示。
        /// </summary>
        public static void GetUserProfile(Rect buttonRect, Action<WxUserProfile> onDone, Action onNeedTap = null)
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                WX.RequirePrivacyAuthorize(new RequirePrivacyAuthorizeOption
                {
                    success = _ => ReadSetting(buttonRect, onDone, onNeedTap),
                    fail = result =>
                    {
                        Debug.LogWarning("[WxAuth] 隐私授权失败: " + (result != null ? result.errMsg : "unknown"));
                        onDone?.Invoke(new WxUserProfile());
                    },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WxAuth] 用户信息授权异常: " + e.Message);
                onDone?.Invoke(new WxUserProfile());
            }
#else
            onDone?.Invoke(new WxUserProfile());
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

        private static void ReadSetting(Rect buttonRect, Action<WxUserProfile> onDone, Action onNeedTap)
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
                    if (authorized) ReadUserInfo(onDone);
                    else CreateAuthButton(buttonRect, onDone, onNeedTap);
                },
                fail = result =>
                {
                    Debug.LogWarning("[WxAuth] 读取授权状态失败: " + (result != null ? result.errMsg : "unknown"));
                    CreateAuthButton(buttonRect, onDone, onNeedTap);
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

        /// <summary>在登录按钮位置创建透明的微信授权按钮，用户点击后返回昵称/头像。</summary>
        private static void CreateAuthButton(Rect buttonRect, Action<WxUserProfile> onDone, Action onNeedTap)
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
                onDone?.Invoke(new WxUserProfile());
                return;
            }

            onNeedTap?.Invoke();
            _button.OnTap(result =>
            {
                DestroyButton();
                var profile = result != null ? ToProfile(result.userInfo) : new WxUserProfile();
                LogProfile("userInfoButton", profile);
                onDone?.Invoke(profile);
            });
            _button.Show();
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
