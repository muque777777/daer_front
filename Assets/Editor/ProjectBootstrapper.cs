using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 生成项目框架内容：UI 弹窗预制件、牌/座位预制件、单场景 Main，并写入 Build Settings。
    /// 已移除菜单入口：界面统一由人工手拼或用面板脚本生成器创建，不再一键全量生成。
    /// 仅保留命令行入口：Tuanjie.exe -batchmode -quit -projectPath &lt;项目&gt; -executeMethod ChangPai.EditorTools.ProjectBootstrapper.GenerateAll
    /// </summary>
    public static class ProjectBootstrapper
    {
        public const string PanelFolder = "Assets/Prefabs/UI";
        public const string LoginPrefabFolder = "Assets/Resources/UI";
        public const string TablePrefabFolder = "Assets/Prefabs/Table";
        public const string SceneFolder = "Assets/Scenes";

        public static void GenerateAll()
        {
            AssetDatabase.Refresh();

            Debug.Log("[生成器] 生成 UI 弹窗预制件...");
            var panels = PanelFactory.BuildAll(PanelFolder);

            Debug.Log("[生成器] 生成登录界面预制件（Resources）...");
            PanelFactory.BuildLogin(LoginPrefabFolder + "/Panel_Login.prefab");

            Debug.Log("[生成器] 生成牌桌预制件...");
            var card = PrefabFactory.BuildCard(TablePrefabFolder + "/Card.prefab");
            var seat = PrefabFactory.BuildSeat(TablePrefabFolder + "/Seat.prefab");

            Debug.Log("[生成器] 生成大厅界面预制件（Resources）...");
            SceneFactory.BuildLobbyUIPrefab(panels);

            // Panel_Table 的控件位置是人工调好的，已存在时不再重建，避免覆盖手动布局。
            string tablePrefab = LoginPrefabFolder + "/Panel_Table.prefab";
            if (System.IO.File.Exists(tablePrefab))
            {
                Debug.Log("[生成器] 已存在 Panel_Table.prefab，跳过牌桌界面重建（保留手动调整的位置）。");
            }
            else
            {
                SceneFactory.BuildTableUIPrefab(panels, card, seat);
            }

            Debug.Log("[生成器] 生成单场景 Main...");
            SceneFactory.BuildMain(SceneFolder);

            ConfigurePlayerSettings();
            ConfigureBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[生成器] 完成：场景与预制件已生成。");
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "ChangPai";
            PlayerSettings.productName = "长牌小游戏";
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
        }

        private static void ConfigureBuildSettings()
        {
            var mainScene = SceneFolder + "/Main.unity";
            var list = new List<EditorBuildSettingsScene>();

            if (System.IO.File.Exists(mainScene))
                list.Add(new EditorBuildSettingsScene(mainScene, true));
            else
                Debug.LogWarning($"[生成器] 场景不存在: {mainScene}");

            // 保留 Build Profile 等非场景条目
            foreach (var entry in EditorBuildSettings.scenes)
            {
                if (!entry.path.EndsWith(".unity"))
                    list.Add(entry);
            }

            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log($"[生成器] Build Settings 已写入 {list.Count} 个条目。");
        }
    }
}
