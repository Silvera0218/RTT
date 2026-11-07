mergeInto(LibraryManager.library, {
  $RotationCaohuaShareState: { session: null },
  RotationCaohuaUnlistenShares__deps: ['$RotationCaohuaShareState'],
  RotationCaohuaUnlistenShares: function () {
    var session = RotationCaohuaShareState.session;
    RotationCaohuaShareState.session = null;
    if (!session) return;
    // Invalidate first: old callbacks must be harmless even when off* is unavailable.
    session.active = false;
    try { if (session.friend && session.host.offShareAppMessage) session.host.offShareAppMessage(session.friend); } catch (_) {}
    try { if (session.timeline && session.host.offShareTimeline) session.host.offShareTimeline(session.timeline); } catch (_) {}
  },
  RotationCaohuaListenShares__deps: ['$RotationCaohuaShareState', 'RotationCaohuaUnlistenShares'],
  RotationCaohuaListenShares: function (callback) {
    _RotationCaohuaUnlistenShares();
    if (!callback || typeof wx === 'undefined') return 0;
    var session = { active: true, host: wx, friend: null, timeline: null };
    RotationCaohuaShareState.session = session;
    var registered = 0, menus = [];
    function report(target) {
      if (session.active) {
        try { {{{ makeDynCall('vi', 'callback') }}}(target); } catch (_) {}
      }
      // Keep WeChat's default share card; no account identifiers in the share query.
      return {};
    }
    try {
      if (wx.onShareAppMessage) {
        session.friend = function () { return report(1); };
        wx.onShareAppMessage(session.friend);
        registered |= 1; menus.push('shareAppMessage');
      }
    } catch (_) {}
    try {
      if (wx.onShareTimeline) {
        session.timeline = function () { return report(2); };
        wx.onShareTimeline(session.timeline);
        registered |= 2; menus.push('shareTimeline');
      }
    } catch (_) {}
    try {
      if (menus.length && wx.showShareMenu) wx.showShareMenu({ menus: menus });
    } catch (_) {}
    return registered;
  },
  RotationCaohuaBootstrapReady: function () {
    return typeof GameGlobal !== 'undefined' && GameGlobal.rotationCaohuaReady === true ? 1 : 0;
  },
  RotationCaohuaGetWechatAppId: function () {
    var appId = '';
    try {
      var info = wx.getAccountInfoSync();
      appId = info && info.miniProgram && info.miniProgram.appId || '';
    } catch (_) {}
    return stringToNewUTF8(appId);
  },
  RotationCaohuaTencentReady: function () {
    try { return chSDK.txSdk && chSDK.txSdk.getInitResult().inited === true ? 1 : 0; }
    catch (_) { return 0; }
  }
});
