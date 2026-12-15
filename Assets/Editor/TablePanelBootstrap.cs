using System.Collections.Generic;
using ChangPai.Game;
using ChangPai.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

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
        private const string ActionChoicePrefabPath = PanelFolder + "/Panel_ActionChoice.prefab";
        private const string RoomClosedPrefabPath = PanelFolder + "/Panel_RoomClosed.prefab";
        private const string SeatPrefabPath = "Assets/Prefabs/Table/Seat.prefab";
        private const string ScenePath = "Assets/Scenes/Main.unity";

        [InitializeOnLoadMethod]
        private static void QueueEnsure()
        {
            // 编辑器失焦时不暂停运行，避免网络心跳中断导致不断重连。
            PlayerSettings.runInBackground = true;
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
            PlayerSettings.runInBackground = true;
            MoveLegacyPrefabs();
            EnsureDissolveVotePrefab();
            EnsureLocationConfirmPrefab();
            EnsureActionChoicePrefab();
            EnsureRoomClosedPrefab();
            EnsureSeatActiveFrame();
            EnsureTableActionBar();
            EnsureTableLayout();
            WireIntoTable();
            WireIntoLobby();
            WireSceneLoader();
        }

        /// <summary>给 Panel_Table.prefab 补上操作栏节点并绑定 TableController.actionBar。</summary>
        private static void EnsureTableActionBar()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(TablePrefabPath) == null) return;

            var contents = PrefabUtility.LoadPrefabContents(TablePrefabPath);
            if (contents == null) return;

            try
            {
                var controller = contents.GetComponent<TableController>();
                if (controller == null) return;

                var so = new SerializedObject(controller);
                var prop = so.FindProperty("actionBar");
                if (prop == null) return;

                var bar = contents.transform.Find("_trActionBar") as RectTransform;
                bool changed = false;
                if (bar == null)
                {
                    var go = new GameObject("_trActionBar", typeof(RectTransform));
                    bar = (RectTransform)go.transform;
                    bar.SetParent(contents.transform, false);

                    var uiRoot = contents.transform.Find("UI");
                    if (uiRoot != null) bar.SetSiblingIndex(uiRoot.GetSiblingIndex());
                    changed = true;
                }

                // 操作栏固定在牌河（540..634）与最后出牌（945..1085）之间的空白带，
                // 保证吃/碰/招/胡/比牌等按钮不遮挡任何牌。
                changed |= SetRect(bar,
                    new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 730f), new Vector2(1040f, 76f));

                if (prop.objectReferenceValue != bar)
                {
                    prop.objectReferenceValue = bar;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }

                if (changed) PrefabUtility.SaveAsPrefabAsset(contents, TablePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        /// <summary>按参考视频调整现有 Panel_Table 预制件的倒计时与出牌线位置。</summary>
        private static void EnsureTableLayout()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(TablePrefabPath) == null) return;

            var contents = PrefabUtility.LoadPrefabContents(TablePrefabPath);
            if (contents == null) return;

            try
            {
                bool changed = false;

                // 倒计时：牌桌上方正中央，避开状态文字与牌堆
                var countdown = contents.transform.Find("_txtCountdown") as RectTransform;
                if (countdown != null)
                {
                    changed |= SetRect(countdown,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                        new Vector2(0f, 560f), new Vector2(240f, 100f));
                }

                // 出牌线：手牌上方、底部固定按钮下方
                var playLine = contents.transform.Find("_trPlayLine") as RectTransform;
                if (playLine != null)
                {
                    changed |= SetRect(playLine,
                        new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                        new Vector2(0f, 344f), new Vector2(1000f, 14f));
                }

                if (changed) PrefabUtility.SaveAsPrefabAsset(contents, TablePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        /// <summary>设置 RectTransform 的锚点/位置/尺寸，返回是否有变化。</summary>
        private static bool SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            if (rect.anchorMin == anchorMin && rect.anchorMax == anchorMax && rect.pivot == pivot &&
                rect.anchoredPosition == anchoredPosition && rect.sizeDelta == sizeDelta)
                return false;

            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            return true;
        }

        /// <summary>给 Seat.prefab 补上头像呼吸框节点并绑定 SeatView.activeFrame。</summary>
        private static void EnsureSeatActiveFrame()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SeatPrefabPath) == null) return;

            var contents = PrefabUtility.LoadPrefabContents(SeatPrefabPath);
            if (contents == null) return;

            try
            {
                var seatView = contents.GetComponent<SeatView>();
                var avatar = contents.transform.Find("Avatar") as RectTransform;
                if (seatView == null || avatar == null) return;

                bool changed = false;
                var existing = contents.transform.Find("ActiveFrame");
                var frame = existing != null ? existing.GetComponent<Image>() : null;

                if (frame == null)
                {
                    var go = new GameObject("ActiveFrame", typeof(RectTransform), typeof(Image));
                    var rect = (RectTransform)go.transform;
                    rect.SetParent(contents.transform, false);
                    rect.anchorMin = avatar.anchorMin;
                    rect.anchorMax = avatar.anchorMax;
                    rect.pivot = avatar.pivot;
                    rect.localScale = Vector3.one;

                    Vector2 grow = new Vector2(16f, 16f);
                    rect.sizeDelta = avatar.sizeDelta + grow;
                    // 以 Avatar 中心为基准四周外扩，保证边框均匀
                    rect.anchoredPosition = avatar.anchoredPosition
                        + new Vector2((avatar.pivot.x - 0.5f) * grow.x, (avatar.pivot.y - 0.5f) * grow.y);
                    rect.SetSiblingIndex(avatar.GetSiblingIndex());

                    frame = go.GetComponent<Image>();
                    frame.raycastTarget = false;
                    changed = true;
                }

                frame.color = new Color(1f, 0.84f, 0.33f, 0.6f);

                var so = new SerializedObject(seatView);
                var prop = so.FindProperty("activeFrame");
                if (prop != null && prop.objectReferenceValue != frame)
                {
                    prop.objectReferenceValue = frame;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }

                if (changed) PrefabUtility.SaveAsPrefabAsset(contents, SeatPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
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

        private static void EnsureActionChoicePrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<ActionChoicePanel>(ActionChoicePrefabPath) != null) return;

            PanelFactory.BuildActionChoice(ActionChoicePrefabPath);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureRoomClosedPrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<RoomClosedPanel>(RoomClosedPrefabPath) != null) return;

            PanelFactory.BuildRoomClosed(RoomClosedPrefabPath);
            AssetDatabase.SaveAssets();
        }

        /// <summary>把房间解散汇总弹窗挂到 Panel_Lobby 的 UIManager。</summary>
        private static void WireIntoLobby()
        {
            var lobby = AssetDatabase.LoadAssetAtPath<GameObject>(PanelFolder + "/Panel_Lobby.prefab");
            if (lobby == null) return;

            var manager = lobby.GetComponentInChildren<UIManager>(true);
            if (manager == null) return;

            var prefab = AssetDatabase.LoadAssetAtPath<RoomClosedPanel>(RoomClosedPrefabPath);
            if (prefab == null) return;

            var serialized = new SerializedObject(manager);
            var list = serialized.FindProperty("panelPrefabs");
            if (list == null) return;

            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == prefab) return;
            }

            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SavePrefabAsset(lobby);
            AssetDatabase.SaveAssets();
            Debug.Log("[UI] 房间解散弹窗已挂到 Panel_Lobby 的 UIManager。");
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
                AssetDatabase.LoadAssetAtPath<ActionChoicePanel>(ActionChoicePrefabPath),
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
