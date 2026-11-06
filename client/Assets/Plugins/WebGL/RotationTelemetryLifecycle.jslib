mergeInto(LibraryManager.library, {
  $RotationTelemetryLifecycleState: { host: null, hide: null, show: null, change: null },
  RotationTelemetryListen__deps: ['$RotationTelemetryLifecycleState'],
  RotationTelemetryListen: function (callback) {
    var state = RotationTelemetryLifecycleState;
    state.hide = function () { {{{ makeDynCall('vi', 'callback') }}}(1); };
    state.show = function () { {{{ makeDynCall('vi', 'callback') }}}(0); };
    var host = typeof tt !== 'undefined' ? tt : typeof wx !== 'undefined' ? wx : null;
    if (host && host.onHide && host.onShow) {
      state.host = host;
      host.onHide(state.hide); host.onShow(state.show);
    } else if (typeof document !== 'undefined' && document.addEventListener) {
      state.change = function () { if (document.hidden) state.hide(); else state.show(); };
      document.addEventListener('visibilitychange', state.change);
      state.change();
    }
  },
  RotationTelemetryUnlisten__deps: ['$RotationTelemetryLifecycleState'],
  RotationTelemetryUnlisten: function () {
    var state = RotationTelemetryLifecycleState;
    if (state.host) {
      if (state.host.offHide) state.host.offHide(state.hide);
      if (state.host.offShow) state.host.offShow(state.show);
    }
    if (state.change && typeof document !== 'undefined') document.removeEventListener('visibilitychange', state.change);
    state.host = state.hide = state.show = state.change = null;
  }
});
