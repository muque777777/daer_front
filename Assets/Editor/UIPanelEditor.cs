using ChangPai.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 所有 UIPanel 子类脚本的 Inspector 扩展：提供「刷新组件获取」按钮，
    /// 按预制件里的 _txt / _btn / _img 等前缀重新生成字段与 Awake 获取代码。
    /// </summary>
    [CustomEditor(typeof(UIPanel), true)]
    public class UIPanelEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();

            var panel = (UIPanel)target;
            string prefabPath = ResolvePrefabPath(panel);
            string scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(panel));

            if (string.IsNullOrEmpty(prefabPath) || !prefabPath.EndsWith(".prefab") ||
                string.IsNullOrEmpty(scriptPath) || !scriptPath.EndsWith(".cs"))
            {
                EditorGUILayout.HelpBox("请在预制件（Prefab 模式或预制件实例）中打开该面板后再刷新。", MessageType.Info);
                return;
            }

            EditorGUILayout.HelpBox(
                "按 _btn / _txt / _img 等前缀重新扫描当前预制件，刷新脚本中的控件字段与 Awake 获取代码；OnOpen / OnClose 等业务代码会保留。",
                MessageType.None);

            if (GUILayout.Button("刷新组件获取", GUILayout.Height(32f)))
            {
                PanelScriptGenerator.RefreshFromPrefab(prefabPath, scriptPath);
            }
        }

        /// <summary>
        /// 解析当前面板所在的预制件路径：
        /// Prefab 模式优先用 PrefabStage.prefabAssetPath，其次才是预制件实例/资源路径。
        /// </summary>
        private static string ResolvePrefabPath(UIPanel panel)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.prefabContentsRoot != null &&
                (panel.gameObject == stage.prefabContentsRoot ||
                 panel.transform.IsChildOf(stage.prefabContentsRoot.transform)))
            {
                return stage.prefabAssetPath;
            }

            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(panel);
            if (string.IsNullOrEmpty(path) && panel.gameObject != null)
                path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(panel.gameObject);
            if (string.IsNullOrEmpty(path))
                path = AssetDatabase.GetAssetPath(panel);
            return path;
        }
    }
}
