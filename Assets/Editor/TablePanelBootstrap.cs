using System.Collections.Generic;
using ChangPai.Game;
using ChangPai.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 确保全部 UI 预制件统一放在 Assets/Prefabs/UI（Resources 下不再放预制件），
    /// 并把牌桌弹窗挂到 Panel_Table 的 UIManager、把登录/大厅/牌桌预制件接入 Main 场景加载器。
    /// 编辑器加载脚本后自动执行，已就绪时直接跳过。
    /// </summary>
    public static class TablePanelBootstrap
    {
        private const string PanelFolder = "Assets/Prefabs/UI";
        private const string LegacyPanelFolder = "Assets/Resources/UI";
        private const string TablePrefabPath = PanelFolder + "/Panel_Table.prefab";
        private const string LegacyTablePrefabPath = LegacyPanelFolder + "/Panel_Table.prefab";
        private const string DissolvePrefabPath = PanelFolder + "/Panel_DissolveVote.prefab";
        private const string LocationPrefabPath = PanelFolder + "/Panel_LocationConfirm.prefab";
        private const string ScenePath = "Assets/Scenes/Main.unity";

        [InitializeOnLoadMethod]
        private static void QueueEnsure()
        {
            EditorApplication.delayCall += EnsureWhenReady;
        }

        private static void EnsureWhenReady()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
                return;
            }
            if (EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += EnsureWhenReady;
                return;
            }

            Ensure();
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.delayCall += EnsureWhenReady;
        }

        /// <summary>可重复执行：迁移预制件、补齐牌桌弹窗、接线场景加载器。</summary>
        public static void Ensure()
        {
            MoveLegacyPrefabs();
            EnsureDissolveVotePrefab();
            EnsureLocationConfirmPrefab();
            WireIntoTable();
            WireSceneLoader();
        }

        /// <summary>把 Assets/Resources/UI 下的预制件全部迁到 Assets/Prefabs/UI（保留 GUID）。</summary>
        private static void MoveLegacyPrefabs()
        {
            if (!AssetDatabase.IsValidFolder(LegacyPanelFolder)) return;

            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { LegacyPanelFolder });
            if (guids.Length == 0) return;

            foreach (string guid in guids)
            {
                string oldPath = AssetDatabase.GUIDToAssetPath(guid);
                string newPath = PanelFolder + "/" + System.IO.Path.GetFileName(oldPath);

                if (AssetDatabase.LoadAssetAtPath<GameObject>(newPath) != null)
                {
                    Debug.LogWarning($"[UI] 目标已存在同名预制件，跳过迁移：{oldPath} -> {newPath}");
                    continue;
                }

                string error = AssetDatabase.MoveAsset(oldPath, newPath);
                if (!string.IsNullOrEmpty(error))
                    Debug.LogError($"[UI] 迁移预制件失败：{oldPath} -> {newPath}，{error}");
                else
                    Debug.Log($"[UI] 预制件已迁移：{oldPath} -> {newPath}");
            }

            AssetDatabase.SaveAssets();
        }

        private static void EnsureDissolveVotePrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<DissolveVotePanel>(DissolvePrefabPath) != null) return;

            var root = new GameObject("Panel_DissolveVote", typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(1080f, 1920f);

            var panel = root.AddComponent<DissolveVotePanel>();
            panel.BuildUi();

            PrefabUtility.SaveAsPrefabAsset(root, DissolvePrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[UI] 已生成解散投票预制件 {DissolvePrefabPath}");
        }

        private static void EnsureLocationConfirmPrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LocationPrefabPath) != null) return;

            PanelFactory.BuildLocationConfirm(LocationPrefabPath);
            AssetDatabase.SaveAssets();
        }

        private static void WireIntoTable()
        {
            var table = AssetDatabase.LoadAssetAtPath<GameObject>(TablePrefabPath);
            if (table == null) table = AssetDatabase.LoadAssetAtPath<GameObject>(LegacyTablePrefabPath);
            if (table == null) return;

            var manager = table.GetComponentInChildren<UIManager>(true);
            if (manager == null) return;

            var wanted = new List<UIPanel>
            {
                AssetDatabase.LoadAssetAtPath<DissolveVotePanel>(DissolvePrefabPath),
                AssetDatabase.LoadAssetAtPath<LocationConfirmPanel>(LocationPrefabPath),
                AssetDatabase.LoadAssetAtPath<VoicePanel>(PanelFolder + "/Panel_Voice.prefab"),
            };

            var serialized = new SerializedObject(manager);
            var list = serialized.FindProperty("panelPrefabs");
            if (list == null) return;

            bool changed = false;
            foreach (var prefab in wanted)
            {
                if (prefab == null) continue;

                bool exists = false;
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == prefab)
                    {
                        exists = true;
                        break;
                    }
                }
                if (exists) continue;

                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = prefab;
                changed = true;
            }

            if (!changed) return;

            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SavePrefabAsset(table);
            AssetDatabase.SaveAssets();
            Debug.Log("[UI] 牌桌弹窗已挂到 Panel_Table 的 UIManager。");
        }

        /// <summary>把登录 / 大厅 / 牌桌预制件引用写入 Main 场景的 UISceneBootstrap。</summary>
        private static void WireSceneLoader()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) return;

            var scene = EditorSceneManager.GetSceneByPath(ScenePath);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                opened = true;
            }
            if (!scene.IsValid()) return;

            var prefabs = new List<GameObject>
            {
                AssetDatabase.LoadAssetAtPath<GameObject>(PanelFolder + "/Panel_Login.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>(PanelFolder + "/Panel_Lobby.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>(PanelFolder + "/Panel_Table.prefab"),
            };

            if (prefabs.Exists(prefab => prefab == null))
            {
                Debug.LogWarning("[UI] 登录/大厅/牌桌预制件未齐全，跳过场景加载器接线。");
                if (opened) EditorSceneManager.CloseScene(scene, true);
                return;
            }

            bool changed = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var bootstrap in root.GetComponentsInChildren<UISceneBootstrap>(true))
                {
                    var serialized = new SerializedObject(bootstrap);
                    var list = serialized.FindProperty("uiPrefabs");
                    if (list == null || SameList(list, prefabs)) continue;

                    list.arraySize = prefabs.Count;
                    for (int i = 0; i < prefabs.Count; i++)
                        list.GetArrayElementAtIndex(i).objectReferenceValue = prefabs[i];
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[UI] Main 场景界面加载器已接入 Assets/Prefabs/UI 下的界面预制件。");
            }

            if (opened) EditorSceneManager.CloseScene(scene, true);
        }

        private static bool SameList(SerializedProperty list, List<GameObject> prefabs)
        {
            if (list.arraySize != prefabs.Count) return false;
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue != prefabs[i]) return false;
            }
            return true;
        }
    }
}
