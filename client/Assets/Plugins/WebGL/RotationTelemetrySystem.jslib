mergeInto(LibraryManager.library, {
  RotationGetTelemetrySystemClient: function (platform) {
    function classify(value) {
      value = String(value || '').toLowerCase().trim();
      if (/^(ios|iphone|ipad|ipod)(\b|_)/.test(value)) return 1;
      if (/^android\b/.test(value)) return 2;
      if (/^(windows|win32|win64)\b/.test(value)) return 3;
      if (/^(mac|macos|macintosh|mac os|darwin)\b/.test(value)) return 4;
      return 5;
    }
    var host = platform === 1 && typeof wx !== 'undefined' ? wx
      : platform === 2 && typeof tt !== 'undefined' ? tt : null;
    if (platform === 1 || platform === 2) {
      // Prefer device info on newer hosts; older hosts expose system info only.
      var methods = ['getDeviceInfo', 'getSystemInfoSync'];
      for (var i = 0; host && i < methods.length; i++) {
        try {
          if (typeof host[methods[i]] !== 'function') continue;
          var info = host[methods[i]]() || {};
          var result = classify(info.platform);
          if (result === 5) result = classify(info.system);
          if (result !== 5) return result;
        } catch (ignored) { /* Try the older host API before reporting Other. */ }
      }
      return 5;
    }
    // Standalone browser preview has no mini-game host.
    var agent = typeof navigator !== 'undefined' ? navigator.userAgent || '' : '';
    if (/Android/i.test(agent)) return 2;
    if (/iPhone|iPad|iPod/i.test(agent)
      || (/Macintosh/i.test(agent) && navigator.maxTouchPoints > 1)) return 1;
    if (/Windows/i.test(agent)) return 3;
    if (/Macintosh|Mac OS X/i.test(agent)) return 4;
    return 5;
  }
});
