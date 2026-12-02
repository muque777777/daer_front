using System;
using System.Collections.Generic;

namespace ChangPai.Net
{
    /// <summary>
    /// 传输层分帧： [uint32 大端长度][protobuf Envelope 字节]
    /// 与 WebSocket 文本/二进制分片无关，TCP 与 WebSocket 共用同一套帧格式。
    /// </summary>
    public static class FrameCodec
    {
        public const int HeaderSize = 4;
        public const int MaxFrameSize = 2 * 1024 * 1024;

        public static byte[] Pack(byte[] payload)
        {
            if (payload == null) payload = Array.Empty<byte>();
            var frame = new byte[HeaderSize + payload.Length];
            WriteLength(frame, payload.Length);
            if (payload.Length > 0)
                Buffer.BlockCopy(payload, 0, frame, HeaderSize, payload.Length);
            return frame;
        }

        private static void WriteLength(byte[] buffer, int length)
        {
            buffer[0] = (byte)(length >> 24);
            buffer[1] = (byte)(length >> 16);
            buffer[2] = (byte)(length >> 8);
            buffer[3] = (byte)length;
        }

        /// <summary>处理粘包/半包。</summary>
        public sealed class FrameBuffer
        {
            private readonly List<byte> _buffer = new List<byte>(4096);
            private readonly List<byte[]> _frames = new List<byte[]>();

            public void Clear()
            {
                _buffer.Clear();
                _frames.Clear();
            }

            public List<byte[]> Append(byte[] data, int count)
            {
                _frames.Clear();
                if (data == null || count <= 0) return _frames;
                for (int i = 0; i < count; i++) _buffer.Add(data[i]);

                int offset = 0;
                while (_buffer.Count - offset >= HeaderSize)
                {
                    int length = (_buffer[offset] << 24) | (_buffer[offset + 1] << 16) | (_buffer[offset + 2] << 8) | _buffer[offset + 3];
                    if (length < 0 || length > MaxFrameSize)
                    {
                        // 非法帧，丢弃缓冲，等待重新连接
                        _buffer.Clear();
                        break;
                    }
                    if (_buffer.Count - offset - HeaderSize < length) break;

                    var frame = new byte[length];
                    _buffer.CopyTo(offset + HeaderSize, frame, 0, length);
                    _frames.Add(frame);
                    offset += HeaderSize + length;
                }

                if (offset > 0) _buffer.RemoveRange(0, offset);
                return _frames;
            }
        }
    }
}
