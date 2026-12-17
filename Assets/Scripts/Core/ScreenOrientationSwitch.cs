using System;
using UnityEngine;
using UnityEngine.UI;
using ChangPai.Core;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai
{
    /// <summary>
    /// 横竖屏切换统一入口：小游戏走 wx.setDeviceOrientation，原生平台走 Screen.orientation，
    /// 同时同步 UI 画布的设计分辨率（竖屏 1080×1920，横屏 2040×1080）。
    /// 只在牌桌内允许切换，登录/大厅统一强制竖屏。
    /// </summary>
    public static class ScreenOrientationSwitch
    {
        public static readonly Vector2 PortraitReference = new Vector2(1080f, 1920f);
        public static readonly Vector2 LandscapeReference = new Vector2(2040f, 1080f);

        /// <summary>当前是否处于横屏布局（牌桌重建时用它恢复朝向）。</summary>
        public static bool IsLandscape { get; private set; } = Screen.width > Screen.height;

        /// <summary>切到横屏/竖屏；失败时回调错误信息，由调用方决定是否回滚界面。</summary>
        public static void Set(bool landscape, Action<string> onFail = null)
        {
            IsLandscape = landscape;
            ApplyCanvasReference(landscape);

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            if (WxUserAuth.IsMiniGameRuntime)
            {
                try
                {
                    // 小游戏不允许直接改屏幕方向，必须走 wx.setDeviceOrientation（基础库 2.26.0+）。
                    WX.SetDeviceOrientation(new SetDeviceOrientationOption
                    {
                        value = landscape ? "landscape" : "portrait",
                        fail = result => Rollback(landscape, result != null ? result.errMsg : "unknown", onFail),
                    });
                }
                catch (Exception e)
                {
                    Rollback(landscape, e.Message, onFail);
                }
                return;
            }
#endif
            Screen.orientation = landscape ? ScreenOrientation.LandscapeLeft : ScreenOrientation.Portrait;
        }

        /// <summary>确保竖屏：登录、大厅固定竖屏，不随牌桌的横屏状态保留。</summary>
        public static void EnsurePortrait()
        {
            if (!IsLandscape && Screen.width <= Screen.height)
            {
                ApplyCanvasReference(false);
                return;
            }

            Set(false);
        }

        /// <summary>平台拒绝切换时回滚本地朝向与画布，避免界面和屏幕方向不一致。</summary>
        private static void Rollback(bool landscape, string message, Action<string> onFail)
        {
            IsLandscape = !landscape;
            ApplyCanvasReference(!landscape);
            onFail?.Invoke(message);
        }

        private static void ApplyCanvasReference(bool landscape)
        {
            var target = landscape ? LandscapeReference : PortraitReference;
            var scalers = UnityEngine.Object.FindObjectsOfType<CanvasScaler>();
            for (int i = 0; i < scalers.Length; i++)
            {
                if (scalers[i] != null) scalers[i].referenceResolution = target;
            }
        }
    }
}
