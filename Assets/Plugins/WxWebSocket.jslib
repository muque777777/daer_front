mergeInto(LibraryManager.library, {
    WXWS_Connect: function (urlPtr) {
        var url = UTF8ToString(urlPtr);
        if (!url) return;

        if (typeof wx === 'undefined' || !wx.connectSocket) {
            SendMessage('WxWsBridge', 'OnWsError', '当前环境不支持 wx.connectSocket');
            return;
        }

        // 旧连接先断开，避免残留回调影响新连接。
        var previous = Module.__wxwsSocket;
        if (previous) {
            try { previous.close({}); } catch (e) { }
            Module.__wxwsSocket = null;
        }

        try {
            var socket = wx.connectSocket({ url: url });
            Module.__wxwsSocket = socket;

            socket.onOpen(function () {
                if (Module.__wxwsSocket !== socket) return;
                SendMessage('WxWsBridge', 'OnWsOpen', '');
            });

            socket.onMessage(function (res) {
                if (Module.__wxwsSocket !== socket) return;
                var text = (res && typeof res.data === 'string') ? res.data : '';
                if (!text) return;
                SendMessage('WxWsBridge', 'OnWsMessage', text);
            });

            socket.onError(function (err) {
                if (Module.__wxwsSocket !== socket) return;
                SendMessage('WxWsBridge', 'OnWsError', (err && err.errMsg) ? String(err.errMsg) : 'WebSocket 错误');
            });

            socket.onClose(function (res) {
                if (Module.__wxwsSocket !== socket) return;
                Module.__wxwsSocket = null;
                SendMessage('WxWsBridge', 'OnWsClosed', (res && res.code !== undefined) ? String(res.code) : '');
            });
        } catch (e) {
            SendMessage('WxWsBridge', 'OnWsError', String(e));
        }
    },

    WXWS_Send: function (messagePtr) {
        var text = UTF8ToString(messagePtr);
        var socket = Module.__wxwsSocket;
        if (!text || !socket) return;

        try {
            socket.send({ data: text });
        } catch (e) {
            SendMessage('WxWsBridge', 'OnWsError', String(e));
        }
    },

    WXWS_Close: function () {
        var socket = Module.__wxwsSocket;
        if (!socket) return;

        Module.__wxwsSocket = null;
        try { socket.close({}); } catch (e) { }
    }
});
