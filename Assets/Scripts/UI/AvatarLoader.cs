using System.Collections;
using System.Collections.Generic;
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
            Object.DontDestroyOnLoad(go);
            _host = go.AddComponent<Host>();
            return _host;
        }

        private sealed class Host : MonoBehaviour
        {
        }
    }
}
