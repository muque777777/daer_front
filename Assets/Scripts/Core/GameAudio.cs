using UnityEngine;

namespace ChangPai.Core
{
    /// <summary>
    /// 全局音效/背景音乐：开关状态保存在 PlayerPrefs，音频放在 Resources/Audio 下，
    /// 由 GameAudioHost 用 AudioSource 播放（编辑器与微信小游戏通用）。
    /// </summary>
    public static class GameAudio
    {
        private const string SoundPrefKey = "audio.sound.on";
        private const string MusicPrefKey = "audio.music.on";
        private const string MusicClip = "Audio/bgm";

        // 牌局动作音效。
        private const string ShuffleClip = "Audio/shuffle";
        private const string DealClip = "Audio/deal";
        private const string DrawClip = "Audio/draw";
        private const string DiscardClip = "Audio/discard";
        private const string PengClip = "Audio/peng";
        private const string ChiClip = "Audio/chi";
        private const string GangClip = "Audio/gang";
        private const string HuClip = "Audio/hu";
        private const string ZimoClip = "Audio/zimo";
        private const string PassClip = "Audio/pass";
        private const string TurnClip = "Audio/turn";
        private const string TickClip = "Audio/tick";

        // 界面/结算音效。
        private const string ClickClip = "Audio/click";
        private const string ErrorClip = "Audio/error";
        private const string CoinClip = "Audio/coin";
        private const string WinClip = "Audio/win";
        private const string LoseClip = "Audio/lose";

        /// <summary>洗牌后延迟发牌的时间，避免两个音效完全重叠。</summary>
        private const float DealDelay = 0.6f;

        private static bool s_initialized;

        /// <summary>音效开关。</summary>
        public static bool SoundOn { get; private set; } = true;

        /// <summary>音乐开关。</summary>
        public static bool MusicOn { get; private set; } = true;

        /// <summary>读取本地开关并尝试播放背景音乐；AppBootstrap 启动时调用一次。</summary>
        public static void Init()
        {
            if (s_initialized) return;
            s_initialized = true;

            SoundOn = PlayerPrefs.GetInt(SoundPrefKey, 1) != 0;
            MusicOn = PlayerPrefs.GetInt(MusicPrefKey, 1) != 0;
            if (MusicOn) PlayMusic();

            // 给场景内所有按钮补上统一点击音效（含之后动态生成的面板按钮）。
            GameAudioHost.Instance.BindClickSounds();
        }

        public static void SetSoundOn(bool on)
        {
            SoundOn = on;
            PlayerPrefs.SetInt(SoundPrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetMusicOn(bool on)
        {
            MusicOn = on;
            PlayerPrefs.SetInt(MusicPrefKey, on ? 1 : 0);
            PlayerPrefs.Save();

            if (on) PlayMusic();
            else PauseMusic();
        }

        /// <summary>开局洗牌 + 发牌音效（每局开始时播放一次）。</summary>
        public static void PlayShuffleAndDeal()
        {
            if (!SoundOn) return;
            GameAudioHost.Instance.PlaySfx(ShuffleClip);
            GameAudioHost.Instance.PlaySfxDelayed(DealClip, DealDelay);
        }

        /// <summary>发牌音效。</summary>
        public static void PlayDeal()
        {
            PlaySfx(DealClip);
        }

        /// <summary>摸牌音效。</summary>
        public static void PlayDraw()
        {
            PlaySfx(DrawClip);
        }

        /// <summary>出牌音效。</summary>
        public static void PlayDiscard()
        {
            PlaySfx(DiscardClip);
        }

        /// <summary>碰牌音效。</summary>
        public static void PlayPeng()
        {
            PlaySfx(PengClip);
        }

        /// <summary>吃牌音效。</summary>
        public static void PlayChi()
        {
            PlaySfx(ChiClip);
        }

        /// <summary>杠牌音效（招/垅）。</summary>
        public static void PlayGang()
        {
            PlaySfx(GangClip);
        }

        /// <summary>胡牌音效。</summary>
        public static void PlayHu()
        {
            PlaySfx(HuClip);
        }

        /// <summary>自摸音效。</summary>
        public static void PlayZimo()
        {
            PlaySfx(ZimoClip);
        }

        /// <summary>「过」音效。</summary>
        public static void PlayPass()
        {
            PlaySfx(PassClip);
        }

        /// <summary>轮到自己时音效。</summary>
        public static void PlayTurn()
        {
            PlaySfx(TurnClip);
        }

        /// <summary>倒计时读秒音效。</summary>
        public static void PlayTick()
        {
            PlaySfx(TickClip);
        }

        /// <summary>按钮点击音效。</summary>
        public static void PlayClick()
        {
            PlaySfx(ClickClip);
        }

        /// <summary>无效操作音效。</summary>
        public static void PlayError()
        {
            PlaySfx(ErrorClip);
        }

        /// <summary>金币到账音效。</summary>
        public static void PlayCoin()
        {
            PlaySfx(CoinClip);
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
            GameAudioHost.Instance.PauseMusic();
        }
    }
}
