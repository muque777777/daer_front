mergeInto(LibraryManager.library, {
    // 注意：这里不要抽 $ 前缀的辅助函数——Unity 的 jslib 依赖分析不会自动打包，
    // 会导致运行时 "__wxXxx is not defined"。需要的转换逻辑直接内联。
    // 另外微信小游戏环境没有 btoa/atob，base64 必须手写。
    WXWS_Connect: function (urlPtr, protocolsPtr) {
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

        var protocols = [];
        try {
            var raw = protocolsPtr ? UTF8ToString(protocolsPtr) : '';
            if (raw) {
                var parsed = JSON.parse(raw);
                if (Array.isArray(parsed)) protocols = parsed;
            }
        } catch (e) {
            protocols = [];
        }

        try {
            var options = { url: url };
            if (protocols.length > 0) options.protocols = protocols;
            var socket = wx.connectSocket(options);
            Module.__wxwsSocket = socket;

            socket.onOpen(function () {
                if (Module.__wxwsSocket !== socket) return;
                SendMessage('WxWsBridge', 'OnWsOpen', '');
            });

            socket.onMessage(function (res) {
                if (Module.__wxwsSocket !== socket) return;
                var data = res ? res.data : null;
                if (typeof data === 'string') {
                    if (data) SendMessage('WxWsBridge', 'OnWsMessage', data);
                    return;
                }
                if (!data) return;

                var buffer = Object.prototype.toString.call(data) === '[object ArrayBuffer]'
                    ? data
                    : data.buffer;
                if (!buffer) return;

                // ArrayBuffer -> base64（手写，微信环境无 btoa）。
                var bytes = new Uint8Array(buffer);
                var chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
                var out = '';
                var length = bytes.length;
                for (var i = 0; i < length; i += 3) {
                    var b0 = bytes[i];
                    var b1 = i + 1 < length ? bytes[i + 1] : 0;
                    var b2 = i + 2 < length ? bytes[i + 2] : 0;
                    out += chars.charAt(b0 >> 2);
                    out += chars.charAt(((b0 & 3) << 4) | (b1 >> 4));
                    out += i + 1 < length ? chars.charAt(((b1 & 15) << 2) | (b2 >> 6)) : '=';
                    out += i + 2 < length ? chars.charAt(b2 & 63) : '=';
                }
                SendMessage('WxWsBridge', 'OnWsMessageBinary', out);
            });

            socket.onError(function (err) {
                if (Module.__wxwsSocket !== socket) return;
                var msg = (err && err.errMsg) ? String(err.errMsg) : 'WebSocket 错误';
                if (err && err.errCode !== undefined) msg += ' (errno ' + err.errCode + ')';
                SendMessage('WxWsBridge', 'OnWsError', msg);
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
        if (!text) return;
        if (!socket) {
            SendMessage('WxWsBridge', 'OnWsError', 'socket 不可用（连接可能已被静默关闭）');
            return;
        }

        try {
            socket.send({
                data: text,
                fail: function (err) {
                    var msg = (err && err.errMsg) ? String(err.errMsg) : '发送失败';
                    SendMessage('WxWsBridge', 'OnWsError', msg);
                }
            });
        } catch (e) {
            SendMessage('WxWsBridge', 'OnWsError', String(e));
        }
    },

    WXWS_SendBinary: function (base64Ptr) {
        var base64 = UTF8ToString(base64Ptr);
        var socket = Module.__wxwsSocket;
        if (!base64) return;
        if (!socket) {
            SendMessage('WxWsBridge', 'OnWsError', 'socket 不可用（连接可能已被静默关闭）');
            return;
        }

        try {
            // base64 -> ArrayBuffer（手写，微信环境无 atob/atob 不可靠）；二进制帧必须发 ArrayBuffer。
            var chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
            var lookup = Module.__wxB64Lookup;
            if (!lookup) {
                lookup = {};
                for (var k = 0; k < chars.length; k += 1) lookup[chars.charAt(k)] = k;
                Module.__wxB64Lookup = lookup;
            }

            var clean = base64.replace(/[^A-Za-z0-9+/]/g, '');
            var bytes = new Uint8Array(Math.ceil(clean.length * 3 / 4));
            var p = 0;
            for (var i = 0; i < clean.length; i += 4) {
                var c0 = lookup[clean.charAt(i)] || 0;
                var c1 = lookup[clean.charAt(i + 1)] || 0;
                var c2 = lookup[clean.charAt(i + 2)];
                var c3 = lookup[clean.charAt(i + 3)];
                bytes[p] = (c0 << 2) | (c1 >> 4);
                p += 1;
                if (c2 !== undefined) {
                    bytes[p] = ((c1 & 15) << 4) | (c2 >> 2);
                    p += 1;
                }
                if (c3 !== undefined) {
                    bytes[p] = ((c2 & 3) << 6) | c3;
                    p += 1;
                }
            }

            socket.send({
                data: bytes.buffer.slice(0, p),
                fail: function (err) {
                    var msg = (err && err.errMsg) ? String(err.errMsg) : '发送失败';
                    SendMessage('WxWsBridge', 'OnWsError', msg);
                }
            });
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
