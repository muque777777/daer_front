using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Core
{
    /// <summary>
    /// 全局音频宿主：从 Resources/Audio 加载 AudioClip，用 AudioSource 统一播放，
    /// 编辑器与小游戏（微信）走同一条路径，避免 StreamingAssets 在分包时丢失。
    /// </summary>
    internal sealed class GameAudioHost : MonoBehaviour
    {
        private static GameAudioHost s_instance;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private AudioSource _sfxSource;
        private AudioSource _musicSource;
        private bool _musicPausedByPause;
        private bool _bindingClickSounds;

        internal static bool Exists => s_instance != null;

        internal static GameAudioHost Instance
        {
            get
            {
                if (s_instance == null)
                {
                    var go = new GameObject("GameAudioHost");
                    DontDestroyOnLoad(go);
                    s_instance = go.AddComponent<GameAudioHost>();
                }
                return s_instance;
            }
        }

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;

            _musicSource = gameObject.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.loop = true;
        }

        internal void PlaySfx(string resourcePath)
        {
            var clip = Load(resourcePath);
            if (clip != null) _sfxSource.PlayOneShot(clip, GameAudio.SoundVolume);
        }

        /// <summary>延迟播放一次性音效，用于洗牌→发牌、胡牌→结算等需要错开的场景。</summary>
        internal void PlaySfxDelayed(string resourcePath, float delay)
        {
            if (string.IsNullOrEmpty(resourcePath)) return;
            StartCoroutine(PlaySfxDelayedRoutine(resourcePath, delay));
        }

        private IEnumerator PlaySfxDelayedRoutine(string resourcePath, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (GameAudio.SoundOn) PlaySfx(resourcePath);
        }

        /// <summary>周期性给场景内新出现的按钮挂上点击音效。</summary>
        internal void BindClickSounds()
        {
            if (_bindingClickSounds) return;
            _bindingClickSounds = true;
            StartCoroutine(BindClickSoundsRoutine());
        }

        private IEnumerator BindClickSoundsRoutine()
        {
            var wait = new WaitForSecondsRealtime(0.5f);
            while (true)
            {
                var buttons = FindObjectsOfType<Button>(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    var button = buttons[i];
                    // 全屏遮罩关闭（Transition.None）不需要点击音效。
                    if (button == null || button.transition == Selectable.Transition.None) continue;
                    if (button.GetComponent<ButtonClickAudio>() != null) continue;
                    button.gameObject.AddComponent<ButtonClickAudio>();
                }
                yield return wait;
            }
        }

        internal void PlayMusic(string resourcePath)
        {
            var clip = Load(resourcePath);
            if (clip == null) return;

            if (_musicSource.clip != clip) _musicSource.clip = clip;
            _musicSource.volume = GameAudio.MusicVolume;
            if (!_musicSource.isPlaying) _musicSource.Play();
        }

        internal void SetMusicVolume(float volume)
        {
            if (_musicSource != null) _musicSource.volume = Mathf.Clamp01(volume);
        }

        internal void PauseMusic()
        {
            if (_musicSource != null) _musicSource.Pause();
        }

        private AudioClip Load(string resourcePath)
        {
            if (_clips.TryGetValue(resourcePath, out var cached)) return cached;
            var clip = Resources.Load<AudioClip>(resourcePath);
            if (clip == null)
            {
                Debug.LogWarning("[Audio] 未找到音频资源: Resources/" + resourcePath);
                return null;
            }

            _clips[resourcePath] = clip;
            return clip;
        }

        /// <summary>音频时长（秒）；资源缺失时返回 0。</summary>
        internal float ClipSeconds(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return 0f;
            var clip = Load(resourcePath);
            return clip != null ? clip.length : 0f;
        }

        /// <summary>切后台时暂停音乐，回到前台再恢复（各平台通用）。</summary>
        private void OnApplicationPause(bool paused)
        {
            if (_musicSource == null || _musicSource.clip == null) return;

            if (paused && _musicSource.isPlaying)
            {
                _musicSource.Pause();
                _musicPausedByPause = true;
            }
            else if (!paused && _musicPausedByPause && GameAudio.MusicOn)
            {
                _musicSource.UnPause();
                _musicPausedByPause = false;
            }
        }
    }
}
