using System;
using UnityEngine;

namespace ChangPai.Net
{
    /// <summary>本地模拟传输层：不建立真实连接，由 MockServer 应答，便于离线联调 UI 与协议流程。</summary>
    public sealed class MockTransport : ITransport
    {
        private readonly MockServer _server = new MockServer();
        private bool _connected;
        private float _connectAt = -1f;
        private string _pendingUrl;

        public bool IsConnected => _connected;

        public event Action OnConnected;
        public event Action<string> OnClosed;
        public event Action<byte[], int> OnData;

        public void Connect(string url)
        {
            _pendingUrl = url;
            _connectAt = Time.unscaledTime + 0.15f;
        }

        public void Send(byte[] bytes)
        {
            if (!_connected) return;
            _server.Receive(bytes, Time.unscaledTime);
        }

        public void Close()
        {
            _connected = false;
            _pendingUrl = null;
        }

        public void Tick()
        {
            float now = Time.unscaledTime;

            if (!_connected)
            {
                if (_pendingUrl != null && now >= _connectAt)
                {
                    _connected = true;
                    OnConnected?.Invoke();
                }
                return;
            }

            _server.Tick(now, frame => OnData?.Invoke(frame, frame.Length));
        }
    }
}
