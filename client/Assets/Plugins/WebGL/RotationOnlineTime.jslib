mergeInto(LibraryManager.library, {
  $RotationOnlineTime: {
    initialized: false,
    supported: false,
    hidden: false,
    elapsed: 0,
    anchor: 0,
    now: function () {
      return typeof performance !== 'undefined' && performance.now ? performance.now() : Date.now();
    },
    transition: function (hidden) {
      var state = RotationOnlineTime;
      var now = state.now();
      if (!state.hidden) state.elapsed += Math.max(0, now - state.anchor);
      state.anchor = now;
      state.hidden = hidden;
    }
  },
  RotationOnlineSeconds__deps: ['$RotationOnlineTime'],
  RotationOnlineSeconds: function () {
    var state = RotationOnlineTime;
    if (!state.initialized) {
      state.initialized = true;
      state.anchor = state.now();
      var host = typeof tt !== 'undefined' ? tt : (typeof wx !== 'undefined' ? wx : null);
      if (host && host.onHide && host.onShow) {
        // Native ad overlays may pause Unity. Only the host's actual hide/show
        // controls this clock, including leaving the app while an ad is open.
        host.onHide(function () { state.transition(true); });
        host.onShow(function () { state.transition(false); });
        state.supported = true;
      } else if (typeof document !== 'undefined' && document.addEventListener) {
        state.hidden = !!document.hidden;
        document.addEventListener('visibilitychange', function () { state.transition(!!document.hidden); });
        state.supported = true;
      }
    }
    if (!state.supported) return -1;
    return (state.elapsed + (state.hidden ? 0 : Math.max(0, state.now() - state.anchor))) / 1000;
  }
});
