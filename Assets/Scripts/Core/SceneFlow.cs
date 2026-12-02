using UnityEngine.SceneManagement;

namespace ChangPai
{
    /// <summary>三个主场景的跳转入口。</summary>
    public static class SceneFlow
    {
        public const string LoginScene = "Login";
        public const string LobbyScene = "Lobby";
        public const string TableScene = "GameWindows";

        public static void LoadLogin() => Load(LoginScene);

        public static void LoadLobby() => Load(LobbyScene);

        public static void LoadTable() => Load(TableScene);

        /// <summary>按服务端返回的场景标识跳转："login" / "lobby" / "table"。</summary>
        public static void LoadByKey(string key)
        {
            switch ((key ?? string.Empty).ToLowerInvariant())
            {
                case "table":
                    LoadTable();
                    break;
                case "login":
                    LoadLogin();
                    break;
                default:
                    LoadLobby();
                    break;
            }
        }

        public static void Load(string sceneName)
        {
            if (SceneManager.GetActiveScene().name == sceneName) return;
            SceneManager.LoadScene(sceneName);
        }
    }
}
