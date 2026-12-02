using UnityEngine;

namespace ChangPai.Game
{
    /// <summary>
    /// 登录场景启动器：登录界面是独立预制件（Resources/UI/Panel_Login），
    /// 运行时实例化到场景的 UIRoot 下，场景本身不再直接摆放登录 UI。
    /// </summary>
    public class LoginSceneBootstrap : MonoBehaviour
    {
        private const string LoginPrefabPath = "UI/Panel_Login";

        protected virtual void Awake()
        {
            var prefab = Resources.Load<GameObject>(LoginPrefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[Login] 未找到登录界面预制件：Resources/{LoginPrefabPath}");
                return;
            }

            var instance = Instantiate(prefab, transform, false);
            instance.name = prefab.name;
            instance.transform.localScale = Vector3.one;

            var rect = instance.transform as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }
        }

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
        }

        protected virtual void Update()
        {
        }

        protected virtual void OnDisable()
        {
        }

        protected virtual void OnDestroy()
        {
        }
    }
}
