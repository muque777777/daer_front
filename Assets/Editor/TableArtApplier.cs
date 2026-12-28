using System.IO;
using ChangPai.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 把牌桌相关预制件上的占位 Image 统一赋上 Resources/Game 下的英文美术资源，
    /// 让预制件在编辑器里也能直接看到效果图样式（运行时 GameArt 仍会兜底赋图）。
    /// </summary>
    public static class TableArtApplier
    {
        private const string ArtRoot = "Assets/Resources/Game/";
        private const string MarkerPath = "Temp/table_art_pending.marker";

        private static readonly string[] Prefabs =
        {
            "Assets/Prefabs/Table/Seat.prefab",
            "Assets/Prefabs/UI/Panel_Table.prefab",
            "Assets/Prefabs/UI/Panel_Table_Landscape.prefab",
            "Assets/Prefabs/UI/Panel_Rules.prefab"
        };

        [MenuItem("长牌/工具/应用牌桌美术到预制件", false, 51)]
        public static void ApplyAll()
        {
            int updated = 0;
            foreach (var path in Prefabs)
            {
                if (!File.Exists(path)) continue;

                var root = PrefabUtility.LoadPrefabContents(path);
                bool changed;
                if (path.EndsWith("Seat.prefab")) changed = ApplySeat(root);
                else if (path.EndsWith("Panel_Rules.prefab")) changed = ApplyRules(root);
                else changed = ApplyTable(root);
                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                    Debug.Log("[牌桌美术] 已更新 " + path);
                }
                PrefabUtility.UnloadPrefabContents(root);
            }

            EnsureSettingsPanelRegistered();
            AssetDatabase.SaveAssets();
            Debug.Log("[牌桌美术] 完成，更新预制件 " + updated + " 个。");
        }

        /// <summary>牌桌 UIManager 的面板登记表里补上设置面板（否则点侧边栏设置会报找不到预制件）。</summary>
        private static void EnsureSettingsPanelRegistered()
        {
            var settingsAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Panel_Settings.prefab");
            if (settingsAsset == null)
            {
                Debug.LogWarning("[牌桌美术] 找不到 Assets/Prefabs/UI/Panel_Settings.prefab");
                return;
            }

            var settingsPanel = settingsAsset.GetComponent<UIPanel>();
            if (settingsPanel == null)
            {
                Debug.LogWarning("[牌桌美术] Panel_Settings 根节点缺少 UIPanel 组件");
                return;
            }

            foreach (var path in new[] { "Assets/Prefabs/UI/Panel_Table.prefab", "Assets/Prefabs/UI/Panel_Table_Landscape.prefab" })
            {
                if (!File.Exists(path)) continue;

                var root = PrefabUtility.LoadPrefabContents(path);
                var ui = root.GetComponentInChildren<UIManager>(true);
                if (ui != null)
                {
                    var so = new SerializedObject(ui);
                    var list = so.FindProperty("panelPrefabs");
                    bool exists = false;
                    for (int i = 0; i < list.arraySize; i++)
                    {
                        if (list.GetArrayElementAtIndex(i).objectReferenceValue == settingsPanel) { exists = true; break; }
                    }
                    if (!exists)
                    {
                        list.InsertArrayElementAtIndex(list.arraySize);
                        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = settingsPanel;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        Debug.Log("[牌桌美术] 已把 SettingsPanel 注册到 " + path);
                    }
                }
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>编辑器加载脚本后，如果存在待处理标记就自动执行一次赋图。</summary>
        [InitializeOnLoadMethod]
        private static void ApplyOnLoadIfPending()
        {
            if (!File.Exists(MarkerPath)) return;

            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(MarkerPath)) return;
                File.Delete(MarkerPath);
                ApplyAll();
            };
        }

        private static bool ApplySeat(GameObject root)
        {
            bool changed = false;
            changed |= SetSprite(root.transform, "Bg", "SeatPanel", false, true);
            changed |= SetSprite(root.transform, "ActiveFrame", "AvatarFrame", true);
            changed |= SetSprite(root.transform, "Avatar", "DefaultAvatar");
            changed |= SetSprite(root.transform, "Coin", "ScoreIcon", true);
            changed |= SetSprite(root.transform, "Hu", "HuIcon", true);
            return changed;
        }

        private static bool ApplyTable(GameObject root)
        {
            bool changed = false;
            changed |= SetSprite(root.transform, "_imgBackground", "Background");
            changed |= SetSprite(root.transform, "_imgDeck", "DeckIcon", true);
            changed |= SetSprite(root.transform, "_imgPotLeft", "PotBadge", false, true);
            changed |= SetSprite(root.transform, "_imgPotRight", "PotBadge", false, true);

            changed |= SetSprite(root.transform, "_btnInvite", "InviteButton");
            changed |= SetSprite(root.transform, "_imgInviteWeChat", "WeChat", true);
            changed |= SetSprite(root.transform, "_btnReady", "ReadyButton");
            changed |= SetSprite(root.transform, "_btnChangeTable", "ReadyButton");

            changed |= SetSprite(root.transform, "_btnSidebar", "SidebarTab", true);
            changed |= SetSprite(root.transform, "_imgSidebarShade", "SidebarShade");
            changed |= SetSprite(root.transform, "_btnRules", "RulesIcon", true);
            changed |= SetSprite(root.transform, "_btnSettings", "SettingsIcon", true);
            changed |= SetSprite(root.transform, "_btnSupport", "SupportIcon", true);
            changed |= SetSprite(root.transform, "_btnTable", "TableIcon", true);
            changed |= SetSprite(root.transform, "_btnExit", "ExitIcon", true);
            changed |= SetSprite(root.transform, "_btnHint", "HintIcon", true);
            changed |= SetSprite(root.transform, "_btnSort", "SortIcon", true);
            changed |= SetSprite(root.transform, "_btnDistance", "DistanceIcon", true);
            changed |= SetSprite(root.transform, "_btnVote", "VoteIcon", true);
            changed |= SetSprite(root.transform, "_btnSwitch", "SwitchIcon", true);
            changed |= SetSprite(root.transform, "_btnHoldTalk", "VoiceIcon", true);
            changed |= SetSprite(root.transform, "_btnVoice", "MessageIcon", true);
            return changed;
        }

        private static bool ApplyRules(GameObject root)
        {
            bool changed = false;
            changed |= SetSprite(root.transform, "Panel", "PanelBg");
            changed |= SetSprite(root.transform, "CloseButton", "CloseIcon", true);
            return changed;
        }

        private static bool SetSprite(Transform root, string nodeName, string artName, bool preserveAspect = false, bool sliced = false)
        {
            Transform target = null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == nodeName) { target = t; break; }
            }
            if (target == null)
            {
                Debug.LogWarning("[牌桌美术] 找不到节点：" + nodeName + " @ " + root.name);
                return false;
            }

            var image = target.GetComponent<Image>();
            if (image == null)
            {
                Debug.LogWarning("[牌桌美术] 节点没有 Image：" + nodeName + " @ " + root.name);
                return false;
            }

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + artName + ".png");
            if (sprite == null)
            {
                Debug.LogWarning("[牌桌美术] 找不到 Sprite：" + ArtRoot + artName + ".png");
                return false;
            }

            var targetType = sliced ? Image.Type.Sliced : Image.Type.Simple;
            if (image.sprite == sprite && image.type == targetType && image.preserveAspect == preserveAspect && image.color == Color.white)
                return false;

            image.sprite = sprite;
            image.color = Color.white;
            image.type = targetType;
            image.preserveAspect = preserveAspect;
            EditorUtility.SetDirty(image);
            return true;
        }
    }
}
