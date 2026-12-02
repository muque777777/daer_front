using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// UI 控件查找工具：统一封装按层级路径获取组件的逻辑，并对结果做缓存。
    /// 缓存挂在查找根节点（UIFinderCache）上，随节点销毁自动释放，不会跨场景残留。
    /// 用法：this.FindComponent&lt;Button&gt;("Panel/Content/StartButton")
    /// </summary>
    public static class UIFinder
    {
        /// <summary>从组件所在节点开始，按相对路径查找子节点组件（带缓存）。</summary>
        public static T FindComponent<T>(this Component root, string path) where T : Component
        {
            return root != null ? FindComponent<T>(root.transform, path) : null;
        }

        /// <summary>按相对路径查找子节点组件（带缓存）。</summary>
        public static T FindComponent<T>(this Transform root, string path) where T : Component
        {
            if (root == null || string.IsNullOrEmpty(path)) return null;

            var cache = root.GetComponent<UIFinderCache>();
            if (cache == null)
            {
                cache = root.gameObject.AddComponent<UIFinderCache>();
                cache.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
            }

            return cache.Find<T>(path);
        }

        /// <summary>查找按钮下的 "Label" 文本（按钮框架统一使用该命名）。</summary>
        public static Text FindButtonLabel(this Button button)
        {
            if (button == null) return null;
            var label = button.transform.Find("Label");
            return label != null ? label.GetComponent<Text>() : null;
        }

        /// <summary>清空指定节点下的查找缓存（层级被动态替换/重建时调用）。</summary>
        public static void ClearFindCache(this Component root)
        {
            if (root == null) return;
            var cache = root.GetComponent<UIFinderCache>();
            if (cache != null) cache.Clear();
        }

        /// <summary>清空指定节点下的查找缓存（层级被动态替换/重建时调用）。</summary>
        public static void ClearFindCache(this Transform root)
        {
            if (root == null) return;
            var cache = root.GetComponent<UIFinderCache>();
            if (cache != null) cache.Clear();
        }
    }
}
