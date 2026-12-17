using System;
using System.Collections;
using System.Text;
#if !(UNITY_WEBGL || WEIXINMINIGAME) || UNITY_EDITOR
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
#endif
using UnityEngine;
using UnityEngine.Networking;

namespace ChangPai.Net
{
    /// <summary>把后台线程回调切回 Unity 主线程。</summary>
    public static class NetDispatcher
    {
        private static readonly System.Collections.Concurrent.ConcurrentQueue<Action> Queue =
            new System.Collections.Concurrent.ConcurrentQueue<Action>();

        public static void Post(Action action)
        {
            if (action != null) Queue.Enqueue(action);
        }

        public static void Pump()
        {
            while (Queue.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception e) { Debug.LogError($"[Net] 主线程回调异常: {e}"); }
            }
        }
    }

    /// <summary>Meta 服务签发的登录会话。</summary>
    public sealed class AuthSession
    {
        public string UserId = string.Empty;
        public string AccessToken = string.Empty;
        public string RefreshToken = string.Empty;
        public string SessionId = string.Empty;
        public int ExpiresIn;
        public bool NeedProfile;
        public bool Created;
    }

    /// <summary>Meta HTTP 接口（设备登录、刷新、换票、protobuf RPC）。回调都在主线程。</summary>
    public interface IMetaApi
    {
        void DeviceLogin(string deviceId, Action<AuthSession, string> done);
        /// <summary>小程序：用 wx.login 的 code 换同一微信账号的会话（PC/手机登录同一账号）。</summary>
        void WechatLogin(string code, string nickname, string avatarUrl, string device,
            Action<AuthSession, string> done);
        void Refresh(string refreshToken, Action<AuthSession, string> done);
        void FetchTicket(string accessToken, Action<string, string> done);
        /// <summary>done(payload, status, errorText)；status=0 表示网络错误。</summary>
        void Rpc(string accessToken, string name, byte[] payload, Action<byte[], int, string> done);
    }

    public static class MetaApiFactory
    {
        public static IMetaApi Create(string baseUrl)
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            return new WxMetaApi(baseUrl);
#else
            return new PcMetaApi(baseUrl);
#endif
        }
    }

    internal static class MiniJson
    {
        /// <summary>从 JSON 对象里取字符串字段；找不到返回空字符串。</summary>
        public static string GetString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;

            string token = "\"" + key + "\"";
            int index = json.IndexOf(token, StringComparison.Ordinal);
            if (index < 0) return string.Empty;

            int colon = json.IndexOf(':', index + token.Length);
            if (colon < 0) return string.Empty;

            int start = colon + 1;
            while (start < json.Length && char.IsWhiteSpace(json[start])) start++;
            if (start >= json.Length || json[start] != '"') return string.Empty;

            start++;
            var builder = new StringBuilder();
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char next = json[++i];
                    switch (next)
                    {
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (i + 4 < json.Length
                                && int.TryParse(json.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
                            {
                                builder.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: builder.Append(next); break;
                    }
                }
                else if (c == '"')
                {
                    break;
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        public static int GetInt(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return 0;
            string token = "\"" + key + "\"";
            int index = json.IndexOf(token, StringComparison.Ordinal);
            if (index < 0) return 0;
            int colon = json.IndexOf(':', index + token.Length);
            if (colon < 0) return 0;

            int start = colon + 1;
            while (start < json.Length && char.IsWhiteSpace(json[start])) start++;
            int end = start;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-')) end++;
            return int.TryParse(json.Substring(start, end - start), out int value) ? value : 0;
        }

        public static bool GetBool(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return false;
            string token = "\"" + key + "\"";
            int index = json.IndexOf(token, StringComparison.Ordinal);
            if (index < 0) return false;
            int colon = json.IndexOf(':', index + token.Length);
            if (colon < 0) return false;

            int start = colon + 1;
            while (start < json.Length && char.IsWhiteSpace(json[start])) start++;
            return string.CompareOrdinal(json, start, "true", 0, 4) == 0;
        }

        public static AuthSession ParseSession(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var session = new AuthSession
            {
                UserId = GetString(json, "user_id"),
                AccessToken = GetString(json, "access_token"),
                RefreshToken = GetString(json, "refresh_token"),
                SessionId = GetString(json, "session_id"),
                ExpiresIn = GetInt(json, "expires_in"),
                NeedProfile = GetBool(json, "need_profile"),
                Created = GetBool(json, "created"),
            };
            return string.IsNullOrEmpty(session.AccessToken) ? null : session;
        }
    }

#if !(UNITY_WEBGL || WEIXINMINIGAME) || UNITY_EDITOR
    /// <summary>PC / 编辑器：HttpClient + 线程池，回调经 NetDispatcher 回主线程。</summary>
    internal sealed class PcMetaApi : IMetaApi
    {
        private readonly string _baseUrl;

        public PcMetaApi(string baseUrl)
        {
            _baseUrl = baseUrl?.TrimEnd('/') ?? string.Empty;
        }

        public void DeviceLogin(string deviceId, Action<AuthSession, string> done)
        {
            string body = "{\"device_id\":" + Quote(deviceId) + "}";
            Send(HttpMethod.Post, "/api/v1/auth/device", null, Encoding.UTF8.GetBytes(body), "application/json",
                (payload, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, ErrorText(text, status, "登录失败"));
                        return;
                    }

                    var session = MiniJson.ParseSession(text);
                    if (session == null) done?.Invoke(null, "登录回包缺少 access_token");
                    else done?.Invoke(session, null);
                });
        }

        public void WechatLogin(string code, string nickname, string avatarUrl, string device,
            Action<AuthSession, string> done)
        {
            string body = "{\"code\":" + Quote(code)
                + ",\"nickname\":" + Quote(nickname)
                + ",\"avatar_url\":" + Quote(avatarUrl)
                + ",\"device\":" + Quote(device) + "}";
            Send(HttpMethod.Post, "/api/v1/auth/wechat", null, Encoding.UTF8.GetBytes(body), "application/json",
                (payload, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, ErrorText(text, status, "微信登录失败"));
                        return;
                    }

                    var session = MiniJson.ParseSession(text);
                    if (session == null) done?.Invoke(null, "登录回包缺少 access_token");
                    else done?.Invoke(session, null);
                });
        }

        public void Refresh(string refreshToken, Action<AuthSession, string> done)
        {
            string body = "{\"refresh_token\":" + Quote(refreshToken) + "}";
            Send(HttpMethod.Post, "/api/v1/auth/refresh", null, Encoding.UTF8.GetBytes(body), "application/json",
                (payload, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, ErrorText(text, status, "会话刷新失败"));
                        return;
                    }

                    var session = MiniJson.ParseSession(text);
                    if (session == null) done?.Invoke(null, "刷新回包缺少 access_token");
                    else done?.Invoke(session, null);
                });
        }

        public void FetchTicket(string accessToken, Action<string, string> done)
        {
            Send(HttpMethod.Post, "/api/v1/ws-ticket", accessToken, Array.Empty<byte>(), "application/json",
                (payload, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, ErrorText(text, status, "获取连接票据失败"));
                        return;
                    }

                    string ticket = MiniJson.GetString(text, "ticket");
                    if (string.IsNullOrEmpty(ticket)) done?.Invoke(null, "票据回包为空");
                    else done?.Invoke(ticket, null);
                });
        }

        public void Rpc(string accessToken, string name, byte[] payload, Action<byte[], int, string> done)
        {
            Send(HttpMethod.Post, "/api/v1/rpc/" + name, accessToken, payload ?? Array.Empty<byte>(),
                "application/x-protobuf", done);
        }

        private void Send(HttpMethod method, string path, string token, byte[] body, string contentType,
            Action<byte[], int, string> done)
        {
            string url = _baseUrl + path;
            Task.Run(async () =>
            {
                byte[] data = null;
                int status = 0;
                string text = string.Empty;
                try
                {
                    using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                    using (var request = new HttpRequestMessage(method, url))
                    {
                        if (!string.IsNullOrEmpty(token))
                            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                        if (!string.IsNullOrEmpty(contentType))
                        {
                            request.Content = new ByteArrayContent(body ?? Array.Empty<byte>());
                            request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                        }

                        using (var response = await client.SendAsync(request))
                        {
                            status = (int)response.StatusCode;
                            data = await response.Content.ReadAsByteArrayAsync();
                            text = Encoding.UTF8.GetString(data);
                        }
                    }
                }
                catch (Exception e)
                {
                    text = e.Message;
                }

                NetDispatcher.Post(() => done?.Invoke(data, status, text));
            });
        }

        private static string ErrorText(string body, int status, string fallback)
        {
            if (!string.IsNullOrEmpty(body) && status != 0 && status != 200) return body.Trim();
            return status == 0 ? (string.IsNullOrEmpty(body) ? "网络请求失败" : body) : fallback;
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
#else
    /// <summary>WebGL 构建不需要 HTTP 实现（正式入口走 WxMetaApi），保留占位以便统一工厂。</summary>
    internal sealed class PcMetaApi : IMetaApi
    {
        public PcMetaApi(string baseUrl) { }
        public void DeviceLogin(string deviceId, Action<AuthSession, string> done) => done?.Invoke(null, "当前平台不支持 HTTP");
        public void WechatLogin(string code, string nickname, string avatarUrl, string device,
            Action<AuthSession, string> done) => done?.Invoke(null, "当前平台不支持 HTTP");
        public void Refresh(string refreshToken, Action<AuthSession, string> done) => done?.Invoke(null, "当前平台不支持 HTTP");
        public void FetchTicket(string accessToken, Action<string, string> done) => done?.Invoke(null, "当前平台不支持 HTTP");
        public void Rpc(string accessToken, string name, byte[] payload, Action<byte[], int, string> done) => done?.Invoke(null, 0, "当前平台不支持 HTTP");
    }
#endif

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
    /// <summary>微信小游戏：UnityWebRequest 协程，回调天然在主线程。</summary>
    internal sealed class WxMetaApi : IMetaApi
    {
        private readonly string _baseUrl;

        public WxMetaApi(string baseUrl)
        {
            _baseUrl = baseUrl?.TrimEnd('/') ?? string.Empty;
        }

        public void DeviceLogin(string deviceId, Action<AuthSession, string> done)
        {
            string body = "{\"device_id\":\"" + (deviceId ?? string.Empty) + "\"}";
            Request("POST", "/api/v1/auth/device", null, Encoding.UTF8.GetBytes(body), "application/json",
                (data, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, string.IsNullOrEmpty(text) ? "登录失败" : text);
                        return;
                    }

                    var session = MiniJson.ParseSession(text);
                    if (session == null) done?.Invoke(null, "登录回包缺少 access_token");
                    else done?.Invoke(session, null);
                });
        }

        public void WechatLogin(string code, string nickname, string avatarUrl, string device,
            Action<AuthSession, string> done)
        {
            string body = "{\"code\":" + Quote(code)
                + ",\"nickname\":" + Quote(nickname)
                + ",\"avatar_url\":" + Quote(avatarUrl)
                + ",\"device\":" + Quote(device) + "}";
            Request("POST", "/api/v1/auth/wechat", null, Encoding.UTF8.GetBytes(body), "application/json",
                (data, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, string.IsNullOrEmpty(text) ? "微信登录失败" : text);
                        return;
                    }

                    var session = MiniJson.ParseSession(text);
                    if (session == null) done?.Invoke(null, "登录回包缺少 access_token");
                    else done?.Invoke(session, null);
                });
        }

        public void Refresh(string refreshToken, Action<AuthSession, string> done)
        {
            string body = "{\"refresh_token\":\"" + (refreshToken ?? string.Empty) + "\"}";
            Request("POST", "/api/v1/auth/refresh", null, Encoding.UTF8.GetBytes(body), "application/json",
                (data, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, string.IsNullOrEmpty(text) ? "会话刷新失败" : text);
                        return;
                    }

                    var session = MiniJson.ParseSession(text);
                    if (session == null) done?.Invoke(null, "刷新回包缺少 access_token");
                    else done?.Invoke(session, null);
                });
        }

        public void FetchTicket(string accessToken, Action<string, string> done)
        {
            Request("POST", "/api/v1/ws-ticket", accessToken, null, "application/json",
                (data, status, text) =>
                {
                    if (status != 200)
                    {
                        done?.Invoke(null, string.IsNullOrEmpty(text) ? "获取连接票据失败" : text);
                        return;
                    }

                    string ticket = MiniJson.GetString(text, "ticket");
                    if (string.IsNullOrEmpty(ticket)) done?.Invoke(null, "票据回包为空");
                    else done?.Invoke(ticket, null);
                });
        }

        public void Rpc(string accessToken, string name, byte[] payload, Action<byte[], int, string> done)
        {
            Request("POST", "/api/v1/rpc/" + name, accessToken, payload, "application/x-protobuf", done);
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private void Request(string method, string path, string token, byte[] body, string contentType,
            Action<byte[], int, string> done)
        {
            string url = _baseUrl + path;
            HttpPump.Run(Send(url, method, token, body, contentType, done));
        }

        private static IEnumerator Send(string url, string method, string token, byte[] body, string contentType,
            Action<byte[], int, string> done)
        {
            using (var request = new UnityWebRequest(url, method))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.uploadHandler = new UploadHandlerRaw(body ?? Array.Empty<byte>());
                request.SetRequestHeader("Content-Type", contentType);
                if (!string.IsNullOrEmpty(token))
                    request.SetRequestHeader("Authorization", "Bearer " + token);

                // WebGL 不支持 request.timeout，设置会报不支持。
#if !UNITY_WEBGL
                request.timeout = 10;
#endif

                yield return request.SendWebRequest();

                int status = (int)request.responseCode;
                byte[] data = request.downloadHandler != null ? request.downloadHandler.data : null;
                string text = data != null ? Encoding.UTF8.GetString(data) : request.error;
                done?.Invoke(data, status, text);
            }
        }
    }

    /// <summary>给 UnityWebRequest 提供协程宿主。</summary>
    internal sealed class HttpPump : MonoBehaviour
    {
        private static HttpPump s_instance;

        public static void Run(IEnumerator routine)
        {
            if (s_instance == null)
            {
                var go = new GameObject("HttpPump");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<HttpPump>();
            }

            s_instance.StartCoroutine(routine);
        }
    }
#endif
}
