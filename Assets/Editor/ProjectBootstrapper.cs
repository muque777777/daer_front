using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 一键生成项目框架内容：UI 弹窗预制件、牌/座位预制件、三个场景，并写入 Build Settings。
    /// 菜单：长牌 / 生成全部场景与预制件
    /// 命令行：Tuanjie.exe -batchmode -quit -projectPath &lt;项目&gt; -executeMethod ChangPai.EditorTools.ProjectBootstrapper.GenerateAll
    /// </summary>
    public static class ProjectBootstrapper
    {
        public const string PanelFolder = "Assets/Prefabs/UI";
        public const string LoginPrefabFolder = "Assets/Resources/UI";
        public const string TablePrefabFolder = "Assets/Prefabs/Table";
        public const string SceneFolder = "Assets/Scenes";

        [MenuItem("长牌/生成全部场景与预制件", false, 1)]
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

            Debug.Log("[生成器] 生成 Login / Lobby / GameWindows 场景...");
            SceneFactory.BuildAll(SceneFolder, panels, card, seat);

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
            var scenePaths = new[]
            {
                SceneFolder + "/Login.unity",
                SceneFolder + "/Lobby.unity",
                SceneFolder + "/GameWindows.unity",
            };

            var list = new List<EditorBuildSettingsScene>();
            foreach (var path in scenePaths)
            {
                if (System.IO.File.Exists(path))
                    list.Add(new EditorBuildSettingsScene(path, true));
                else
                    Debug.LogWarning($"[生成器] 场景不存在: {path}");
            }

            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log($"[生成器] Build Settings 已写入 {list.Count} 个场景。");
        }
    }
}
