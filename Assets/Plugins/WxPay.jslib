mergeInto(LibraryManager.library, {
    WXPAY_RequestPayment: function (timeStampPtr, nonceStrPtr, packagePtr, signTypePtr, paySignPtr) {
        var timeStamp = UTF8ToString(timeStampPtr);
        var nonceStr = UTF8ToString(nonceStrPtr);
        var packageValue = UTF8ToString(packagePtr);
        var signType = UTF8ToString(signTypePtr);
        var paySign = UTF8ToString(paySignPtr);

        if (typeof wx === 'undefined' || !wx.requestPayment) {
            SendMessage('WxPayBridge', 'OnPayResult', 'fail:当前环境不支持微信支付');
            return;
        }

        wx.requestPayment({
            timeStamp: timeStamp,
            nonceStr: nonceStr,
            package: packageValue,
            signType: signType,
            paySign: paySign,
            success: function () {
                SendMessage('WxPayBridge', 'OnPayResult', 'ok');
            },
            fail: function (res) {
                var message = (res && res.errMsg) ? String(res.errMsg) : '支付失败';
                SendMessage('WxPayBridge', 'OnPayResult', 'fail:' + message);
            }
        });
    }
});
