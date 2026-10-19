mergeInto(LibraryManager.library, {
  $MiniGameKitDouyinNetworkRoot: function () {
    if (typeof GameGlobal !== 'undefined') {
      return GameGlobal;
    }
    if (typeof globalThis !== 'undefined') {
      return globalThis;
    }
    return {};
  },

  $MiniGameKitDouyinNetworkState__deps: ['$MiniGameKitDouyinNetworkRoot'],
  $MiniGameKitDouyinNetworkState: function () {
    var root = MiniGameKitDouyinNetworkRoot();
    if (!root.__rotationDouyinNetwork) {
      root.__rotationDouyinNetwork = {
        loginSeq: 1,
        loginResults: [],
        httpSeq: 1,
        httpResults: []
      };
    }
    return root.__rotationDouyinNetwork;
  },

  $MiniGameKitDouyinNetworkHasTt__deps: ['$MiniGameKitDouyinNetworkState'],
  $MiniGameKitDouyinNetworkHasTt: function () {
    MiniGameKitDouyinNetworkState();
    return typeof tt !== 'undefined';
  },

  MiniGameKitDouyinLogin__deps: [
    '$MiniGameKitDouyinNetworkHasTt',
    '$MiniGameKitDouyinNetworkState'
  ],
  MiniGameKitDouyinLogin: function () {
    if (!MiniGameKitDouyinNetworkHasTt() || !tt.login) {
      return 0;
    }

    var net = MiniGameKitDouyinNetworkState();
    var requestId = net.loginSeq++;
    console.log('[MiniGameKitDouyinNetwork] tt.login requestId=' + requestId);
    tt.login({
      force: false,
      success: function (res) {
        var code = res && (res.code || res.anonymousCode) ? (res.code || res.anonymousCode) : '';
        console.log('[MiniGameKitDouyinNetwork] tt.login success requestId=' + requestId + ' codeLen=' + code.length);
        net.loginResults.push(JSON.stringify({
          requestId: requestId,
          ok: code ? 1 : 0,
          code: code,
          err: code ? '' : 'tt_login_empty_code'
        }));
      },
      fail: function (res) {
        var err = res && res.errMsg ? res.errMsg : 'tt_login_failed';
        console.warn('[MiniGameKitDouyinNetwork] tt.login fail requestId=' + requestId + ' ' + err);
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

  MiniGameKitDouyinLoginPollResult__deps: ['$MiniGameKitDouyinNetworkState'],
  MiniGameKitDouyinLoginPollResult: function () {
    var net = MiniGameKitDouyinNetworkState();
    if (!net.loginResults || net.loginResults.length === 0) {
      return null;
    }
    return stringToNewUTF8(net.loginResults.shift());
  },

  MiniGameKitDouyinHttpPost__deps: [
    '$MiniGameKitDouyinNetworkHasTt',
    '$MiniGameKitDouyinNetworkState'
  ],
  MiniGameKitDouyinHttpPost: function (urlPtr, jsonPtr) {
    if (!MiniGameKitDouyinNetworkHasTt() || !tt.request) {
      return 0;
    }

    var net = MiniGameKitDouyinNetworkState();
    var requestId = net.httpSeq++;
    var url = UTF8ToString(urlPtr);
    var json = UTF8ToString(jsonPtr);
    console.log('[MiniGameKitDouyinNetwork] tt.request POST ' + url);
    var data = json;
    try {
      data = JSON.parse(json);
    } catch (e) {
    }

    tt.request({
      url: url,
      method: 'POST',
      data: data,
      header: {
        'content-type': 'application/json'
      },
      success: function (res) {
        console.log('[MiniGameKitDouyinNetwork] tt.request success ' + url + ' status=' + (res.statusCode || 0));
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
        var err = res && res.errMsg ? res.errMsg : 'tt_request_failed';
        console.warn('[MiniGameKitDouyinNetwork] tt.request fail ' + url + ' ' + err);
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

  MiniGameKitDouyinHttpPollResult__deps: ['$MiniGameKitDouyinNetworkState'],
  MiniGameKitDouyinHttpPollResult: function () {
    var net = MiniGameKitDouyinNetworkState();
    if (!net.httpResults || net.httpResults.length === 0) {
      return null;
    }
    return stringToNewUTF8(net.httpResults.shift());
  }
});
