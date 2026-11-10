mergeInto(LibraryManager.library, {
  $RotationProfileState: { current: null, result: null },
  RotationProfileHide__deps: ['$RotationProfileState'],
  RotationProfileHide: function (id) {
    var current = RotationProfileState.current;
    if (!current || current.id !== id) return;
    // A native consent dialog may pause Unity before its result arrives.
    // Keep the button and result alive until this view/account is disposed.
    try { current.button.hide(); } catch (_) {}
  },
  RotationProfileClose__deps: ['$RotationProfileState'],
  RotationProfileClose: function (id) {
    var state = RotationProfileState, current = state.current;
    if (!current || current.id !== id) return;
    state.current = null; state.result = null;
    current.active = false;
    try { current.button.destroy(); } catch (_) {}
    try { if (wx.offHide) wx.offHide(current.hide); } catch (_) {}
    try { if (wx.offShow) wx.offShow(current.show); } catch (_) {}
  },
  RotationProfileShow__deps: ['$RotationProfileState', 'RotationProfileClose'],
  RotationProfileShow: function (id, x, y, width, height) {
    if (typeof wx === 'undefined' || !wx.createUserInfoButton) {
      console.warn('[Rotation.Profile] stage=button_unavailable api=createUserInfoButton');
      return 0;
    }
    var state = RotationProfileState;
    try {
      var info = wx.getWindowInfo ? wx.getWindowInfo() : wx.getSystemInfoSync();
      var sw = info.windowWidth || info.screenWidth, sh = info.windowHeight || info.screenHeight;
      if (!(sw > 0 && sh > 0 && width > 0 && height > 0)) return 0;
      var rect = { left: x * sw, top: y * sh, width: width * sw, height: height * sh };
      if (!state.current || state.current.id !== id) {
        if (state.current) _RotationProfileClose(state.current.id);
        var current = { id: id, active: true, background: false, button: null };
        state.current = current;
        current.button = wx.createUserInfoButton({ type: 'text', text: '', lang: 'zh_CN', withCredentials: false,
          style: { left: rect.left, top: rect.top, width: rect.width, height: rect.height,
            backgroundColor: 'rgba(0,0,0,0)', color: 'rgba(0,0,0,0)', borderWidth: 0 } });
        current.button.onTap(function (res) {
          if (!current.active || state.current !== current) return;
          var user = res && res.userInfo;
          var name = user && typeof user.nickName === 'string' ? user.nickName.trim() : '';
          var error = !name && res && typeof res.errMsg === 'string' ? res.errMsg.slice(0, 240) : '';
          // Never log userInfo, nicknames, avatar URLs or encrypted authorization data.
          console.log('[Rotation.Profile] stage=authorization_result hasUserInfo=' + !!user
            + ' hasNickname=' + !!name + ' hasAvatar=' + !!(user && user.avatarUrl)
            + ' background=' + current.background + (error ? ' error=' + error : ''));
          // Only explicitly authorized profile results are accepted. Never infer a name from an ID.
          state.result = JSON.stringify({ id: id, ok: name ? 1 : 0,
            nickName: name, avatarUrl: name && typeof user.avatarUrl === 'string' ? user.avatarUrl : '',
            denied: /auth deny|auth denied|authorize.*deny/i.test(error) ? 1 : 0 });
        });
        current.hide = function () { current.background = true; if (current.active) current.button.hide(); };
        current.show = function () { current.background = false; }; // Unity revalidates visibility before showing.
        if (wx.onHide) wx.onHide(current.hide);
        if (wx.onShow) wx.onShow(current.show);
      }
      var active = state.current;
      Object.assign(active.button.style, rect);
      if (!active.background) active.button.show();
      return 1;
    } catch (error) {
      console.warn('[Rotation.Profile] stage=button_error error='
        + String(error && (error.errMsg || error.message) || 'unknown').slice(0, 240));
      if (state.current && state.current.id === id) _RotationProfileClose(id);
      return 0;
    }
  },
  RotationProfilePoll__deps: ['$RotationProfileState'],
  RotationProfilePoll: function (id) {
    var state = RotationProfileState;
    if (!state.current || state.current.id !== id || !state.result) return 0;
    var result = state.result; state.result = null;
    return stringToNewUTF8(result);
  }
});
