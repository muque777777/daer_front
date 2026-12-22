using ChangPai.Game;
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
        public const string TableLandscapeUI = "UI/Panel_Table_Landscape";

        /// <summary>当前显示的界面标识："login" / "lobby" / "table"，未加载时为空。</summary>
        public static string Current { get; private set; } = string.Empty;

        public static bool IsLobby => Current == LobbyKey;
        public static bool IsTable => Current == TableKey;

        public static void LoadLogin()
        {
            // 登录界面固定竖屏：从牌桌横屏状态退出时也要切回竖屏。
            ScreenOrientationSwitch.EnsurePortrait();
            Show(LoginKey, LoginUI);
        }

        public static void LoadLobby()
        {
            // 回到大厅即视为回放结束，避免残留的回放数据影响下次进桌。
            ReplaySession.Clear();

            // 大厅固定竖屏：只有牌桌内允许横屏。
            ScreenOrientationSwitch.EnsurePortrait();
            Show(LobbyKey, LobbyUI);
        }

        /// <summary>进入牌桌固定用竖屏界面；横屏只在牌桌内由 <see cref="SwapTableLayout"/> 切换。</summary>
        public static void LoadTable() => Show(TableKey, TableUI);

        /// <summary>进入牌桌回放：复用竖屏牌桌界面，回放数据由 <see cref="Game.ReplaySession"/> 提供。</summary>
        public static void LoadReplay()
        {
            ScreenOrientationSwitch.EnsurePortrait();
            Show(TableKey, TableUI);
        }

        /// <summary>是否存在对应朝向的牌桌预制件。</summary>
        public static bool HasTableLayout(bool landscape)
        {
            var loader = UISceneBootstrap.Instance;
            return loader != null && loader.HasPrefab(landscape ? TableLandscapeUI : TableUI);
        }

        /// <summary>静默换成对应朝向的牌桌预制件，保留牌局状态（不显示加载层）。</summary>
        public static bool SwapTableLayout(bool landscape)
        {
            var loader = UISceneBootstrap.Instance;
            if (loader == null) return false;

            TableController.PreserveStateOnSwap = true;
            bool ok = loader.Swap(landscape ? TableLandscapeUI : TableUI);
            if (!ok) TableController.PreserveStateOnSwap = false;
            return ok;
        }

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
                case TableLandscapeUI:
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
