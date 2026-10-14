mergeInto(LibraryManager.library, {
  $MiniGameKitWechatNetworkRoot: function () {
    if (typeof GameGlobal !== 'undefined') {
      return GameGlobal;
    }
    if (typeof globalThis !== 'undefined') {
      return globalThis;
    }
    return {};
  },

  $MiniGameKitWechatNetworkState__deps: ['$MiniGameKitWechatNetworkRoot'],
  $MiniGameKitWechatNetworkState: function () {
    var root = MiniGameKitWechatNetworkRoot();
    if (!root.__dungBeetleWechatNetwork) {
      root.__dungBeetleWechatNetwork = {
        loginSeq: 1,
        loginResults: [],
        httpSeq: 1,
        httpResults: []
      };
    }
    return root.__dungBeetleWechatNetwork;
  },

  $MiniGameKitWechatNetworkHasWx__deps: ['$MiniGameKitWechatNetworkState'],
  $MiniGameKitWechatNetworkHasWx: function () {
    MiniGameKitWechatNetworkState();
    return typeof wx !== 'undefined';
  },

  MiniGameKitWechatLogin__deps: [
    '$MiniGameKitWechatNetworkHasWx',
    '$MiniGameKitWechatNetworkState'
  ],
  MiniGameKitWechatLogin: function () {
    if (!MiniGameKitWechatNetworkHasWx() || !wx.login) {
      return 0;
    }

    var net = MiniGameKitWechatNetworkState();
    var requestId = net.loginSeq++;
    console.log('[MiniGameKitWechatNetwork] wx.login requestId=' + requestId);
    wx.login({
      success: function (res) {
        var code = res && res.code ? res.code : '';
        console.log('[MiniGameKitWechatNetwork] wx.login success requestId=' + requestId + ' codeLen=' + code.length);
        net.loginResults.push(JSON.stringify({
          requestId: requestId,
          ok: code ? 1 : 0,
          code: code,
          err: code ? '' : 'wx_login_empty_code'
        }));
      },
      fail: function (res) {
        var err = res && res.errMsg ? res.errMsg : 'wx_login_failed';
        console.warn('[MiniGameKitWechatNetwork] wx.login fail requestId=' + requestId + ' ' + err);
        net.loginResults.push(JSON.stringify({
          requestId: requestId,
          ok: 0,
          code: '',
          err: err
        }));
      }
    });

    return requestId;
  },

  MiniGameKitWechatLoginPollResult__deps: ['$MiniGameKitWechatNetworkState'],
  MiniGameKitWechatLoginPollResult: function () {
    var net = MiniGameKitWechatNetworkState();
    if (!net.loginResults || net.loginResults.length === 0) {
      return null;
    }
    return stringToNewUTF8(net.loginResults.shift());
  },

  MiniGameKitWechatHttpPost__deps: [
    '$MiniGameKitWechatNetworkHasWx',
    '$MiniGameKitWechatNetworkState'
  ],
  MiniGameKitWechatHttpPost: function (urlPtr, jsonPtr) {
    if (!MiniGameKitWechatNetworkHasWx() || !wx.request) {
      return 0;
    }

    var net = MiniGameKitWechatNetworkState();
    var requestId = net.httpSeq++;
    var url = UTF8ToString(urlPtr);
    var json = UTF8ToString(jsonPtr);
    console.log('[MiniGameKitWechatNetwork] wx.request POST ' + url);
    var data = json;
    try {
      data = JSON.parse(json);
    } catch (e) {
    }

    wx.request({
      url: url,
      method: 'POST',
      data: data,
      header: {
        'content-type': 'application/json'
      },
      success: function (res) {
        console.log('[MiniGameKitWechatNetwork] wx.request success ' + url + ' status=' + (res.statusCode || 0));
        var body = '';
        if (typeof res.data === 'string') {
          body = res.data;
        } else if (res.data !== undefined && res.data !== null) {
          body = JSON.stringify(res.data);
        }

        net.httpResults.push(JSON.stringify({
          requestId: requestId,
          ok: 1,
          statusCode: res.statusCode || 0,
          body: body,
          err: ''
        }));
      },
      fail: function (res) {
        var err = res && res.errMsg ? res.errMsg : 'wx_request_failed';
        console.warn('[MiniGameKitWechatNetwork] wx.request fail ' + url + ' ' + err);
        net.httpResults.push(JSON.stringify({
          requestId: requestId,
          ok: 0,
          statusCode: 0,
          body: '',
          err: err
        }));
      }
    });

    return requestId;
  },

  MiniGameKitWechatHttpPollResult__deps: ['$MiniGameKitWechatNetworkState'],
  MiniGameKitWechatHttpPollResult: function () {
    var net = MiniGameKitWechatNetworkState();
    if (!net.httpResults || net.httpResults.length === 0) {
      return null;
    }
    return stringToNewUTF8(net.httpResults.shift());
  }
});
