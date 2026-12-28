using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 牌桌美术资源加载：统一从 Resources/Game 读取英文名贴图并赋给 Image。
    /// 预制件里的 m_Sprite 都是空占位，运行时按名字赋图，避免依赖 meta guid。
    /// </summary>
    public static class GameArt
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>按英文名加载 Game 目录下的 Sprite（带缓存，找不到返回 null）。</summary>
        public static Sprite Load(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (Cache.TryGetValue(name, out var sprite)) return sprite;

            sprite = Resources.Load<Sprite>("Game/" + name);
            if (sprite == null) Debug.LogWarning("[GameArt] 缺少资源 Game/" + name);
            Cache[name] = sprite;
            return sprite;
        }

        /// <summary>给 Image 赋图并恢复白色（避免预制件占位色乘色）；sliced 为 true 时使用九宫格。</summary>
        public static bool Apply(Image image, string name, bool preserveAspect = false, bool sliced = false)
        {
            if (image == null) return false;

            var sprite = Load(name);
            if (sprite == null) return false;

            image.sprite = sprite;
            image.color = Color.white;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = preserveAspect;
            return true;
        }
    }
}
