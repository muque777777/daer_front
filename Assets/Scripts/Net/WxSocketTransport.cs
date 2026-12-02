using System;
using System.Collections.Generic;
using UnityEngine;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Net
{
    /// <summary>
    /// 微信小游戏传输实现，基于官方转换 SDK（Assets/Packages: com.qq.weixin.minigame）。
    /// 小游戏环境没有原生 Socket / ClientWebSocket，这里使用 SDK 提供的 WXTCPSocket：
    ///   1. 首次使用时调用 WX.InitSDK 初始化；
    ///   2. 按 tcp://host:port 建立长连接；
    ///   3. 直接收发带 4 字节长度头的二进制帧（与编辑器/PC 端协议完全一致）。
    /// 注意：正式上线需在微信公众平台配置 socket 合法域名，并使用可用的服务地址。
    /// 编辑器 / PC 端不会编译此实现，走 WebSocketTransport。
    /// </summary>
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
    public sealed class WxSocketTransport : ITransport
    {
        private static bool s_sdkReady;
        private static bool s_sdkInitializing;
        private static readonly List<Action> s_sdkWaiters = new List<Action>();

        private WXTCPSocket _socket;
        private bool _connected;
        private bool _closedNotified;

        public bool IsConnected => _connected;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        public void Connect(string url)
        {
            if (!TryParseAddress(url, out var host, out var port))
            {
                RaiseClosed($"微信小游戏连接地址无效：{url}，请使用 tcp://host:port");
                return;
            }

            _closedNotified = false;
            EnsureSdkReady(() => StartConnect(host, port));
        }

        public void Send(byte[] bytes)
        {
            if (!_connected || bytes == null || bytes.Length == 0) return;
            try
            {
                _socket?.Write(bytes);
            }
            catch (Exception e)
            {
                RaiseClosed($"发送失败：{e.Message}");
            }
        }

        public void Close()
        {
            _connected = false;
            _closedNotified = false;
            try { _socket?.Close(); } catch { }
            _socket = null;
        }

        public void Tick()
        {
        }

        private void StartConnect(string host, int port)
        {
            CloseSocketOnly();

            try
            {
                _socket = WX.CreateTCPSocket();

                _socket.OnConnect(_ =>
                {
                    _connected = true;
                    Debug.Log($"[Net] 微信 TCP 已连接 {host}:{port}");
                    OnConnected?.Invoke();
                });

                _socket.OnMessage(result =>
                {
                    var data = result?.message;
                    if (data != null && data.Length > 0)
                        OnData?.Invoke(data, data.Length);
                }, false);

                _socket.OnError(result =>
                {
                    RaiseClosed($"TCP 错误：{result?.errMsg ?? "unknown"}");
                });

                _socket.OnClose(result =>
                {
                    RaiseClosed("TCP 连接已关闭");
                });

                _socket.Connect(new TCPSocketConnectOption
                {
                    address = host,
                    port = port,
                    timeout = 10,
                });
            }
            catch (Exception e)
            {
                RaiseClosed($"创建 TCP 连接失败：{e.Message}");
            }
        }

        private void CloseSocketOnly()
        {
            _connected = false;
            try { _socket?.Close(); } catch { }
            _socket = null;
        }

        private void RaiseClosed(string reason)
        {
            if (_closedNotified) return;
            _closedNotified = true;
            _connected = false;
            try { _socket?.Close(); } catch { }
            _socket = null;
            Debug.LogWarning($"[Net] {reason}");
            OnClosed?.Invoke(reason);
        }

        private static void EnsureSdkReady(Action onReady)
        {
            if (s_sdkReady)
            {
                onReady();
                return;
            }

            s_sdkWaiters.Add(onReady);
            if (s_sdkInitializing) return;

            s_sdkInitializing = true;
            try
            {
                WX.InitSDK(code =>
                {
                    s_sdkReady = true;
                    s_sdkInitializing = false;
                    Debug.Log($"[Net] WX SDK 初始化完成 code={code}");

                    var waiters = s_sdkWaiters.ToArray();
                    s_sdkWaiters.Clear();
                    foreach (var waiter in waiters)
                    {
                        try { waiter(); }
                        catch (Exception e) { Debug.LogError($"[Net] 初始化回调异常：{e}"); }
                    }
                });
            }
            catch (Exception e)
            {
                s_sdkInitializing = false;
                s_sdkWaiters.Clear();
                Debug.LogError($"[Net] WX SDK 初始化失败：{e}");
            }
        }

        /// <summary>支持 tcp://host:port；为兼容现有配置，ws:// 与 wss:// 也会按 host:port 走 TCP。</summary>
        private static bool TryParseAddress(string url, out string host, out int port)
        {
            host = null;
            port = 0;
            if (string.IsNullOrEmpty(url)) return false;

            string value = url.Trim();
            int schemeIndex = value.IndexOf("://", StringComparison.Ordinal);
            if (schemeIndex >= 0)
                value = value.Substring(schemeIndex + 3);

            int slashIndex = value.IndexOf('/');
            if (slashIndex >= 0)
                value = value.Substring(0, slashIndex);

            int colonIndex = value.LastIndexOf(':');
            if (colonIndex <= 0) return false;

            host = value.Substring(0, colonIndex);
            return int.TryParse(value.Substring(colonIndex + 1), out port) && port > 0 && port <= 65535;
        }
    }
#else
    /// <summary>
    /// 编辑器 / 非微信平台占位实现：真正的小游戏实现在 WebGL/WEIXINMINIGAME 编译分支中。
    /// </summary>
    public sealed class WxSocketTransport : ITransport
    {
        public bool IsConnected => false;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        public void Connect(string url)
        {
            OnClosed?.Invoke("WxSocketTransport 仅在微信小游戏（WebGL/WEIXINMINIGAME）构建中可用");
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
    }
#endif
}
