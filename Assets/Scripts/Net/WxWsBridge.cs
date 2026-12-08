#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ChangPai.Net
{
    /// <summary>
    /// 微信小游戏 WebSocket 桥：把 WxWebSocket.jslib 的 wx.connectSocket 回调转成 C# 事件。
    /// GameObject 必须命名为 "WxWsBridge"，jslib 通过 SendMessage 按名字回调。
    /// </summary>
    public sealed class WxWsBridge : MonoBehaviour
    {
        private static WxWsBridge s_instance;
        public static WxWsBridge Instance => s_instance;

        /// <summary>确保桥接对象存在（由 WireSocket 在首次连接时创建）。</summary>
        public static WxWsBridge Ensure()
        {
            if (s_instance != null) return s_instance;

            var go = new GameObject("WxWsBridge");
            DontDestroyOnLoad(go);
            return go.AddComponent<WxWsBridge>();
        }

        public event Action OnOpen;
        public event Action<string> OnMessage;
        /// <summary>base64 编码的二进制消息。</summary>
        public event Action<string> OnBinary;
        public event Action<string> OnError;
        public event Action<string> OnClosed;

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            name = "WxWsBridge";
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        private void OnApplicationQuit()
        {
            try { WXWS_Close(); } catch { }
        }

        // 由 jslib 通过 SendMessage('WxWsBridge', ...) 调用。
        public void OnWsOpen(string _)
        {
            try { OnOpen?.Invoke(); }
            catch (Exception e) { Debug.LogError($"[WxWsBridge] OnOpen 异常: {e}"); }
        }

        public void OnWsMessage(string message)
        {
            try { OnMessage?.Invoke(message ?? string.Empty); }
            catch (Exception e) { Debug.LogError($"[WxWsBridge] OnMessage 异常: {e}"); }
        }

        public void OnWsMessageBinary(string base64)
        {
            try { OnBinary?.Invoke(base64 ?? string.Empty); }
            catch (Exception e) { Debug.LogError($"[WxWsBridge] OnBinary 异常: {e}"); }
        }

        public void OnWsError(string message)
        {
            try { OnError?.Invoke(message ?? string.Empty); }
            catch (Exception e) { Debug.LogError($"[WxWsBridge] OnError 异常: {e}"); }
        }

        public void OnWsClosed(string code)
        {
            try { OnClosed?.Invoke(code ?? string.Empty); }
            catch (Exception e) { Debug.LogError($"[WxWsBridge] OnClosed 异常: {e}"); }
        }

        // 由 WxWebSocket.jslib 提供实现。protocolsJson 形如 ["daer-ticket.xxx"]。
        [DllImport("__Internal")]
        internal static extern void WXWS_Connect(string url, string protocolsJson);

        [DllImport("__Internal")]
        internal static extern void WXWS_Send(string message);

        /// <summary>发送 base64 编码的二进制数据。</summary>
        [DllImport("__Internal")]
        internal static extern void WXWS_SendBinary(string base64);

        [DllImport("__Internal")]
        internal static extern void WXWS_Close();
    }
}
#endif
