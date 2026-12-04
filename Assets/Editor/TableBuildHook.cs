using ChangPai.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// F5（或启动时存在 Temp/rebuild.flag）：重建 Panel_Table.prefab（含 4 个牌河容器）
    /// → 打开 Main 场景 → 进入 Play。
    /// </summary>
    [InitializeOnLoad]
    public static class TableBuildHook
    {
        private const string CardPath = "Assets/Prefabs/Table/Card.prefab";
        private const string SeatPath = "Assets/Prefabs/Table/Seat.prefab";
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string FlagPath = "Temp/rebuild.flag";

        static TableBuildHook()
        {
            string flag = System.IO.Path.Combine(
                System.IO.Directory.GetParent(Application.dataPath).FullName, FlagPath);
            if (!System.IO.File.Exists(flag)) return;
            System.IO.File.Delete(flag);
            Debug.Log("[Hook] 检测到 rebuild.flag，自动重建并运行");
            RebuildAndRun();
        }

        [MenuItem("长牌/重建+Run 牌桌 _F5", false, 5)]
        public static void RebuildAndRun()
        {
            const string tablePrefab = "Assets/Resources/UI/Panel_Table.prefab";

            // Panel_Table 的控件位置是人工调好的：已存在时只运行、不重建。
            if (System.IO.File.Exists(tablePrefab))
            {
                Debug.Log("[Hook] Panel_Table.prefab 已存在，跳过重建以保留手动调整的位置。");
            }
            else
            {
                var card = AssetDatabase.LoadAssetAtPath<GameObject>(CardPath);
                var seat = AssetDatabase.LoadAssetAtPath<GameObject>(SeatPath);
                if (card == null || seat == null)
                {
                    Debug.LogError($"[Hook] 未找到预制件：Card={CardPath}({card != null}) Seat={SeatPath}({seat != null})");
                    return;
                }

                Debug.Log("[Hook] 重建 Panel_Table ...");
                SceneFactory.RebuildTableUI(card, seat);
                AssetDatabase.SaveAssets();
                Debug.Log("[Hook] 预制件已保存");
            }

            Debug.Log("[Hook] 打开 Main 场景 ...");
            EditorSceneManager.OpenScene(ScenePath);

            Debug.Log("[Hook] 进入 Play 模式 ...");
            EditorApplication.isPlaying = true;
        }
    }
}
