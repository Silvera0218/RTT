mergeInto(LibraryManager.library, {
  $MiniGameKitRewardedAdRoot: function () {
    if (typeof GameGlobal !== 'undefined') {
      return GameGlobal;
    }
    if (typeof globalThis !== 'undefined') {
      return globalThis;
    }
    return {};
  },

  $MiniGameKitRewardedAdState__deps: ['$MiniGameKitRewardedAdRoot'],
  $MiniGameKitRewardedAdState: function () {
    var root = MiniGameKitRewardedAdRoot();
    if (!root.__dungBeetleRewardedAds) {
      root.__dungBeetleRewardedAds = {
        seq: 1,
        results: [],
        ads: {}
      };
    }
    return root.__dungBeetleRewardedAds;
  },

  $MiniGameKitRewardedAdCanUse__deps: ['$MiniGameKitRewardedAdState'],
  $MiniGameKitRewardedAdCanUse: function () {
    MiniGameKitRewardedAdState();
    return typeof wx !== 'undefined' && !!wx.createRewardedVideoAd;
  },

  $MiniGameKitRewardedAdErrorText: function (value) {
    if (!value) {
      return '';
    }
    if (typeof value === 'string') {
      return value;
    }
    if (value.errMsg) {
      return value.errMsg;
    }
    try {
      return JSON.stringify(value);
    } catch (e) {
      return String(value);
    }
  },

  $MiniGameKitRewardedAdLog: function (message) {
    if (typeof console !== 'undefined' && console.log) {
      console.log('[RewardedAd] ' + message);
    }
  },

  $MiniGameKitRewardedAdWarn: function (message) {
    if (typeof console !== 'undefined' && console.warn) {
      console.warn('[RewardedAd] ' + message);
    }
  },

  $MiniGameKitRewardedAdRecoverAudio__deps: ['$MiniGameKitRewardedAdRoot'],
  $MiniGameKitRewardedAdRecoverAudio: function () {
    // Optional product hook. Audio failures must never change the ad result.
    try {
      var recovery = MiniGameKitRewardedAdRoot().__rotationAudioRecovery;
      if (recovery) recovery.recover('ad-end');
    } catch (error) {
      if (typeof console !== 'undefined' && console.warn)
        console.warn('[Rotation.AudioRecovery] ad-end hook failed: ' + String(error));
    }
  },

  $MiniGameKitRewardedAdEnsureEntry__deps: [
    '$MiniGameKitRewardedAdState',
    '$MiniGameKitRewardedAdErrorText',
    '$MiniGameKitRewardedAdLog',
    '$MiniGameKitRewardedAdWarn'
  ],
  $MiniGameKitRewardedAdEnsureEntry: function (placement, adUnitId) {
    var state = MiniGameKitRewardedAdState();
    var key = adUnitId;
    var entry = state.ads[key];
    if (entry && entry.adUnitId === adUnitId) {
      if (placement) {
        entry.placement = placement;
      }
      return entry;
    }

    try {
      entry = {
        placement: placement || '',
        adUnitId: adUnitId,
        ad: wx.createRewardedVideoAd({ adUnitId: adUnitId }),
        loadState: 'idle',
        loadPromise: null,
        loadError: '',
        preloadTimer: null
      };
      state.ads[key] = entry;
      MiniGameKitRewardedAdLog('created rewarded video ad placement=' + (placement || '') + ' adUnitId=' + adUnitId);
      return entry;
    } catch (e) {
      MiniGameKitRewardedAdWarn('create rewarded video ad failed placement=' + (placement || '') + ' err=' + MiniGameKitRewardedAdErrorText(e));
      return null;
    }
  },

  $MiniGameKitRewardedAdPreloadEntry__deps: [
    '$MiniGameKitRewardedAdErrorText',
    '$MiniGameKitRewardedAdLog',
    '$MiniGameKitRewardedAdWarn'
  ],
  $MiniGameKitRewardedAdPreloadEntry: function (entry, reason) {
    if (!entry || !entry.ad || !entry.ad.load) {
      return null;
    }
    // Background refill must never reload a video owned by a live show request.
    if (entry.activeRequestId) {
      return null;
    }

    if (entry.loadState === 'loading' && entry.loadPromise) {
      MiniGameKitRewardedAdLog('preload reuse placement=' + entry.placement + ' reason=' + (reason || ''));
      return entry.loadPromise;
    }

    if (entry.loadState === 'loaded') {
      MiniGameKitRewardedAdLog('preload already loaded placement=' + entry.placement + ' reason=' + (reason || ''));
      return entry.loadPromise;
    }

    entry.loadState = 'loading';
    entry.loadError = '';
    MiniGameKitRewardedAdLog('preload start placement=' + entry.placement + ' reason=' + (reason || ''));
    try {
      var pendingLoad = entry.ad.load();
      entry.loadPromise = pendingLoad;
      pendingLoad.then(function () {
        if (entry.loadPromise !== pendingLoad) return;
        entry.loadState = 'loaded';
        entry.loadError = '';
        MiniGameKitRewardedAdLog('preload success placement=' + entry.placement);
      }).catch(function (err) {
        if (entry.loadPromise !== pendingLoad) return;
        entry.loadState = 'failed';
        entry.loadPromise = null;
        entry.loadError = MiniGameKitRewardedAdErrorText(err) || 'rewarded_ad_preload_failed';
        MiniGameKitRewardedAdWarn('preload failed placement=' + entry.placement + ' err=' + entry.loadError);
      });
      return entry.loadPromise;
    } catch (e) {
      entry.loadState = 'failed';
      entry.loadPromise = null;
      entry.loadError = MiniGameKitRewardedAdErrorText(e) || 'rewarded_ad_preload_failed';
      MiniGameKitRewardedAdWarn('preload failed placement=' + entry.placement + ' err=' + entry.loadError);
      return null;
    }
  },

  $MiniGameKitRewardedAdSchedulePreload__deps: ['$MiniGameKitRewardedAdPreloadEntry'],
  $MiniGameKitRewardedAdSchedulePreload: function (entry) {
    if (!entry) {
      return;
    }
    if (entry.preloadTimer) {
      clearTimeout(entry.preloadTimer);
    }
    entry.preloadTimer = setTimeout(function () {
      entry.preloadTimer = null;
      MiniGameKitRewardedAdPreloadEntry(entry, 'after_result');
    }, 500);
  },

  $MiniGameKitRewardedAdRetryShow__deps: [
    '$MiniGameKitRewardedAdErrorText',
    '$MiniGameKitRewardedAdLog'
  ],
  $MiniGameKitRewardedAdRetryShow: function (entry, pushResult, canRetry, markShowing) {
    if (!canRetry()) return;
    MiniGameKitRewardedAdLog('show fallback load placement=' + entry.placement);
    try {
      var loadPromise = entry.loadState === 'loading' && entry.loadPromise
        ? entry.loadPromise
        : entry.ad && entry.ad.load ? entry.ad.load() : null;
      if (entry.loadState !== 'loading') {
        entry.loadState = 'loading';
        entry.loadPromise = loadPromise;
      }
      if (loadPromise && loadPromise.then) {
        loadPromise.then(function () {
          if (!canRetry()) return;
          entry.loadState = 'loaded';
          MiniGameKitRewardedAdLog('show fallback loaded placement=' + entry.placement);
          var showPromise = entry.ad.show();
          if (showPromise && showPromise.then) return showPromise.then(markShowing);
          markShowing();
        }).catch(function (err) {
          if (!canRetry()) return;
          entry.loadState = 'failed';
          entry.loadPromise = null;
          entry.loadError = MiniGameKitRewardedAdErrorText(err) || 'rewarded_ad_show_failed';
          pushResult('Failed', entry.loadError);
        });
      } else {
        entry.loadState = 'failed';
        pushResult('Failed', 'rewarded_ad_load_unavailable');
      }
    } catch (e) {
      entry.loadState = 'failed';
      entry.loadPromise = null;
      entry.loadError = MiniGameKitRewardedAdErrorText(e) || 'rewarded_ad_show_failed';
      pushResult('Failed', entry.loadError);
    }
  },

  MiniGameKitRewardedAdCanUseWechat__deps: ['$MiniGameKitRewardedAdCanUse'],
  MiniGameKitRewardedAdCanUseWechat: function () {
    return MiniGameKitRewardedAdCanUse() ? 1 : 0;
  },

  MiniGameKitRewardedAdPreload__deps: [
    '$MiniGameKitRewardedAdCanUse',
    '$MiniGameKitRewardedAdEnsureEntry',
    '$MiniGameKitRewardedAdPreloadEntry'
  ],
  MiniGameKitRewardedAdPreload: function (placementPtr, adUnitIdPtr) {
    if (!MiniGameKitRewardedAdCanUse()) {
      return;
    }

    var placement = UTF8ToString(placementPtr || 0);
    var adUnitId = UTF8ToString(adUnitIdPtr || 0);
    if (!adUnitId) {
      return;
    }

    var entry = MiniGameKitRewardedAdEnsureEntry(placement, adUnitId);
    MiniGameKitRewardedAdPreloadEntry(entry, 'explicit');
  },

  MiniGameKitRewardedAdShow__deps: [
    '$MiniGameKitRewardedAdCanUse',
    '$MiniGameKitRewardedAdState',
    '$MiniGameKitRewardedAdErrorText',
    '$MiniGameKitRewardedAdEnsureEntry',
    '$MiniGameKitRewardedAdSchedulePreload',
    '$MiniGameKitRewardedAdRetryShow',
    '$MiniGameKitRewardedAdRecoverAudio',
    '$MiniGameKitRewardedAdLog'
  ],
  MiniGameKitRewardedAdShow: function (placementPtr, adUnitIdPtr) {
    if (!MiniGameKitRewardedAdCanUse()) {
      return 0;
    }

    var placement = UTF8ToString(placementPtr || 0);
    var adUnitId = UTF8ToString(adUnitIdPtr || 0);
    if (!adUnitId) {
      return 0;
    }

    var state = MiniGameKitRewardedAdState();
    var requestId = state.seq++;
    var entry = MiniGameKitRewardedAdEnsureEntry(placement, adUnitId);
    if (!entry || !entry.ad) {
      return 0;
    }
    // A cancelled native video may still be visible. Do not let a new request
    // subscribe to its close callback and grant a reward to a different run.
    if (entry.activeRequestId) {
      return 0;
    }
    entry.activeRequestId = requestId;
    state.pendingRequests = state.pendingRequests || {};

    var ad = entry.ad;
    var completed = false;
    var cancelled = false;
    state.pendingRequests[requestId] = function () { cancelled = true; };
    var closeHandler = null;
    var errorHandler = null;

    function pushResult(status, err) {
      if (completed) {
        return;
      }
      completed = true;
      entry.activeRequestId = 0;
      delete state.pendingRequests[requestId];
      MiniGameKitRewardedAdRecoverAudio();
      if (ad.offClose && closeHandler) {
        ad.offClose(closeHandler);
      }
      if (ad.offError && errorHandler) {
        ad.offError(errorHandler);
      }
      if (!cancelled) state.results.push(JSON.stringify({
        requestId: requestId,
        status: status,
        err: err || ''
      }));
      MiniGameKitRewardedAdSchedulePreload(entry);
    }

    function canRetry() {
      if (completed) return false;
      if (!cancelled) return true;
      // A cancelled request waiting for load has no visible video to close.
      // Release it without showing late or delivering a reward to a new run.
      entry.loadState = 'idle';
      entry.loadPromise = null;
      pushResult('Skipped', 'rewarded_ad_cancelled');
      return false;
    }

    function markShowing() {
      if (completed) return;
      entry.loadState = 'showing';
      entry.loadPromise = null;
    }

    closeHandler = function (res) {
      if (completed) return;
      var watchedToEnd = !res || res.isEnded;
      entry.loadState = 'idle';
      entry.loadPromise = null;
      pushResult(watchedToEnd ? 'Completed' : 'Skipped', watchedToEnd ? '' : 'rewarded_ad_skipped');
    };

    errorHandler = function (res) {
      if (completed) return;
      entry.loadState = 'failed';
      entry.loadPromise = null;
      entry.loadError = MiniGameKitRewardedAdErrorText(res) || 'rewarded_ad_error';
      pushResult('Failed', entry.loadError);
    };

    ad.onClose(closeHandler);
    ad.onError(errorHandler);

    try {
      var hot = entry.loadState === 'loaded';
      MiniGameKitRewardedAdLog('show ' + (hot ? 'hot' : 'cold') + ' placement=' + placement + ' loadState=' + entry.loadState);
      var showPromise = ad.show();
      if (showPromise && showPromise.then) {
        showPromise.then(markShowing).catch(function () {
          MiniGameKitRewardedAdRetryShow(entry, pushResult, canRetry, markShowing);
        });
      } else {
        markShowing();
      }
    } catch (e) {
      MiniGameKitRewardedAdRetryShow(entry, pushResult, canRetry, markShowing);
    }

    return requestId;
  },

  MiniGameKitRewardedAdCancel__deps: ['$MiniGameKitRewardedAdState'],
  MiniGameKitRewardedAdCancel: function (requestId) {
    var state = MiniGameKitRewardedAdState();
    var cancel = state.pendingRequests && state.pendingRequests[requestId];
    if (cancel) cancel();
  },

  MiniGameKitRewardedAdPollResult__deps: ['$MiniGameKitRewardedAdState'],
  MiniGameKitRewardedAdPollResult: function () {
    var state = MiniGameKitRewardedAdState();
    if (!state.results || state.results.length === 0) {
      return null;
    }
    return stringToNewUTF8(state.results.shift());
  }
});
