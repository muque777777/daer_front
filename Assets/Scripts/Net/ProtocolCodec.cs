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

        /// <summary>按命令号解析业务消息体，类型不匹配时抛异常。</summary>
        public static T ParseBody<T>(Envelope envelope) where T : class, IMessage<T>, new()
        {
            if (!MessageRegistry.TryGetParser(envelope.Cmd, out MessageParser parser))
                throw new InvalidOperationException($"未注册的消息命令号: {envelope.Cmd}");
            if (!(parser.ParseFrom(envelope.Body) is T message))
                throw new InvalidOperationException($"命令号 {envelope.Cmd} 的消息体不是 {typeof(T).Name}");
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
