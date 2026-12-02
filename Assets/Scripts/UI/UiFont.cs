using UnityEngine;

namespace ChangPai.UI
{
    /// <summary>
    /// 全局中文字体。内置字体 LegacyRuntime/Arial 不含中文字形，
    /// WebGL/微信小游戏下中文会整段消失，因此统一从 Resources 读取带中文的 TTF。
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
    }
}
