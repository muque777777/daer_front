using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ChangPai.Core
{
    /// <summary>
    /// 微信小程序支付桥：把服务端下发的 wx.requestPayment 参数交给 JS 层。
    /// 非小游戏环境直接回调失败，避免编辑器里弹出无法完成的支付。
    /// </summary>
    public sealed class WxPayBridge : MonoBehaviour
    {
        private static WxPayBridge _instance;
        private Action<string> _pending;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void WXPAY_RequestPayment(string timeStamp, string nonceStr, string package,
            string signType, string paySign);
#endif

        public static void RequestPayment(string timeStamp, string nonceStr, string package, string signType,
            string paySign, Action<string> onResult)
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            var bridge = EnsureInstance();
            bridge._pending = onResult;
            try
            {
                WXPAY_RequestPayment(timeStamp ?? string.Empty, nonceStr ?? string.Empty,
                    package ?? string.Empty, signType ?? string.Empty, paySign ?? string.Empty);
            }
            catch (Exception e)
            {
                Debug.LogError("[WxPay] 唤起支付失败: " + e);
                var callback = bridge._pending;
                bridge._pending = null;
                callback?.Invoke("fail:唤起支付失败");
            }
#else
            onResult?.Invoke("fail:请在微信小程序中完成支付");
#endif
        }

        /// <summary>由 jslib 回调。</summary>
        public void OnPayResult(string result)
        {
            var callback = _pending;
            _pending = null;
            callback?.Invoke(string.IsNullOrEmpty(result) ? "fail:支付失败" : result);
        }

        private static WxPayBridge EnsureInstance()
        {
            if (_instance != null) return _instance;

            var go = new GameObject("WxPayBridge");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WxPayBridge>();
            return _instance;
        }
    }
}
