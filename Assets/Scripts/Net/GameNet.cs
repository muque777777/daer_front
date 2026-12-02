using System;
using ChangPai.Proto;
using Google.Protobuf;

namespace ChangPai.Net
{
    /// <summary>
    /// 业务层网络接口：发送统一 Req 前缀，接收注册统一 Resp 前缀。
    ///   Req(cmd, body)                   —— 单向发送
    ///   Req&lt;TResp&gt;(cmd, body, ...)     —— 请求并等待同 seq 回包
    ///   Resp&lt;T&gt;(cmd, handler)            —— 注册推送/回包处理
    ///   Unregister(cmd)                  —— 注销接收处理
    /// </summary>
    public static class GameNet
    {
        public static NetworkManager Net => NetworkManager.Instance;

        public static bool IsConnected => NetworkManager.Exists && NetworkManager.Instance.IsConnected;

        /// <summary>发送单向消息（不需要回包）。</summary>
        public static void Req(uint cmd, IMessage body)
        {
            NetworkManager.Instance?.Send(cmd, body);
        }

        /// <summary>发送请求，收到相同 seq 的回包后回调（回调在主线程）。</summary>
        public static void Req<TResp>(uint cmd, IMessage body, Action<TResp> onSuccess,
            Action<string> onError = null, float timeout = 8f)
            where TResp : class, IMessage<TResp>, new()
        {
            var net = NetworkManager.Instance;
            if (net == null)
            {
                onError?.Invoke("网络未初始化");
                return;
            }

            net.Request(cmd, body, envelope =>
            {
                if (envelope.Code != 0)
                {
                    onError?.Invoke(string.IsNullOrEmpty(envelope.Msg) ? $"服务器错误({envelope.Code})" : envelope.Msg);
                    return;
                }

                TResp response;
                try { response = ProtocolCodec.ParseBody<TResp>(envelope); }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogError($"[Net] 回包解析失败 cmd={cmd}: {e}");
                    onError?.Invoke("消息解析失败");
                    return;
                }

                onSuccess?.Invoke(response);
            }, timeout, onError);
        }

        /// <summary>注册接收处理器（推送或回包），相同命令号会覆盖。</summary>
        public static void Resp<T>(uint cmd, Action<T> handler) where T : class, IMessage<T>, new()
        {
            NetworkManager.Instance?.Register(cmd, handler);
        }

        /// <summary>注销接收处理器。</summary>
        public static void Unregister(uint cmd)
        {
            NetworkManager.Instance?.Unregister(cmd);
        }
    }
}
