using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.WebSockets;
#endif

namespace ChangPai.Net
{
    /// <summary>
    /// 基于 System.Net.WebSockets.ClientWebSocket 的传输实现（编辑器 / PC / 移动端）。
    /// 微信小游戏（WebGL）请使用 WxNakamaTransport（Nakama HTTP + wx.connectSocket）。
    /// 注意：回调可能来自线程池，NetworkManager 会统一转入主线程处理。
    /// </summary>
    public sealed class WebSocketTransport : ITransport
    {
        private readonly ConcurrentQueue<byte[]> _sendQueue = new ConcurrentQueue<byte[]>();
        private readonly SemaphoreSlim _sendSignal = new SemaphoreSlim(0);
        private int _closedFlag;
        private volatile bool _connected;

#if !UNITY_WEBGL || UNITY_EDITOR
        private ClientWebSocket _socket;
        private CancellationTokenSource _cts;

        public bool IsConnected => _connected;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        public void Connect(string url)
        {
            CloseInternal();
            _closedFlag = 0;
            _socket = new ClientWebSocket();
            _cts = new CancellationTokenSource();
            _ = ConnectAsync(url);
        }

        private async Task ConnectAsync(string url)
        {
            try
            {
                await _socket.ConnectAsync(ToWebSocketUri(url), _cts.Token).ConfigureAwait(false);
                _connected = true;
                OnConnected?.Invoke();
                _ = SendLoopAsync();
                _ = ReceiveLoopAsync();
            }
            catch (Exception e)
            {
                RaiseClosed(e.Message);
            }
        }

        /// <summary>把 http(s):// 配置地址转换成 ClientWebSocket 要求的 ws(s):// 地址。</summary>
        private static Uri ToWebSocketUri(string url)
        {
            var uri = new Uri(url);
            if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            {
                var builder = new UriBuilder(uri)
                {
                    Scheme = uri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
                };
                return builder.Uri;
            }
            return uri;
        }

        private async Task SendLoopAsync()
        {
            try
            {
                while (_socket != null && _socket.State == WebSocketState.Open)
                {
                    await _sendSignal.WaitAsync(_cts.Token).ConfigureAwait(false);
                    while (_sendQueue.TryDequeue(out var payload))
                    {
                        await _socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Binary, true, _cts.Token)
                            .ConfigureAwait(false);
                    }
                }
            }
            catch (Exception e)
            {
                RaiseClosed(e.Message);
            }
        }

        private async Task ReceiveLoopAsync()
        {
            var buffer = new byte[8192];
            try
            {
                while (_socket != null && _socket.State == WebSocketState.Open)
                {
                    var result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), _cts.Token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        RaiseClosed("服务器关闭了连接");
                        break;
                    }
                    if (result.Count > 0)
                        OnData?.Invoke(buffer, result.Count);
                }
            }
            catch (Exception e)
            {
                RaiseClosed(e.Message);
            }
        }

        public void Send(byte[] bytes)
        {
            if (!_connected || bytes == null) return;
            _sendQueue.Enqueue(bytes);
            _sendSignal.Release();
        }

        public void Close()
        {
            CloseInternal();
        }

        private void CloseInternal()
        {
            _connected = false;
            try { _cts?.Cancel(); } catch { }
            try { _socket?.Abort(); } catch { }
            try { _socket?.Dispose(); } catch { }
            _socket = null;
        }

        private void RaiseClosed(string reason)
        {
            if (Interlocked.Exchange(ref _closedFlag, 1) == 1) return;
            _connected = false;
            try { _socket?.Abort(); } catch { }
            OnClosed?.Invoke(string.IsNullOrEmpty(reason) ? "连接已断开" : reason);
        }

        public void Tick()
        {
        }
#else
        // 微信小游戏 / WebGL 平台占位实现：改用 WxNakamaTransport
        public bool IsConnected => false;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        public void Connect(string url)
        {
            OnClosed?.Invoke("WebGL/小游戏平台不支持 ClientWebSocket，请使用 WxNakamaTransport");
        }

        public void Send(byte[] bytes)
        {
        }

        public void Close()
        {
        }

        public void Tick()
        {
        }
#endif
    }
}
