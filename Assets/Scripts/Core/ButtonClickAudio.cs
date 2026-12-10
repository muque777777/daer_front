using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Core
{
    /// <summary>按钮点击音效挂件，由 GameAudioHost 统一挂到场景内的按钮上。</summary>
    internal sealed class ButtonClickAudio : MonoBehaviour
    {
        private Button _button;

        private void Awake()
        {
            _button = GetComponent<Button>();
            if (_button != null) _button.onClick.AddListener(GameAudio.PlayClick);
        }

        private void OnDestroy()
        {
            if (_button != null) _button.onClick.RemoveListener(GameAudio.PlayClick);
        }
    }
}
