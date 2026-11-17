import { WEBAudio } from './unity-sdk/audio/store';

// The SDK owns the contexts and may replace them on iOS onShow. Always resolve
// the current contexts; never close/recreate them or change the user's volume.
(function install() {
    if (typeof wx === 'undefined' || typeof GameGlobal === 'undefined'
        || GameGlobal.__rotationAudioRecovery) return;
    const root = GameGlobal;
    const delays = [0, 150, 500, 1200, 1000]; // Four resumes, then one verification.
    let hidden = false, timer = null, generation = 0, attempt = 0;
    let reason = '', nextTouch = 0, lastWarning = -Infinity;

    function blocked() {
        if (hidden) return true;
        const ads = root.__dungBeetleRewardedAds;
        if (ads && ads.pendingRequests)
            for (const id in ads.pendingRequests) return true;
        return false;
    }
    function contexts() {
        const module = root.Module || (root.unityNamespace && root.unityNamespace.Module);
        const candidates = [WEBAudio.audioContext, module && module.mContext, module && module.context];
        return candidates.filter((value, index) => value && candidates.indexOf(value) === index);
    }
    function cancel() {
        generation++;
        if (timer !== null) clearTimeout(timer);
        timer = null;
    }
    function warn(list, error) {
        const now = Date.now();
        if (now - lastWarning < 30000) return;
        lastWarning = now;
        console.warn('[Rotation.AudioRecovery] reason=' + reason
            + ' states=' + list.map(context => context.state || 'unknown').join(',')
            + (error ? ' error=' + String(error) : '') + '; retry on next touch/lifecycle event');
    }
    function tick() {
        timer = null;
        if (blocked()) { cancel(); return; }
        const list = contexts();
        if (list.length && list.every(context => context.state === 'running')) return;
        if (attempt >= 4) { warn(list); return; }
        const epoch = generation;
        for (const context of list) {
            if (context.state === 'running' || context.state === 'closed' || !context.resume) continue;
            try {
                const pending = context.resume();
                if (pending && pending.catch) pending.catch(error => {
                    // A late rejection from a previous context must not affect a new cycle.
                    if (epoch === generation && !blocked() && attempt >= 4) warn(contexts(), error);
                });
            } catch (error) {
                if (attempt >= 3) warn(list, error);
            }
        }
        attempt++;
        timer = setTimeout(tick, delays[attempt]);
    }
    function recover(trigger, immediate) {
        cancel();
        if (blocked()) return;
        reason = trigger; attempt = 0;
        // onShow handlers in the SDK can recreate the context after our handler.
        if (immediate) tick();
        else timer = setTimeout(tick, 0);
    }
    root.__rotationAudioRecovery = { recover: trigger => recover(trigger, false) };
    if (wx.onHide) wx.onHide(() => { hidden = true; cancel(); });
    if (wx.onShow) wx.onShow(() => { hidden = false; recover('show', false); });
    if (wx.onAudioInterruptionBegin) wx.onAudioInterruptionBegin(cancel);
    if (wx.onAudioInterruptionEnd) wx.onAudioInterruptionEnd(() => recover('interruption-end', false));
    if (wx.onTouchStart) wx.onTouchStart(() => {
        if (blocked() || Date.now() < nextTouch) return;
        nextTouch = Date.now() + 3000;
        // Keep the first resume inside the gesture callback on devices requiring it.
        recover('touch', true);
    });
})();
