using System;

namespace ChangPai.Net
{
    /// <summary>
    /// 传输层抽象。实现方只负责“连上、收发二进制块、报告断开”。
    /// 分帧与协议解析由 NetworkManager 负责。
    /// </summary>
    public interface ITransport
    {
        bool IsConnected { get; }

        event Action OnConnected;
        event Action<string> OnClosed;
        event Action<byte[], int> OnData;

        void Connect(string url);
        void Send(byte[] bytes);
        void Close();

        /// <summary>部分实现（Mock）需要主线程驱动。</summary>
        void Tick();
    }
}
