using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 牌桌美术资源加载：按「分类/英文名」从 Resources/Game/&lt;分类&gt;/&lt;英文名&gt; 读取贴图并赋给 Image。
    /// 分类目录与效果图一一对应：Sidebar/Deal/Chi/Replay/Opening/EffectText/Result/HuHint/Rules。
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
