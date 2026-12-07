mergeInto(LibraryManager.library, {
    WXAUDIO_Play: function (pathPtr) {
        if (typeof wx === 'undefined' || !wx.createInnerAudioContext) {
            return;
        }

        var path = UTF8ToString(pathPtr);
        try {
            if (!Module.__wxVoiceAudio) {
                Module.__wxVoiceAudio = wx.createInnerAudioContext();
            }
            var audio = Module.__wxVoiceAudio;
            audio.stop();
            audio.src = path;
            audio.play();
        } catch (e) {
            console.warn('[Voice] 播放失败', path, e);
        }
    }
});
