mergeInto(LibraryManager.library, {
    // path 可以是单个地址，也可以是多个候选地址用 '|' 分隔；
    // 前一个地址播放失败（域名/端口/协议不通）时自动换下一个。
    WXAUDIO_Play: function (pathPtr) {
        if (typeof wx === 'undefined' || !wx.createInnerAudioContext) {
            console.warn('[Voice] 当前环境没有 wx.createInnerAudioContext，无法播放音频');
            return;
        }

        var raw = UTF8ToString(pathPtr);
        if (!raw) return;

        var candidates = raw.split('|').filter(function (u) { return !!u; });
        if (candidates.length === 0) return;

        try {
            var player = Module.__wxVoiceAudio;
            if (!player) {
                player = wx.createInnerAudioContext();
                // 微信语音在手机静音时也要能播放。
                player.obeyMuteSwitch = false;
                player.volume = 1;
                player.onError(function (res) {
                    var next = (Module.__wxVoiceIndex || 0) + 1;
                    var list = Module.__wxVoiceCandidates || [];
                    if (next < list.length) {
                        Module.__wxVoiceIndex = next;
                        console.warn('[Voice] 播放失败，改用备用地址', player.src,
                            res && res.errMsg, res && res.errCode, '->', list[next]);
                        player.src = list[next];
                        player.play();
                        return;
                    }
                    console.warn('[Voice] 播放失败', player.src,
                        res && res.errMsg, res && res.errCode);
                });
                player.onPlay(function () {
                    console.log('[Voice] 开始播放', player.src);
                });
                player.onEnded(function () {
                    console.log('[Voice] 播放结束');
                });
                Module.__wxVoiceAudio = player;
            }

            Module.__wxVoiceCandidates = candidates;
            Module.__wxVoiceIndex = 0;

            player.stop();
            player.src = candidates[0];
            player.play();
            console.log('[Voice] 请求播放', candidates[0], candidates.length > 1 ? '(共 ' + candidates.length + ' 个候选地址)' : '');
        } catch (e) {
            console.warn('[Voice] 播放异常', raw, e);
        }
    }
});
