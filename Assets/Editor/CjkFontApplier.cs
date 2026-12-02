using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 把 UI 预制件里的内置字体（不含中文字形）统一替换为项目内置中文字体。
    /// </summary>
    public static class CjkFontApplier
    {
        private const string FontPath = "Assets/Resources/Fonts/SimHei.ttf";
        private static readonly string[] SearchRoots = { "Assets/Prefabs", "Assets/Resources/UI" };

        [MenuItem("长牌/工具/应用中文字体到全部 UI", false, 50)]
        public static void ApplyAll()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (font == null)
            {
                Debug.LogError("[中文字体] 找不到字体：" + FontPath);
                return;
            }

            int prefabCount = 0;
            int textCount = 0;
            var guids = AssetDatabase.FindAssets("t:Prefab", SearchRoots);

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                bool changed = false;
                int localCount = 0;

                foreach (var text in root.GetComponentsInChildren<Text>(true))
                {
                    if (text.font == font) continue;

                    Debug.Log("[中文字体] " + path + " -> " + text.name + " 字体路径=" +
                        (text.font == null ? "<null>" : AssetDatabase.GetAssetPath(text.font)));

                    text.font = font;
                    EditorUtility.SetDirty(text);
                    changed = true;
                    localCount++;
                    textCount++;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    AssetDatabase.Refresh();
                    prefabCount++;
                    Debug.Log("[中文字体] 已保存 " + path + "，替换 " + localCount + " 个文本。");
                }

                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[中文字体] 扫描到 " + guids.Length + " 个预制件，已更新 " + prefabCount +
                " 个预制件中的 " + textCount + " 个文本。");
        }
    }
}
