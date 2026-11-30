mergeInto(LibraryManager.library, {
  RotationDouyinGetWindowMetrics: function () {
    var result = { ok: 0 };
    try {
      if (typeof tt !== 'undefined' && tt.getSystemInfoSync) {
        var info = tt.getSystemInfoSync();
        var width = Number(info.screenWidth || info.windowWidth || 0);
        var height = Number(info.screenHeight || info.windowHeight || 0);
        var safe = info.safeArea;
        if (safe) {
          var left = Number(safe.left), right = Number(safe.right);
          var top = Number(safe.top), bottom = Number(safe.bottom);
          // 部分横屏宿主仍返回竖屏安全区坐标，统一为当前屏幕方向。
          if (width > height && (right > width || bottom > height)) {
            var oldLeft = left, oldRight = right, oldTop = top, oldBottom = bottom;
            var direction = String(info.orientation || info.deviceOrientation || '').toLowerCase();
            if (direction === 'landscapeleft') {
              left = oldTop; right = oldBottom; top = height - oldRight; bottom = height - oldLeft;
            } else if (direction === 'landscaperight') {
              left = width - oldBottom; right = width - oldTop; top = oldLeft; bottom = oldRight;
            } else {
              var horizontal = Math.max(oldTop, width - oldBottom);
              var vertical = Math.max(oldLeft, height - oldRight);
              left = horizontal; right = width - horizontal; top = vertical; bottom = height - vertical;
            }
          }
          var menuBottom = 0;
          try {
            var menu = tt.getMenuButtonLayout ? tt.getMenuButtonLayout() : null;
            if (menu) menuBottom = Number(menu.bottom || 0);
          } catch (ignored) { /* 胶囊失败不丢弃系统安全区，下一次刷新重试。 */ }
          result = { ok: 1, width: width, height: height, left: left, right: right,
            top: top, bottom: bottom, menuBottom: menuBottom };
        }
      }
    } catch (ignored) { /* C# 统一处理缓存、告警与 Unity 安全区回退。 */ }
    return stringToNewUTF8(JSON.stringify(result));
  },

  RotationIsWechatDirectPlay: function (allowLaunchSceneFallback) {
    try {
      if (typeof wx === 'undefined' || typeof qq !== 'undefined') return 0;
      var info = wx.getAppBaseInfo ? wx.getAppBaseInfo() : wx.getSystemInfoSync();
      if (!info || (info.host && info.host.appId)) return 0;
      var options = wx.getLaunchOptionsSync();
      if (!options || Number(options.scene) !== 1387) return 0;
      if (wx.getDirectAdStatusSync) {
        var status = wx.getDirectAdStatusSync();
        return status && status.isInDirectGameAd === true ? 1 : 0;
      }
      // A launch scene can select the initial page, but outlives the ad itself.
      return allowLaunchSceneFallback ? 1 : 0;
    } catch (ignored) { return 0; }
  },

  RotationGetEnvironment: function (platform) {
    var value = '';
    try {
      if (platform === 1 && typeof wx !== 'undefined' && wx.getAccountInfoSync) {
        var info = wx.getAccountInfoSync();
        value = info && info.miniProgram && info.miniProgram.envVersion || '';
      } else if (platform === 2 && typeof tt !== 'undefined' && tt.getEnvInfoSync) {
        var info = tt.getEnvInfoSync();
        value = info && info.microapp && info.microapp.envType || '';
      }
    } catch (error) { console.error('[Rotation] Environment lookup failed', error); }
    return stringToNewUTF8(value);
  }
});
