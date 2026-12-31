using UnityEngine;

namespace ChangPai.Core
{
    /// <summary>
    /// 全局音效/背景音乐：音量、语音性别保存在 PlayerPrefs，音频放在 Resources/Audio 下，
    /// 由 GameAudioHost 用 AudioSource 播放（编辑器与微信小游戏通用）。
    /// 素材命名规则：_M 男声、_W 女声，按设置里的性别切换。
    /// </summary>
    public static class GameAudio
    {
        private const string SoundPrefKey = "audio.sound.on";
        private const string MusicPrefKey = "audio.music.on";
        private const string SoundVolumePrefKey = "audio.sound.volume";
        private const string MusicVolumePrefKey = "audio.music.volume";
        private const string VoiceGenderPrefKey = "audio.voice.gender";

        /// <summary>语音性别后缀：0 男声 _M，1 女声 _W。</summary>
        private static string Voice => VoiceGender == 1 ? "_W" : "_M";

        /// <summary>音效目录前缀。</summary>
        private const string Effect = "Audio/effect/";

        // 背景音乐。
        private const string MusicClip = "Audio/music/Audio_Game_Back";

        // 牌局音效与语音。
        private const string GameBeginClip = Effect + "Audio_GameBegin";
        private const string GameOverClip = Effect + "Audio_GameOver";
        private const string DealClip = Effect + "Audio_SendHandCard";
        private const string DiscardClip = Effect + "Audio_OutCard";
        /// <summary>报牌语音前缀：1~10 小一~小十，11~20 大一~大十。</summary>
        private const string CardVoicePrefix = Effect + "Audio_Card_Single_";
        private const string PengClipPrefix = Effect + "Audio_Peng";
        private const string ChiClipPrefix = Effect + "Audio_Eat";
        private const string ZhaoClipPrefix = Effect + "Audio_Pao";
        private const string LongClipPrefix = Effect + "Audio_Ti";
        private const string HuClipPrefix = Effect + "Audio_Hu";
        private const string BaoClipPrefix = Effect + "Audio_bao";
        private const string BaoFxClip = Effect + "Bomb";
        private const string HuangZhuangClip = Effect + "Audio_HuangZhuang";
        private const string PassClipPrefix = Effect + "Audio_Pass";

        // 界面/结算音效。
        private const string ClickClip = Effect + "Audio_Button";
        private const string WinClip = Effect + "Audio_You_Win";
        private const string LoseClip = Effect + "Audio_You_Lose";

        /// <summary>开局播报后延迟发包音效的时间，避免两个音效完全重叠。</summary>
        private const float DealDelay = 0.7f;

        private static bool s_initialized;

        /// <summary>音效音量（0~1），0 视为关闭。</summary>
        public static float SoundVolume { get; private set; } = 1f;

        /// <summary>音乐音量（0~1），0 视为关闭。</summary>
        public static float MusicVolume { get; private set; } = 1f;

        /// <summary>语音性别：0 男声，1 女声。</summary>
        public static int VoiceGender { get; private set; }

        /// <summary>音效开关（兼容旧逻辑，按音量是否大于 0 判断）。</summary>
        public static bool SoundOn => SoundVolume > 0.001f;

        /// <summary>音乐开关（兼容旧逻辑，按音量是否大于 0 判断）。</summary>
        public static bool MusicOn => MusicVolume > 0.001f;

        /// <summary>读取本地设置并尝试播放背景音乐；AppBootstrap 启动时调用一次。</summary>
        public static void Init()
        {
            if (s_initialized) return;
            s_initialized = true;

            float defaultSound = PlayerPrefs.GetInt(SoundPrefKey, 1) != 0 ? 1f : 0f;
            float defaultMusic = PlayerPrefs.GetInt(MusicPrefKey, 1) != 0 ? 1f : 0f;
            SoundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SoundVolumePrefKey, defaultSound));
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumePrefKey, defaultMusic));
            VoiceGender = Mathf.Clamp(PlayerPrefs.GetInt(VoiceGenderPrefKey, 0), 0, 1);
            if (MusicOn) PlayMusic();

            // 给场景内所有按钮补上统一点击音效（含之后动态生成的面板按钮）。
            GameAudioHost.Instance.BindClickSounds();
        }

        public static void SetSoundOn(bool on)
        {
            SetSoundVolume(on ? 1f : 0f);
        }

        public static void SetMusicOn(bool on)
        {
            SetMusicVolume(on ? 1f : 0f);
        }

        /// <summary>设置音效音量（0~1），即时生效并保存。</summary>
        public static void SetSoundVolume(float volume)
        {
            SoundVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(SoundVolumePrefKey, SoundVolume);
            PlayerPrefs.SetInt(SoundPrefKey, SoundOn ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>设置音乐音量（0~1），即时生效并保存。</summary>
        public static void SetMusicVolume(float volume)
        {
            MusicVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MusicVolumePrefKey, MusicVolume);
            PlayerPrefs.SetInt(MusicPrefKey, MusicOn ? 1 : 0);
            PlayerPrefs.Save();

            if (MusicOn)
            {
                if (GameAudioHost.Exists) GameAudioHost.Instance.SetMusicVolume(MusicVolume);
                PlayMusic();
            }
            else
            {
                PauseMusic();
            }
        }

        /// <summary>设置语音性别：0 男声，1 女声。</summary>
        public static void SetVoiceGender(int gender)
        {
            VoiceGender = Mathf.Clamp(gender, 0, 1);
            PlayerPrefs.SetInt(VoiceGenderPrefKey, VoiceGender);
            PlayerPrefs.Save();
        }

        /// <summary>开局：先播「开始」语音，随后发牌音效（每局开始时播放一次）。</summary>
        public static void PlayShuffleAndDeal()
        {
            PlaySfx(GameBeginClip);
            PlaySfx(DealClip, DealDelay);
        }

        /// <summary>发牌音效。</summary>
        public static void PlayDeal()
        {
            PlaySfx(DealClip);
        }

        /// <summary>摸牌音效（不再复用出牌的 Audio_OutCard）。</summary>
        public static void PlayDraw()
        {
            PlaySfx(DealClip);
        }

        /// <summary>
        /// 出牌音效 + 报牌语音。
        /// cardVoice：1~10 为小一~小十，11~20 为大一~大十；0 表示不报牌。
        /// </summary>
        public static void PlayDiscard(int cardVoice = 0)
        {
            PlaySfx(DiscardClip);
            if (cardVoice > 0) PlaySfx(CardVoicePrefix + cardVoice + Voice, 0.2f);
        }

        /// <summary>报牌语音时长（秒），用于等语音播完再让「被碰/吃走」的快照生效；没有语音时为 0。</summary>
        public static float DiscardVoiceSeconds(int cardVoice)
        {
            if (cardVoice <= 0) return 0f;
            // 报牌语音延迟 0.2 秒起播，这里把延迟算进去。
            return 0.2f + GameAudioHost.Instance.ClipSeconds(CardVoicePrefix + cardVoice + Voice);
        }

        /// <summary>碰牌语音。</summary>
        public static void PlayPeng()
        {
            PlaySfx(PengClipPrefix + Voice);
        }

        /// <summary>吃牌语音。</summary>
        public static void PlayChi()
        {
            PlaySfx(ChiClipPrefix + Voice);
        }

        /// <summary>招/垅语音：concealed=true 是垅（暗四张），否则是招（明四张）。</summary>
        public static void PlayGang(bool concealed = false)
        {
            PlaySfx((concealed ? LongClipPrefix : ZhaoClipPrefix) + Voice);
        }

        /// <summary>胡牌语音。</summary>
        public static void PlayHu()
        {
            PlaySfx(HuClipPrefix + Voice);
        }

        /// <summary>自摸语音（暂无单独的「自摸」素材，沿用胡牌语音）。</summary>
        public static void PlayZimo()
        {
            PlaySfx(HuClipPrefix + Voice);
        }

        /// <summary>爆牌：人声「爆」+ 爆炸音效。</summary>
        public static void PlayBao(float delay = 0f)
        {
            PlaySfx(BaoClipPrefix + Voice, delay);
            PlaySfx(BaoFxClip, delay + 0.35f);
        }

        /// <summary>黄庄语音。</summary>
        public static void PlayHuangZhuang()
        {
            PlaySfx(HuangZhuangClip);
        }

        /// <summary>整场结束音效。</summary>
        public static void PlayGameOver(float delay = 0f)
        {
            PlaySfx(GameOverClip, delay);
        }

        /// <summary>「过」语音。</summary>
        public static void PlayPass()
        {
            PlaySfx(PassClipPrefix + Voice);
        }

        /// <summary>轮到自己时提示音（暂无专用素材，用界面音效代替）。</summary>
        public static void PlayTurn()
        {
            PlaySfx(ClickClip);
        }

        /// <summary>倒计时读秒音效（暂无专用素材，用界面音效代替）。</summary>
        public static void PlayTick()
        {
            PlaySfx(ClickClip);
        }

        /// <summary>按钮点击音效。</summary>
        public static void PlayClick()
        {
            PlaySfx(ClickClip);
        }

        /// <summary>无效操作音效（暂无专用素材，用界面音效代替）。</summary>
        public static void PlayError()
        {
            PlaySfx(ClickClip);
        }

        /// <summary>金币到账音效（暂无专用素材，用界面音效代替）。</summary>
        public static void PlayCoin()
        {
            PlaySfx(ClickClip);
        }

        /// <summary>胜利结算音效（delay 用于避开胡牌音效）。</summary>
        public static void PlayWin(float delay = 0f)
        {
            PlaySfx(WinClip, delay);
        }

        /// <summary>失败结算音效（delay 用于避开胡牌音效）。</summary>
        public static void PlayLose(float delay = 0f)
        {
            PlaySfx(LoseClip, delay);
        }

        /// <summary>播放一次性音效（Resources/Audio 下的资源名）；音效关闭时直接忽略。</summary>
        public static void PlaySfx(string resourcePath)
        {
            PlaySfx(resourcePath, 0f);
        }

        private static void PlaySfx(string resourcePath, float delay)
        {
            if (!SoundOn || string.IsNullOrEmpty(resourcePath)) return;
            if (delay > 0f) GameAudioHost.Instance.PlaySfxDelayed(resourcePath, delay);
            else GameAudioHost.Instance.PlaySfx(resourcePath);
        }

        /// <summary>循环播放背景音乐；音乐关闭时直接忽略。</summary>
        public static void PlayMusic()
        {
            if (!MusicOn) return;
            GameAudioHost.Instance.PlayMusic(MusicClip);
        }

        public static void PauseMusic()
        {
            if (GameAudioHost.Exists) GameAudioHost.Instance.PauseMusic();
        }
    }
}
