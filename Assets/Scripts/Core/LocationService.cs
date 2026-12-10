using System;
using System.Collections.Generic;
using UnityEngine;
using WeChatWASM;

namespace ChangPai.Core
{
    /// <summary>
    /// 微信小游戏定位封装：统一返回 gcj02 经纬度。
    /// 优先精确位置；类目/后台未开通 wx.getLocation 权限时回退模糊定位（误差可达公里级）。
    /// </summary>
    public static class LocationService
    {
        /// <summary>演示坐标（湖南常德），仅编辑器与定位失败兜底使用。</summary>
        public const double DemoLatitude = 29.0300;
        public const double DemoLongitude = 111.6900;

        /// <summary>是否已取得可用于上报的定位。</summary>
        public static bool HasLocation { get; private set; }

        /// <summary>最近一次成功获取的纬度（gcj02）。</summary>
        public static double Latitude { get; private set; }

        /// <summary>最近一次成功获取的经度（gcj02）。</summary>
        public static double Longitude { get; private set; }

        /// <summary>最近一次定位的水平精度（米）；0 表示未知（模糊定位不返回精度）。</summary>
        public static double Accuracy { get; private set; }

        /// <summary>最近一次定位是否来自模糊定位；模糊定位误差可达公里级。</summary>
        public static bool IsFuzzy { get; private set; }

        private static bool _requesting;
        private static float _locatedAt;
        private static readonly List<Action<bool>> _refreshWaiters = new List<Action<bool>>();

        /// <summary>
        /// 强制重新定位（忽略缓存），取到新坐标或失败后回调。
        /// 创建/加入房间前调用，避免复用数分钟前甚至跨地点的旧坐标。
        /// 失败时沿用上一次坐标（如有），不阻断进房。
        /// </summary>
        public static void Refresh(Action<bool> onComplete = null)
        {
#if UNITY_EDITOR
            // 编辑器不上报演示坐标，直接视为失败，由调用方按未上报处理。
            onComplete?.Invoke(false);
#else
            if (onComplete != null) _refreshWaiters.Add(onComplete);
            if (_requesting) return;

            _requesting = true;
            Get((lat, lng, accuracy, fuzzy) =>
            {
                _requesting = false;
                ApplyFix(lat, lng, accuracy, fuzzy);
                Debug.Log($"[Location] 重新定位完成 lat={lat} lng={lng} accuracy={accuracy} fuzzy={fuzzy}");
                NotifyRefreshWaiters(true);
            }, error =>
            {
                _requesting = false;
                Debug.LogWarning("[Location] 重新定位失败，沿用上次坐标: " + error);
                NotifyRefreshWaiters(false);
            });
#endif
        }

        private static void ApplyFix(double lat, double lng, double accuracy, bool fuzzy)
        {
            Latitude = lat;
            Longitude = lng;
            Accuracy = accuracy > 0 ? accuracy : 0;
            IsFuzzy = fuzzy;
            _locatedAt = Time.realtimeSinceStartup;
            HasLocation = true;
        }

        private static void NotifyRefreshWaiters(bool success)
        {
            if (_refreshWaiters.Count == 0) return;

            var waiters = _refreshWaiters.ToArray();
            _refreshWaiters.Clear();
            foreach (var waiter in waiters)
                waiter?.Invoke(success);
        }

        /// <summary>
        /// 登录后调用一次：获取并缓存当前定位，供创建/加入房间时随请求上报（同 H5 的 geoCoords）。
        /// 用户拒绝授权或获取失败时静默跳过，服务端视为未上报，不阻断进房。
        /// </summary>
        public static void WarmUp()
        {
#if UNITY_EDITOR
            // 编辑器没有真实定位，不上报演示坐标，避免本地多客户端测试被误判为“位置相近”。
            return;
#else
            if (_requesting) return;
            if (HasLocation && Time.realtimeSinceStartup - _locatedAt < 300f) return;

            _requesting = true;
            Get((lat, lng, accuracy, fuzzy) =>
            {
                _requesting = false;
                if (!IsValid(lat, lng))
                {
                    NotifyRefreshWaiters(false);
                    return;
                }

                ApplyFix(lat, lng, accuracy, fuzzy);
                Debug.Log($"[Location] 已缓存定位 lat={lat} lng={lng} accuracy={accuracy} fuzzy={fuzzy}");
                NotifyRefreshWaiters(true);
            }, error =>
            {
                _requesting = false;
                Debug.LogWarning("[Location] 未取得定位，创建/加入房间将不上报坐标: " + error);
                NotifyRefreshWaiters(false);
            });
#endif
        }

        /// <summary>获取当前定位；onFail 在用户拒绝授权或定位失败时触发。</summary>
        public static void Get(Action<double, double, double, bool> onSuccess, Action<string> onFail = null)
        {
            if (onSuccess == null) return;

#if UNITY_EDITOR
            onSuccess(DemoLatitude, DemoLongitude, 0, true);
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
        private static void RequestLocation(Action<double, double, double, bool> onSuccess, Action<string> onFail)
        {
            // 优先精确位置：wx.getFuzzyLocation 每次都会附加随机偏移，
            // 两个挨在一起的手机也可能被算成相隔几公里，无法用于“位置相近”判定。
            WX.GetLocation(new GetLocationOption
            {
                type = "gcj02",
                isHighAccuracy = true,
                highAccuracyExpireTime = 3000,
                success = result =>
                {
                    Debug.Log($"[Location] 定位成功 lat={result.latitude} lng={result.longitude} accuracy={result.accuracy}");
                    onSuccess(result.latitude, result.longitude, result.accuracy, false);
                },
                fail = result =>
                {
                    string preciseError = string.IsNullOrEmpty(result.errMsg) ? "定位失败" : result.errMsg;
                    Debug.LogWarning("[Location] 精确定位失败: " + preciseError + "，尝试模糊定位");
                    RequestFuzzyLocation(onSuccess, onFail, preciseError);
                },
            });
        }

        private static void RequestFuzzyLocation(Action<double, double, double, bool> onSuccess, Action<string> onFail, string preciseError)
        {
            // 小游戏精确地理位置受类目与后台接口权限限制时，退回官方推荐的模糊定位（无精度字段）。
            WX.GetFuzzyLocation(new GetFuzzyLocationOption
            {
                type = "gcj02",
                success = result =>
                {
                    Debug.Log($"[Location] 模糊定位成功 lat={result.latitude} lng={result.longitude}");
                    onSuccess(result.latitude, result.longitude, 0, true);
                },
                fail = result =>
                {
                    string err = string.IsNullOrEmpty(result.errMsg) ? "模糊定位失败" : result.errMsg;
                    Debug.LogWarning("[Location] 模糊定位失败: " + err);
                    onFail?.Invoke(err + " | 精确定位: " + preciseError);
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
