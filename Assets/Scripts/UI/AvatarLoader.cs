using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 微信头像加载：按 URL 下载纹理并缓存为 Sprite，下载失败时保留占位图。
    /// 同一个 URL 只会下载一次，多个 Image 复用同一张 Sprite。
    /// </summary>
    public static class AvatarLoader
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, List<Image>> Pending = new Dictionary<string, List<Image>>();
        // 无法解码的内联图（如 SVG 占位图）与下载失败的地址，记录一次后不再重复尝试和刷日志。
        private static readonly HashSet<string> Unsupported = new HashSet<string>();
        private static Host _host;

        /// <summary>把 url 对应的头像显示到 target；url 为空时清空头像。</summary>
        public static void Load(string url, Image target)
        {
            if (target == null) return;

            url = (url ?? string.Empty).Trim();
            if (url.Length == 0)
            {
                target.sprite = null;
                return;
            }

            // 服务端会下发 data: 内联图，UnityWebRequest 无法当成 URL 下载（Curl error 3），必须本地处理。
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                LoadDataUri(url, target);
                return;
            }

            if (Unsupported.Contains(url)) return;

            if (Cache.TryGetValue(url, out var cached))
            {
                Apply(target, cached);
                return;
            }

            if (Pending.TryGetValue(url, out var waiting))
            {
                if (!waiting.Contains(target)) waiting.Add(target);
                return;
            }

            var targets = new List<Image> { target };
            Pending[url] = targets;
            EnsureHost().StartCoroutine(Download(url, targets));
        }

        /// <summary>
        /// 处理 data: 内联图：png/jpeg 等可解码的直接本地生成 Sprite，
        /// SVG 占位图无法解码，保留预制件里的占位图并静默跳过（不再报下载失败）。
        /// </summary>
        private static void LoadDataUri(string url, Image target)
        {
            if (Cache.TryGetValue(url, out var cached))
            {
                Apply(target, cached);
                return;
            }

            if (Unsupported.Contains(url)) return;

            var sprite = DecodeDataUri(url);
            if (sprite == null)
            {
                Unsupported.Add(url);
                return;
            }

            Cache[url] = sprite;
            Apply(target, sprite);
        }

        private static Sprite DecodeDataUri(string url)
        {
            int comma = url.IndexOf(',');
            if (comma < 0) return null;

            string header = url.Substring(5, comma - 5).ToLowerInvariant();
            if (!header.StartsWith("image/") || header.Contains("svg")) return null;

            try
            {
                string payload = url.Substring(comma + 1);
                byte[] bytes = header.EndsWith(";base64")
                    ? Convert.FromBase64String(payload.Trim())
                    : Encoding.UTF8.GetBytes(Uri.UnescapeDataString(payload));
                if (bytes.Length == 0) return null;

                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes))
                {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                var sprite = Sprite.Create(texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 100f);
                sprite.name = "wx_avatar";
                return sprite;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Avatar] 内联头像解析失败: {e.Message}");
                return null;
            }
        }

        private static void Apply(Image target, Sprite sprite)
        {
            if (target == null || sprite == null) return;
            if (target.sprite != sprite) target.sprite = sprite;
            // 占位图是半透明白色底，加载成功后恢复不透明，避免头像发灰看不清。
            if (target.color != Color.white) target.color = Color.white;
        }

        private static IEnumerator Download(string url, List<Image> targets)
        {
            Sprite sprite = null;
            using (var request = UnityWebRequestTexture.GetTexture(url, true))
            {
                request.timeout = 10;
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    var texture = DownloadHandlerTexture.GetContent(request);
                    if (texture != null)
                    {
                        sprite = Sprite.Create(texture,
                            new Rect(0f, 0f, texture.width, texture.height),
                            new Vector2(0.5f, 0.5f), 100f);
                        sprite.name = "wx_avatar";
                    }
                }
                else
                {
                    // 同一地址只报一次，避免同屏多个头像重复刷屏。
                    if (Unsupported.Add(url))
                        Debug.LogWarning($"[Avatar] 下载失败 {url}: {request.error}");
                }
            }

            Pending.Remove(url);
            if (sprite == null) yield break;

            Cache[url] = sprite;
            foreach (var target in targets) Apply(target, sprite);
        }

        private static Host EnsureHost()
        {
            if (_host != null) return _host;

            var go = new GameObject("AvatarLoader");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _host = go.AddComponent<Host>();
            return _host;
        }

        private sealed class Host : MonoBehaviour
        {
        }
    }
}
