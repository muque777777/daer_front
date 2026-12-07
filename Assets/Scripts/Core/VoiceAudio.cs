using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ChangPai.Core
{
    /// <summary>快捷语音播放：小游戏环境直接使用 wx.createInnerAudioContext 播放打包的 m4a。</summary>
    public static class VoiceAudio
    {
        public const int VoiceCount = 8;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void WXAUDIO_Play(string path);
#endif

        public static void Play(int voiceId)
        {
            if (voiceId < 1 || voiceId > VoiceCount) return;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                WXAUDIO_Play($"StreamingAssets/audio/voice-{voiceId}.m4a");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] 播放语音失败: " + e.Message);
            }
#else
            Debug.Log($"[Voice] 编辑器/PC 环境不播放语音音频 voiceId={voiceId}");
#endif
        }
    }
}
