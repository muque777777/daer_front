using System;
#if !(UNITY_WEBGL || WEIXINMINIGAME) || UNITY_EDITOR
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
#endif
using UnityEngine;

namespace ChangPai.Net
{
    /// <summary>原始 WebSocket 通道：只收发二进制块，不关心分帧与协议。</summary>
    public interface IWireSocket
    {
        void Connect(string url, string subprotocol, Action onOpen, Action<int, string> onClosed, Action<byte[], int> onData);
        void Send(byte[] data);
        void Close();
    }

    public static class WireSocketFactory
    {
        public static IWireSocket Create()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            return new WxWireSocket();
#else
            return new PcWireSocket();
#endif
        }
    }

#if !(UNITY_WEBGL || WEIXINMINIGAME) || UNITY_EDITOR
    /// <summary>PC / 编辑器：ClientWebSocket，票据走子协议。</summary>
    internal sealed class PcWireSocket : IWireSocket
    {
        private ClientWebSocket _socket;
        private CancellationTokenSource _cts;
        private readonly ConcurrentQueue<byte[]> _sendQueue = new ConcurrentQueue<byte[]>();
        private Action _onOpen;
        private Action<int, string> _onClosed;
        private Action<byte[], int> _onData;
        private int _generation;

        public void Connect(string url, string subprotocol, Action onOpen, Action<int, string> onClosed, Action<byte[], int> onData)
        {
            Close();

            _onOpen = onOpen;
            _onClosed = onClosed;
            _onData = onData;

            int generation = ++_generation;
            _socket = new ClientWebSocket();
            if (!string.IsNullOrEmpty(subprotocol))
                _socket.Options.AddSubProtocol(subprotocol);

            var socket = _socket;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            Task.Run(async () =>
            {
                try
                {
                    await socket.ConnectAsync(new Uri(url), token).ConfigureAwait(false);
                    if (generation != _generation) return;
                    NetDispatcher.Post(() => _onOpen?.Invoke());
                    _ = SendLoopAsync(socket, token);
                    await ReceiveLoopAsync(socket, token).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    if (token.IsCancellationRequested) return;
                    NetDispatcher.Post(() => _onClosed?.Invoke(-1, e.Message));
                }
            });
        }

        private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken token)
        {
            var buffer = new byte[16384];
            var message = new MemoryStream();

            while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                WebSocketReceiveResult result;
                try
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    if (!token.IsCancellationRequested) NetDispatcher.Post(() => _onClosed?.Invoke(-1, e.Message));
                    return;
                }

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    int code = result.CloseStatus.HasValue ? (int)result.CloseStatus.Value : 0;
                    string description = result.CloseStatusDescription;
                    NetDispatcher.Post(() => _onClosed?.Invoke(code, description));
                    return;
                }

                message.Write(buffer, 0, result.Count);
                if (!result.EndOfMessage) continue;

                byte[] data = message.ToArray();
                message.SetLength(0);
                if (data.Length > 0)
                    NetDispatcher.Post(() => _onData?.Invoke(data, data.Length));
            }
        }

        private async Task SendLoopAsync(ClientWebSocket socket, CancellationToken token)
        {
            while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                if (!_sendQueue.TryDequeue(out var data))
                {
                    await Task.Delay(10, token).ConfigureAwait(false);
                    continue;
                }

                try
                {
                    await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, token)
                        .ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    if (!token.IsCancellationRequested) NetDispatcher.Post(() => _onClosed?.Invoke(-1, e.Message));
                    return;
                }
            }
        }

        public void Send(byte[] data)
        {
            if (data != null && data.Length > 0) _sendQueue.Enqueue(data);
        }

        public void Close()
        {
            _generation++;
            try { _cts?.Cancel(); } catch { }
            try { _socket?.Abort(); } catch { }
            try { _socket?.Dispose(); } catch { }
            _socket = null;
            _cts = null;
            while (_sendQueue.TryDequeue(out _)) { }
        }
    }
#else
    internal sealed class PcWireSocket : IWireSocket
    {
        public void Connect(string url, string subprotocol, Action onOpen, Action<int, string> onClosed, Action<byte[], int> onData)
            => onClosed?.Invoke(-1, "当前平台不支持 WebSocket");
        public void Send(byte[] data) { }
        public void Close() { }
    }
#endif

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
    /// <summary>微信小游戏：通过 jslib 桥接 wx.connectSocket，二进制数据用 base64 过桥。</summary>
    internal sealed class WxWireSocket : IWireSocket
    {
        private Action _onOpen;
        private Action<int, string> _onClosed;
        private Action<byte[], int> _onData;

        public void Connect(string url, string subprotocol, Action onOpen, Action<int, string> onClosed, Action<byte[], int> onData)
        {
            _onOpen = onOpen;
            _onClosed = onClosed;
            _onData = onData;

            var bridge = WxWsBridge.Ensure();
            bridge.OnOpen -= HandleOpen;
            bridge.OnClosed -= HandleClosed;
            bridge.OnError -= HandleError;
            bridge.OnBinary -= HandleBinary;
            bridge.OnOpen += HandleOpen;
            bridge.OnClosed += HandleClosed;
            bridge.OnError += HandleError;
            bridge.OnBinary += HandleBinary;

            string protocols = string.IsNullOrEmpty(subprotocol) ? "[]" : "[\"" + subprotocol + "\"]";
            string requestUrl = url;
            const string prefix = "daer-ticket.";
            if (!string.IsNullOrEmpty(subprotocol) && subprotocol.StartsWith(prefix, StringComparison.Ordinal))
            {
                // 个别微信版本不透传子协议，票据同时放进查询串由服务器兜底读取。
                string ticket = subprotocol.Substring(prefix.Length);
                requestUrl += (requestUrl.IndexOf('?') >= 0 ? "&" : "?") + "ticket=" +
                               Uri.EscapeDataString(ticket);
            }

            Debug.Log($"[WxWireSocket] 连接 {url}");
            WxWsBridge.WXWS_Connect(requestUrl, protocols);
        }

        private void HandleOpen()
        {
            _onOpen?.Invoke();
        }

        private void HandleClosed(string code)
        {
            int value = int.TryParse(code, out int parsed) ? parsed : 0;
            Debug.Log($"[WxWireSocket] 关闭 code={value}");
            _onClosed?.Invoke(value, string.Empty);
        }

        private void HandleError(string reason)
        {
            Debug.LogWarning($"[WxWireSocket] 连接失败: {reason}");
            _onClosed?.Invoke(-1, reason);
        }

        private void HandleBinary(string base64)
        {
            try
            {
                byte[] data = Convert.FromBase64String(base64);
                if (data.Length > 0) _onData?.Invoke(data, data.Length);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WxWireSocket] 二进制消息解析失败: {e.Message}");
            }
        }

        public void Send(byte[] data)
        {
            if (data == null || data.Length == 0) return;
            WxWsBridge.WXWS_SendBinary(Convert.ToBase64String(data));
        }

        public void Close()
        {
            WxWsBridge.WXWS_Close();
        }
    }
#endif
}
