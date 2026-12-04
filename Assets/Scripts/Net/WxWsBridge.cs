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

        public event Action OnOpen;
        public event Action<string> OnMessage;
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
            DontDestroyOnLoad(gameObject);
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

        // 供 WxNakamaTransport 调用；由 WxWebSocket.jslib 提供实现。
        [DllImport("__Internal")]
        internal static extern void WXWS_Connect(string url);

        [DllImport("__Internal")]
        internal static extern void WXWS_Send(string message);

        [DllImport("__Internal")]
        internal static extern void WXWS_Close();
    }
}
#endif
