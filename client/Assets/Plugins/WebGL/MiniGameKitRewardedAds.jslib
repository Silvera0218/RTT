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
    if (entry && !entry.retired && entry.adUnitId === adUnitId) {
      if (placement) {
        entry.placement = placement;
      }
      return entry;
    }

    try {
      entry = {
        placement: placement || '',
        adUnitId: adUnitId,
        // Our cache shares healthy instances; replacements must not reuse a cancelled native load.
        ad: wx.createRewardedVideoAd({ adUnitId: adUnitId, multiton: true }),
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

  $MiniGameKitRewardedAdRetireEntry__deps: ['$MiniGameKitRewardedAdState', '$MiniGameKitRewardedAdWarn'],
  $MiniGameKitRewardedAdRetireEntry: function (entry) {
    if (!entry || entry.retired) return;
    entry.retired = true;
    entry.loadPromise = null;
    entry.loadState = 'retired';
    if (entry.preloadTimer) clearTimeout(entry.preloadTimer);
    entry.preloadTimer = null;
    var state = MiniGameKitRewardedAdState();
    if (state.ads[entry.adUnitId] === entry) delete state.ads[entry.adUnitId];
    try { if (entry.ad && entry.ad.destroy) entry.ad.destroy(); }
    catch (error) { MiniGameKitRewardedAdWarn('retired ad destroy failed: ' + String(error)); }
  },

  $MiniGameKitRewardedAdPreloadEntry__deps: [
    '$MiniGameKitRewardedAdErrorText',
    '$MiniGameKitRewardedAdLog',
    '$MiniGameKitRewardedAdWarn'
  ],
  $MiniGameKitRewardedAdPreloadEntry: function (entry, reason) {
    if (!entry || entry.retired || !entry.ad || !entry.ad.load) {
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
        if (entry.retired || entry.loadPromise !== pendingLoad) return;
        entry.loadState = 'loaded';
        entry.loadError = '';
        MiniGameKitRewardedAdLog('preload success placement=' + entry.placement);
      }).catch(function (err) {
        if (entry.retired || entry.loadPromise !== pendingLoad) return;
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
    if (!entry || entry.retired) {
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
    '$MiniGameKitRewardedAdRetireEntry',
    '$MiniGameKitRewardedAdRecoverAudio',
    '$MiniGameKitRewardedAdLog',
    '$MiniGameKitRewardedAdWarn'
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
    var phase = 'opening';
    state.pendingRequests[requestId] = function () {
      if (!isCurrent()) return;
      cancelled = true;
      // No native video is open during fallback load. Release even if load never settles.
      // Opening/showing may already be visible; retain ownership until a native result arrives.
      if (phase === 'loading') pushResult('Skipped', 'rewarded_ad_cancelled', true);
    };
    var closeHandler = null;
    var errorHandler = null;

    function isCurrent() {
      return !completed && !entry.retired && state.ads[adUnitId] === entry && entry.activeRequestId === requestId;
    }

    function pushResult(status, err, retire) {
      if (!isCurrent()) return;
      completed = true;
      phase = 'finished';
      entry.activeRequestId = 0;
      entry.loadPromise = null;
      entry.loadState = status === 'Failed' ? 'failed' : 'idle';
      delete state.pendingRequests[requestId];
      MiniGameKitRewardedAdRecoverAudio();
      try { if (ad.offClose && closeHandler) ad.offClose(closeHandler); }
      catch (error) { MiniGameKitRewardedAdWarn('offClose failed: ' + String(error)); retire = true; }
      try { if (ad.offError && errorHandler) ad.offError(errorHandler); }
      catch (error) { MiniGameKitRewardedAdWarn('offError failed: ' + String(error)); retire = true; }
      if (!cancelled) state.results.push(JSON.stringify({
        requestId: requestId,
        status: status,
        err: err || ''
      }));
      if (retire || cancelled) MiniGameKitRewardedAdRetireEntry(entry);
      else MiniGameKitRewardedAdSchedulePreload(entry);
    }

    function fail(error) {
      if (!isCurrent()) return;
      entry.loadError = MiniGameKitRewardedAdErrorText(error) || 'rewarded_ad_show_failed';
      pushResult('Failed', entry.loadError, true);
    }

    function markShowing() {
      if (!isCurrent()) return;
      phase = 'showing';
      entry.loadState = 'showing';
      entry.loadPromise = null;
    }

    function show(allowLoad) {
      if (!isCurrent()) return;
      if (cancelled) { pushResult('Skipped', 'rewarded_ad_cancelled', true); return; }
      phase = 'opening';
      function rejected(error) {
        if (!isCurrent()) return;
        if (allowLoad) retryLoad();
        else fail(error);
      }
      try {
        var promise = ad.show();
        if (promise && promise.then) promise.then(markShowing).catch(rejected);
        else markShowing();
      } catch (error) { rejected(error); }
    }

    function retryLoad() {
      if (!isCurrent()) return;
      phase = 'loading'; // Reached only after show rejected/threw; no video is visible.
      if (cancelled) { pushResult('Skipped', 'rewarded_ad_cancelled', true); return; }
      MiniGameKitRewardedAdLog('show fallback load placement=' + placement);
      try {
        var promise = entry.loadState === 'loading' && entry.loadPromise ? entry.loadPromise : ad.load();
        if (!isCurrent()) return;
        entry.loadState = 'loading';
        entry.loadPromise = promise;
        if (!promise || !promise.then) { fail('rewarded_ad_load_unavailable'); return; }
        promise.then(function () {
          if (!isCurrent()) return;
          entry.loadState = 'loaded';
          entry.loadPromise = null;
          show(false);
        }).catch(fail);
      } catch (error) { fail(error); }
    }

    closeHandler = function (res) {
      if (!isCurrent() || phase === 'loading') return;
      var watchedToEnd = !res || res.isEnded;
      pushResult(watchedToEnd ? 'Completed' : 'Skipped', watchedToEnd ? '' : 'rewarded_ad_skipped');
    };

    errorHandler = fail;

    try {
      ad.onClose(closeHandler);
      ad.onError(errorHandler);
      var hot = entry.loadState === 'loaded';
      MiniGameKitRewardedAdLog('show ' + (hot ? 'hot' : 'cold') + ' placement=' + placement + ' loadState=' + entry.loadState);
      show(true);
    } catch (error) { fail(error); }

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
