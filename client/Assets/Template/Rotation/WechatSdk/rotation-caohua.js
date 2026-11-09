import chSDK from './plugins/chSDK.js';
import { SDK } from './plugins/index.js';

let bootstrapReady = false;
try {
// Vendor parameter logging can contain credentials. Keep the SDK active with debug output disabled.
chSDK.setCPConfig({ debug: 0 });
const setTencentDebug = SDK.setDebug.bind(SDK);
SDK.setDebug = () => setTencentDebug(false);
SDK.setDebug(false);
globalThis.chSDK = chSDK;
GameGlobal.chSDK = chSDK;
if (typeof window !== 'undefined') window.chSDK = chSDK;

// Match beetle: route SDK exceptions/rejections through the vendor failure callback.
// Never log raw exceptions: they may contain request parameters or credentials.
for (const method of ['sdkInit', 'login', 'enterGame', 'heartBeat']) {
  const invoke = chSDK[method];
  chSDK[method] = async function (...args) {
    try {
      const result = await invoke.apply(chSDK, args);
      if (result && typeof result === 'object') return result;
    } catch (_) { /* C# records the operation and failure code. */ }
    return { code: -1, msg: 'sdk_call_failed' };
  };
}

const createProtector = require('./plugins/YiDunProtector-weapp-wechat-2.1.1.js');
// Vendor's shared bootstrap product ID, matching its supplied export tool.
GameGlobal.pt = createProtector({ productId: 'YD00415320658564', timeout: 6000 });
bootstrapReady = true;
} catch (_) { console.warn('[Rotation.Caohua] SDK bootstrap failed; game login remains available.'); }

// Calls and callbacks are handled by CHGameManager + CH-Call-JS.jslib, as in beetle.
GameGlobal.rotationCaohuaReady = bootstrapReady;
