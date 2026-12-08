using System;
using System.Collections.Generic;
using System.IO;

namespace ChangPai.Net
{
    /// <summary>传输层帧类型：1=Control，2=Room，3=Game。</summary>
    public enum WireKind
    {
        Control = 1,
        Room = 2,
        Game = 3,
    }

    /// <summary>一条完整的下行/上行帧：8 字节定长头 + protobuf payload。</summary>
    public readonly struct WireFrame
    {
        public readonly int Version;
        public readonly int Kind;
        public readonly ushort Epoch;
        public readonly uint Seq;
        public readonly byte[] Payload;

        public WireFrame(int version, int kind, ushort epoch, uint seq, byte[] payload)
        {
            Version = version;
            Kind = kind;
            Epoch = epoch;
            Seq = seq;
            Payload = payload;
        }
    }

    /// <summary>
    /// 帧格式：uvarint(len) | version(1) | kind(1) | epoch(2, BE) | seq(4, BE) | payload(len-8)。
    /// 一次 WebSocket 消息可能包含半帧或多帧，接收端必须循环解析。
    /// </summary>
    public static class WireCodec
    {
        public const byte Version = 1;
        public const int HeaderSize = 8;
        public const int MaxFrameSize = 65536;

        public static byte[] Pack(WireKind kind, ushort epoch, uint seq, byte[] payload)
        {
            payload ??= Array.Empty<byte>();
            int length = HeaderSize + payload.Length;
            if (length > MaxFrameSize)
                throw new InvalidDataException($"帧长度超限: {length}");

            // 长度前缀必须与实际写入的字节数完全一致：多出的尾部字节会被对端当成下一帧，
            // 解析出长度 0 后判定帧非法并直接断开连接。
            int prefixSize = 1;
            for (uint v = (uint)length; v >= 0x80; v >>= 7) prefixSize++;

            var buffer = new byte[prefixSize + length];
            int offset = 0;
            uint value = (uint)length;
            while (value >= 0x80)
            {
                buffer[offset++] = (byte)(value | 0x80);
                value >>= 7;
            }
            buffer[offset++] = (byte)value;

            buffer[offset] = Version;
            buffer[offset + 1] = (byte)kind;
            buffer[offset + 2] = (byte)(epoch >> 8);
            buffer[offset + 3] = (byte)epoch;
            buffer[offset + 4] = (byte)(seq >> 24);
            buffer[offset + 5] = (byte)(seq >> 16);
            buffer[offset + 6] = (byte)(seq >> 8);
            buffer[offset + 7] = (byte)seq;
            Buffer.BlockCopy(payload, 0, buffer, offset + HeaderSize, payload.Length);
            return buffer;
        }

        /// <summary>增量分帧缓冲：把任意长度的 WebSocket 数据块拼成完整帧。</summary>
        public sealed class FrameBuffer
        {
            private byte[] _buffer = new byte[8192];
            private int _length;

            public List<WireFrame> Append(byte[] data, int count)
            {
                if (data == null || count <= 0) return new List<WireFrame>(0);

                EnsureCapacity(_length + count);
                Buffer.BlockCopy(data, 0, _buffer, _length, count);
                _length += count;

                var frames = new List<WireFrame>();
                int offset = 0;

                while (true)
                {
                    if (!TryReadUvarint(_buffer, offset, _length, out uint size, out int prefix))
                        break;

                    if (size < HeaderSize || size > MaxFrameSize)
                        throw new InvalidDataException($"非法帧长度: {size}");

                    if (_length - offset - prefix < size)
                        break;

                    int start = offset + prefix;
                    int payloadLength = (int)size - HeaderSize;
                    var payload = new byte[payloadLength];
                    Buffer.BlockCopy(_buffer, start + HeaderSize, payload, 0, payloadLength);

                    int kind = _buffer[start + 1];
                    ushort epoch = (ushort)((_buffer[start + 2] << 8) | _buffer[start + 3]);
                    uint seq = ((uint)_buffer[start + 4] << 24)
                               | ((uint)_buffer[start + 5] << 16)
                               | ((uint)_buffer[start + 6] << 8)
                               | _buffer[start + 7];

                    frames.Add(new WireFrame(_buffer[start], kind, epoch, seq, payload));
                    offset = start + (int)size;
                }

                if (offset > 0)
                {
                    _length -= offset;
                    if (_length > 0) Buffer.BlockCopy(_buffer, offset, _buffer, 0, _length);
                }

                return frames;
            }

            private void EnsureCapacity(int needed)
            {
                if (_buffer.Length >= needed) return;
                int size = _buffer.Length;
                while (size < needed) size *= 2;
                Array.Resize(ref _buffer, size);
            }

            private static bool TryReadUvarint(byte[] buffer, int offset, int length, out uint value, out int bytesRead)
            {
                value = 0;
                bytesRead = 0;

                for (int i = 0; i < 3 && offset + i < length; i++)
                {
                    byte b = buffer[offset + i];
                    value |= (uint)(b & 0x7F) << (7 * i);
                    if ((b & 0x80) == 0)
                    {
                        bytesRead = i + 1;
                        return true;
                    }
                }

                return false;
            }

            public void Clear()
            {
                _length = 0;
            }
        }
    }
}
