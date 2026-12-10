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
            Action<string> fail = message =>
            {
                message = string.IsNullOrEmpty(message) ? "请求失败" : message;
                UnityEngine.Debug.LogWarning($"[Net][ERROR] {typeof(TResp).Name} cmd={cmd}：{message}");
                onError?.Invoke(message);
            };

            if (net == null)
            {
                fail("网络未初始化");
                return;
            }

            net.Request(cmd, body, envelope =>
            {
                if (envelope.Code != 0)
                {
                    fail(string.IsNullOrEmpty(envelope.Msg) ? $"服务器错误({envelope.Code})" : envelope.Msg);
                    return;
                }

                TResp response;
                try { response = ProtocolCodec.ParseBody<TResp>(envelope); }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogError($"[Net] 回包解析失败 cmd={cmd}: {e}");
                    fail("消息解析失败");
                    return;
                }

                onSuccess?.Invoke(response);
            }, timeout, fail);
        }

        /// <summary>注册接收处理器（推送或回包），相同命令号会覆盖。返回 token，用于安全注销。</summary>
        public static int Resp<T>(uint cmd, Action<T> handler) where T : class, IMessage<T>, new()
        {
            var net = NetworkManager.Instance;
            return net != null ? net.Register(cmd, handler) : 0;
        }

        /// <summary>
        /// 注册回包处理器（带业务错误回调）：code 非 0 或解析失败时触发 onError。
        /// 配合单向 <see cref="Req(uint, IMessage)"/> 使用，实现「发送用 Req、接收用 Resp」。
        /// </summary>
        public static int Resp<T>(uint cmd, Action<T> onSuccess, Action<string> onError)
            where T : class, IMessage<T>, new()
        {
            Action<string> fail = message =>
            {
                message = string.IsNullOrEmpty(message) ? "请求失败" : message;
                UnityEngine.Debug.LogWarning($"[Net][ERROR] {typeof(T).Name} cmd={cmd}：{message}");
                onError?.Invoke(message);
            };

            var net = NetworkManager.Instance;
            return net != null ? net.RegisterRaw(cmd, envelope =>
            {
                if (envelope.Code != 0)
                {
                    fail(string.IsNullOrEmpty(envelope.Msg)
                        ? $"服务器错误({envelope.Code})"
                        : envelope.Msg);
                    return;
                }

                T response;
                try { response = ProtocolCodec.ParseBody<T>(envelope); }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogError($"[Net] 回包解析失败 cmd={cmd}: {e}");
                    fail("消息解析失败");
                    return;
                }

                onSuccess?.Invoke(response);
            }) : 0;
        }

        /// <summary>注销接收处理器。</summary>
        public static void Unregister(uint cmd)
        {
            NetworkManager.Instance?.Unregister(cmd);
        }

        /// <summary>仅注销属于该 token 的处理器，避免场景切换时旧界面误删新界面的处理器。</summary>
        public static void Unregister(uint cmd, int token)
        {
            NetworkManager.Instance?.Unregister(cmd, token);
        }
    }
}
