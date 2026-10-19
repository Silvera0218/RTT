mergeInto(LibraryManager.library, {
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
