using System;
using UnityEngine;
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace ChangPai.Core
{
    /// <summary>一段录音：临时文件路径、时长与大小，后端上传接口接入后直接使用。</summary>
    public sealed class VoiceClip
    {
        public string FilePath = string.Empty;
        public int DurationMs;
        public int SizeBytes;
    }

    /// <summary>
    /// 按住说话录音封装：微信小游戏使用 RecorderManager 录音；
    /// 编辑器/PC 没有录音环境，调用方按 <see cref="IsSupported"/> 提示。
    /// </summary>
    public static class VoiceRecorder
    {
        public const int MinDurationMs = 1000;
        public const int MaxDurationMs = 60000;

        public static bool IsSupported
        {
            get
            {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public static bool IsRecording { get; private set; }

        public static float ElapsedSeconds =>
            IsRecording ? Time.unscaledTime - _startedAt : 0f;

        private static float _startedAt;
        private static bool _starting;
        private static bool _startCancelled;
        private static bool _authorizedThisSession;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        private static WXRecorderManager _manager;
        private static Action<VoiceClip> _pendingDone;
        private static Action<string> _pendingError;
#endif

        /// <summary>请求录音权限并开始录音；onStarted 在真正开始后回调，onDone 在录音结束时回调。</summary>
        public static void Start(Action onStarted, Action<VoiceClip> onDone, Action<string> onError)
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            if (IsRecording || _starting) return;

            _starting = true;
            _startCancelled = false;
            EnsureManager();

            // 本次会话已授权过：直接在用户按下的手势里开始录音，避免再走授权回调。
            if (_authorizedThisSession)
            {
                _starting = false;
                Begin(onStarted, onDone, onError);
                return;
            }

            WX.GetSetting(new GetSettingOption
            {
                success = result =>
                {
                    if (_startCancelled) return;

                    bool granted = result != null
                        && result.authSetting != null
                        && result.authSetting.TryGetValue("scope.record", out bool value)
                        && value;

                    if (granted)
                    {
                        _authorizedThisSession = true;
                        Begin(onStarted, onDone, onError);
                    }
                    else Authorize(onStarted, onDone, onError);
                },
                fail = _ =>
                {
                    if (!_startCancelled) Authorize(onStarted, onDone, onError);
                },
            });
#else
            onError?.Invoke("请在微信小游戏中体验语音");
#endif
        }

        /// <summary>结束录音，录音结果或错误通过 Start 时传入的回调返回。</summary>
        public static void Stop()
        {
#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            if (!IsRecording) return;

            try
            {
                _manager.Stop();
            }
            catch (Exception e)
            {
                var error = _pendingError;
                ClearPending();
                IsRecording = false;
                Debug.LogWarning("[Voice] 停止录音失败: " + e.Message);
                error?.Invoke("录音结束失败，请重试");
            }
#endif
        }

        /// <summary>放弃本次录音（上滑取消或离开界面时调用）。</summary>
        public static void Cancel()
        {
            _startCancelled = true;
            _starting = false;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            ClearPending();
            if (IsRecording)
            {
                try { _manager.Stop(); }
                catch (Exception e) { Debug.LogWarning("[Voice] 取消录音失败: " + e.Message); }
            }
#endif
            IsRecording = false;
        }

        /// <summary>读取录音临时文件的二进制内容，供 HTTP 上传；失败返回 null。</summary>
        public static byte[] ReadClipBytes(VoiceClip clip)
        {
            if (clip == null || string.IsNullOrEmpty(clip.FilePath)) return null;

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
            try
            {
                // 小游戏录音文件只能通过文件系统读取；同步接口返回 base64 字符串。
                string base64 = WX.GetFileSystemManager().ReadFileSync(clip.FilePath, "base64", null, null);
                if (string.IsNullOrEmpty(base64)) return null;
                return Convert.FromBase64String(base64);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] 读取录音文件失败: " + e.Message);
                return null;
            }
#else
            return null;
#endif
        }

#if (UNITY_WEBGL || WEIXINMINIGAME) && !UNITY_EDITOR
        private static void EnsureManager()
        {
            if (_manager != null) return;

            _manager = WX.GetRecorderManager();
            _manager.OnStop(HandleStop);
            _manager.OnError(() => HandleError("录音失败，请重试"));
        }

        private static void Authorize(Action onStarted, Action<VoiceClip> onDone, Action<string> onError)
        {
            if (_startCancelled) return;

            try
            {
                WX.Authorize(new AuthorizeOption
                {
                    scope = "scope.record",
                    success = _ =>
                    {
                        // 微信在授权成功回调里立即 start 录音会失败（要重启小程序才恢复），
                        // 这里只确认授权结果，让用户再按一次，走已验证可用的直接开始路径。
                        _starting = false;
                        _authorizedThisSession = true;
                        Debug.Log("[Voice] 麦克风授权成功，请再次按住语音按钮录音");
                        Fail("麦克风已授权，请再次按住「语音」说话", onError);
                    },
                    fail = result =>
                    {
                        if (result != null) Debug.LogWarning("[Voice] 麦克风授权失败: " + result.errMsg);
                        Fail("需要麦克风权限，请在右上角设置中开启", onError);
                    },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] 请求录音权限失败: " + e.Message);
                Fail("需要麦克风权限，请在右上角设置中开启", onError);
            }
        }

        private static void Begin(Action onStarted, Action<VoiceClip> onDone, Action<string> onError)
        {
            _starting = false;
            if (_startCancelled) return;

            _pendingDone = onDone;
            _pendingError = onError;
            try
            {
                _startedAt = Time.unscaledTime;
                _manager.Start(new RecorderManagerStartOption
                {
                    format = "mp3",
                    sampleRate = 16000,
                    numberOfChannels = 1,
                    encodeBitRate = 48000,
                    duration = MaxDurationMs,
                });
                IsRecording = true;
                onStarted?.Invoke();
            }
            catch (Exception e)
            {
                IsRecording = false;
                ClearPending();
                Debug.LogWarning("[Voice] 开始录音失败: " + e.Message);
                Fail("录音启动失败，请重试", onError);
            }
        }

        private static void HandleStop(OnStopCallbackResult result)
        {
            IsRecording = false;

            var done = _pendingDone;
            var error = _pendingError;
            ClearPending();

            if (result == null || string.IsNullOrEmpty(result.tempFilePath))
            {
                error?.Invoke("录音失败，请重试");
                return;
            }

            int duration = Mathf.RoundToInt((float)result.duration);
            if (duration < MinDurationMs)
            {
                error?.Invoke("说话时间太短");
                return;
            }

            done?.Invoke(new VoiceClip
            {
                FilePath = result.tempFilePath,
                DurationMs = duration,
                SizeBytes = Mathf.RoundToInt((float)result.fileSize),
            });
        }

        private static void HandleError(string message)
        {
            IsRecording = false;
            _starting = false;
            var error = _pendingError;
            ClearPending();
            error?.Invoke(message);
        }

        private static void Fail(string message, Action<string> onError)
        {
            _starting = false;
            if (_startCancelled) return;
            onError?.Invoke(message);
        }

        private static void ClearPending()
        {
            _pendingDone = null;
            _pendingError = null;
        }
#endif
    }
}
