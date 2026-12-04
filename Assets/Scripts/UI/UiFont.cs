using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.UI
{
    /// <summary>
    /// 全局中文字体。内置字体 LegacyRuntime/Arial 不含中文字形，
    /// WebGL/微信小游戏下中文会整段消失，因此统一使用 Resources 里带中文的 SimHei。
    /// </summary>
    public static class UiFont
    {
        private const string ResourcePath = "Fonts/SimHei";
        private static Font _font;

        public static Font Default
        {
            get
            {
                if (_font != null) return _font;

                _font = Resources.Load<Font>(ResourcePath);
                if (_font == null)
                {
                    Debug.LogWarning("[UiFont] 未找到中文字体 Resources/" + ResourcePath + "，回退到内置字体。");
                    _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }

                return _font;
            }
        }

        /// <summary>把根节点下所有文本统一换成中文字体。</summary>
        public static void ApplyAll(GameObject root)
        {
            if (root == null) return;

            var font = Default;
            foreach (var text in root.GetComponentsInChildren<Text>(true))
                text.font = font;
        }
    }
}
