using ChangPai.UI;
using UnityEngine;

namespace ChangPai
{
    /// <summary>单场景内的界面切换入口（登录 / 大厅 / 牌桌）。</summary>
    public static class SceneFlow
    {
        public const string LoginKey = "login";
        public const string LobbyKey = "lobby";
        public const string TableKey = "table";

        // 界面标识：UISceneBootstrap 按最后一段预制件名在 uiPrefabs（Assets/Prefabs/UI）中匹配
        public const string LoginUI = "UI/Panel_Login";
        public const string LobbyUI = "UI/Panel_Lobby";
        public const string TableUI = "UI/Panel_Table";

        /// <summary>当前显示的界面标识："login" / "lobby" / "table"，未加载时为空。</summary>
        public static string Current { get; private set; } = string.Empty;

        public static bool IsLobby => Current == LobbyKey;
        public static bool IsTable => Current == TableKey;

        public static void LoadLogin() => Show(LoginKey, LoginUI);

        public static void LoadLobby() => Show(LobbyKey, LobbyUI);

        public static void LoadTable() => Show(TableKey, TableUI);

        /// <summary>按服务端返回的场景标识跳转："login" / "lobby" / "table"。</summary>
        public static void LoadByKey(string key)
        {
            switch ((key ?? string.Empty).ToLowerInvariant())
            {
                case TableKey:
                    LoadTable();
                    break;
                case LoginKey:
                    LoadLogin();
                    break;
                default:
                    LoadLobby();
                    break;
            }
        }

        public static void Load(string key) => LoadByKey(key);

        /// <summary>由 UISceneBootstrap 在界面实例化完成后回调，同步当前界面标识。</summary>
        internal static void NotifyShown(string prefabPath)
        {
            switch (prefabPath)
            {
                case LoginUI:
                    Current = LoginKey;
                    break;
                case LobbyUI:
                    Current = LobbyKey;
                    break;
                case TableUI:
                    Current = TableKey;
                    break;
            }
        }

        private static void Show(string key, string prefabPath)
        {
            var loader = UISceneBootstrap.Instance;
            if (loader == null)
            {
                Debug.LogError("[UI] 未找到 UISceneBootstrap，无法切换界面：" + key);
                return;
            }

            Current = key;
            loader.Show(prefabPath);
        }
    }
}
