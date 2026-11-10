mergeInto(LibraryManager.library, {
  MiniGameKitStorageIsWechat: function () {
    return typeof wx !== 'undefined' ? 1 : 0;
  },

  MiniGameKitStorageHasKey: function (key) {
    try {
      var name = UTF8ToString(key);
      // An empty string can be a stored value, so it cannot establish absence.
      if (wx.getStorageSync(name) !== '') return 1;
      return wx.getStorageInfoSync().keys.indexOf(name) >= 0 ? 1 : 0;
    } catch (error) {
      console.error('[MiniGameKit.Storage] WeChat storage read failed.');
      return -1;
    }
  },

  MiniGameKitStorageGetString: function (key, defaultValue) {
    try {
      var name = UTF8ToString(key);
      var value = wx.getStorageSync(name);
      if (value === '' && wx.getStorageInfoSync().keys.indexOf(name) < 0) {
        value = UTF8ToString(defaultValue);
      }
      value = String(value);
      var size = lengthBytesUTF8(value) + 1;
      var result = _malloc(size);
      if (!result) throw new Error('Storage result allocation failed.');
      stringToUTF8(value, result, size);
      return result;
    } catch (error) {
      // Null signals failure to C#; returning an empty value would disguise an I/O
      // failure as a new account and allow old progress to be overwritten.
      console.error('[MiniGameKit.Storage] WeChat storage read failed.');
      return 0;
    }
  },

  MiniGameKitStorageSet: function (key, value, number) {
    try {
      var data = UTF8ToString(value);
      wx.setStorageSync(UTF8ToString(key), number ? Number(data) : data);
      return 1;
    } catch (error) {
      // Do not cache an unconfirmed value or expose its contents in the log.
      console.error('[MiniGameKit.Storage] WeChat storage write failed.');
      return -1;
    }
  }
});
