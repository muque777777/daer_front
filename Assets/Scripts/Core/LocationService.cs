using System;
using UnityEngine;
using WeChatWASM;

namespace ChangPai.Core
{
    /// <summary>
    /// 微信小游戏定位封装：统一返回 gcj02 经纬度。
    /// 编辑器/非小游戏环境下返回演示坐标，保证牌桌距离功能可本地联调。
    /// </summary>
    public static class LocationService
    {
        /// <summary>演示坐标（湖南常德），仅编辑器与定位失败兜底使用。</summary>
        public const double DemoLatitude = 29.0300;
        public const double DemoLongitude = 111.6900;

        /// <summary>获取当前定位；onFail 在用户拒绝授权或定位失败时触发。</summary>
        public static void Get(Action<double, double> onSuccess, Action<string> onFail = null)
        {
            if (onSuccess == null) return;

#if UNITY_EDITOR
            onSuccess(DemoLatitude, DemoLongitude);
#else
            try
            {
                // 先主动触发隐私授权弹窗；用户同意后再调用真实定位接口。
                WX.RequirePrivacyAuthorize(new RequirePrivacyAuthorizeOption
                {
                    success = _ => RequestLocation(onSuccess, onFail),
                    fail = result =>
                    {
                        string err = string.IsNullOrEmpty(result.errMsg) ? "未同意隐私授权" : result.errMsg;
                        Debug.LogWarning("[Location] 隐私授权失败: " + err);
                        onFail?.Invoke(err);
                    },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Location] 获取定位异常: " + e);
                onFail?.Invoke("定位失败");
            }
#endif
        }

#if !UNITY_EDITOR
        private static void RequestLocation(Action<double, double> onSuccess, Action<string> onFail)
        {
            // 小游戏精确地理位置（wx.getLocation）受类目与后台接口权限限制，游戏类目无法开通，
            // 官方建议改用模糊地理位置；模糊定位失败时再退回精确位置兜底。
            WX.GetFuzzyLocation(new GetFuzzyLocationOption
            {
                type = "gcj02",
                success = result =>
                {
                    Debug.Log($"[Location] 模糊定位成功 lat={result.latitude} lng={result.longitude}");
                    onSuccess(result.latitude, result.longitude);
                },
                fail = result =>
                {
                    string fuzzyError = string.IsNullOrEmpty(result.errMsg) ? "模糊定位失败" : result.errMsg;
                    Debug.LogWarning("[Location] 模糊定位失败: " + fuzzyError + "，尝试精确位置");
                    RequestPreciseLocation(onSuccess, onFail, fuzzyError);
                },
            });
        }

        private static void RequestPreciseLocation(Action<double, double> onSuccess, Action<string> onFail, string fuzzyError)
        {
            WX.GetLocation(new GetLocationOption
            {
                type = "gcj02",
                isHighAccuracy = true,
                highAccuracyExpireTime = 3000,
                success = result =>
                {
                    Debug.Log($"[Location] 定位成功 lat={result.latitude} lng={result.longitude} accuracy={result.accuracy}");
                    onSuccess(result.latitude, result.longitude);
                },
                fail = result =>
                {
                    string err = string.IsNullOrEmpty(result.errMsg) ? "定位失败" : result.errMsg;
                    Debug.LogWarning("[Location] 定位失败: " + err);
                    onFail?.Invoke(err + " | 模糊定位: " + fuzzyError);
                },
            });
        }
#endif

        /// <summary>两个 gcj02 坐标间的球面直线距离（米）。</summary>
        public static double DistanceMeters(double latitude1, double longitude1, double latitude2, double longitude2)
        {
            const double earthRadius = 6371000d;
            double lat1 = latitude1 * Math.PI / 180d;
            double lat2 = latitude2 * Math.PI / 180d;
            double deltaLat = (latitude2 - latitude1) * Math.PI / 180d;
            double deltaLng = (longitude2 - longitude1) * Math.PI / 180d;

            double a = Math.Sin(deltaLat / 2d) * Math.Sin(deltaLat / 2d)
                       + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(deltaLng / 2d) * Math.Sin(deltaLng / 2d);
            double c = 2d * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1d - a));
            return earthRadius * c;
        }

        /// <summary>距离展示文案：不足 1 公里用米，否则保留一位小数的公里。</summary>
        public static string FormatDistance(double meters)
        {
            if (double.IsNaN(meters) || double.IsInfinity(meters)) return "未知";
            if (meters < 1000d) return (int)Math.Round(meters) + "米";
            return (meters / 1000d).ToString("0.#") + "公里";
        }

        /// <summary>坐标是否有效（未授权定位时服务端下发 0,0）。</summary>
        public static bool IsValid(double latitude, double longitude)
        {
            return Math.Abs(latitude) > 0.000001d && Math.Abs(longitude) > 0.000001d;
        }
    }
}
