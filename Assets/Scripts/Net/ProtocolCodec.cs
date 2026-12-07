using System;
using Daer.Api;
using Google.Protobuf;

namespace ChangPai.Net
{
    /// <summary>Envelope 与业务消息之间的编解码（消息体全部来自最新 proto）。</summary>
    public static class ProtocolCodec
    {
        /// <summary>打包一条带业务消息的信封（不包含 4 字节长度头）。</summary>
        public static byte[] Encode(uint cmd, uint seq, IMessage body, int code = 0, string msg = null)
        {
            var envelope = new Envelope
            {
                Cmd = cmd,
                Seq = seq,
                Code = code,
                Msg = msg ?? string.Empty,
            };
            if (body != null)
                envelope.Body = body.ToByteString();
            return envelope.ToByteArray();
        }

        public static Envelope Decode(byte[] payload)
        {
            return Envelope.Parser.ParseFrom(payload);
        }

        /// <summary>按调用方指定的泛型解析业务消息体，不再依赖命令号注册表。</summary>
        public static T ParseBody<T>(Envelope envelope) where T : class, IMessage<T>, new()
        {
            var message = new T();
            message.MergeFrom(envelope.Body);
            return message;
        }

        public static string Describe(Envelope envelope)
        {
            return $"cmd={envelope.Cmd} seq={envelope.Seq} code={envelope.Code} msg={envelope.Msg}";
        }

        /// <summary>把消息体转成 JSON，便于在 Console 查看发送/接收模板。</summary>
        public static string ToJson(IMessage message)
        {
            return message == null ? "{}" : JsonFormatter.ToDiagnosticString(message);
        }
    }
}
