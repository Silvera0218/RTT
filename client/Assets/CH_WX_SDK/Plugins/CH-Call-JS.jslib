// https://blog.51cto.com/u_16099322/11161692
var LibraryJsCallCs = {
  $chdynCall: function(data, funcPtr) {
      var returnStr = JSON.stringify(data);
      var bufferSize = lengthBytesUTF8(returnStr) + 1;
      var buffer = _malloc(bufferSize);
      stringToUTF8(returnStr, buffer, bufferSize);
      Module.dynCall_vi(funcPtr, [buffer]);
  },
  
  AddABC:function () 
  {
    console.log("JS&AddUnity");
    if (typeof window !== 'undefined' && typeof window.unityInstance === 'undefined') {
      if (window.unityNamespace && window.unityNamespace.Module) {
        // console.log("[set]: window.unityInstance = window.unityNamespace.Module");
        window.unityInstance = window.unityNamespace.Module;
        console.log('JS&AddUnity&add unityInstance---------------');
      } else {
        console.error('JS&AddUnity&lost unityInstance---------------------');
      }
    }
    
    //unityInstance.SendMessage('CHGameObject', 'OnInitResult', "ch_init_rtn");
  }, 

  JSInit: function (appID, wechatID, appKey, offerID, gv, callback) 
  {
    if (typeof chSDK === 'undefined' || chSDK == null) {
      console.error("JSInit&chSDK is undefined, please do caohua work first!!!");

      var data = {
        "code": 500,
        "msg": "chSDK is undefined, please do caohua work first!!!",
        "call_type": "init"
      };
      chdynCall(data, callback);
      return;
    }
    let sdkParam = {
      appID: appID,
      wechatID: wechatID,
      appKey: UTF8ToString(appKey),
      offerID: offerID,
      gv: UTF8ToString(gv)
    };

    chSDK.d("JSInit", sdkParam);

    chSDK.sdkInit(sdkParam).then((data) => {
      chSDK.d("JS&sdkInit then:", data);
      data.call_type = "init";
      chdynCall(data, callback);
    });
  }, 

  JSSetWasmToken: function (wasmToken) {
    if (typeof chSDK === 'undefined' || chSDK == null) {
      console.error("JSSetWasmToken&chSDK is undefined, please do caohua work first!!!");
      return;
    }
    window.chSDK.setWasmToken(UTF8ToString(wasmToken));
  },

  JSLogin: function (callback) {
    window.chSDK.d('JSLogin');
    window.chSDK.login().then((data) => {
      window.chSDK.d('JSLogin then', data);
      data.call_type = "login";
      chdynCall(data, callback);
    });
  },

  JSEnterGame: function (cr, pn, ps, rl, vl, rn, callback) {
    let gameParam = {
      cr: UTF8ToString(cr),
      pn: UTF8ToString(pn),
      ps: UTF8ToString(ps),
      rl: rl,
      vl: vl,
      rn: UTF8ToString(rn)
    };
    window.chSDK.d('JSEnterGame', gameParam);
    window.chSDK.enterGame(gameParam).then((data) => {
      window.chSDK.d('JSEnterGame then', data);
      data.call_type = "entergame";
      chdynCall(data, callback);
    });
  },

  JSUpdateRole: function (cr, pn, ps, rl, vl, rn, callback) {
    let gameParam = {
      cr: UTF8ToString(cr),
      pn: UTF8ToString(pn),
      ps: UTF8ToString(ps),
      rl: rl,
      vl: vl,
      rn: UTF8ToString(rn)
    };
    window.chSDK.d('JSUpdateRole', gameParam);
    window.chSDK.heartBeat(gameParam).then((data) => {
      window.chSDK.d('JSUpdateRole then', data);
      data.call_type = "updaterole";
      chdynCall(data, callback);
    });
  },

  JSPay: function (co, cppn, ge, nu, oa, pidf, callback) {
    let gameParam = {
      co: UTF8ToString(co),
      cppn: UTF8ToString(cppn),
      ge: UTF8ToString(ge),
      nu: UTF8ToString(nu),
      oa: oa,
      pidf: UTF8ToString(pidf)
    };
    window.chSDK.d('JSPay', gameParam);
    window.chSDK.order(gameParam).then((data) => {
      window.chSDK.d('JSPay then', data);
      data.call_type = "pay";
      chdynCall(data, callback);
    });
  },

  JSLogout: function (callback) {
    window.chSDK.d('JSLogout');
    window.chSDK.logOut().then((data) => {
      window.chSDK.d('JSLogout then', data);
      data.call_type = "logout";
      chdynCall(data, callback);
    });
  },

  JSShare: function (params) {
    let jsonParams = JSON.parse(UTF8ToString(params));
    chSDK.d('JSShare', jsonParams);
    chSDK["share"](jsonParams);
  },

  JSCommonFunction: function (funName, params, callback) {
    var strFunName = UTF8ToString(funName);
    var strParams = UTF8ToString(params);
    chSDK.d('JSCommonFunction', strFunName, strParams);

    if (strFunName == "showGameClubBtn") {
       const listener = function () {
        chSDK.d('gameclub click');
        var data = {
          "code":200,
          "msg":"club click",
          "call_type": "club_click"
        }       
        chdynCall(data, callback);
      };
      if (strParams == "" || strParams == null) {
        chSDK.showGameClubBtn(null, listener);
      } else {
        let jsonParams = JSON.parse(strParams);
        chSDK.showGameClubBtn(jsonParams, listener);
      }
      return;
    }

    if (strFunName == "onVoIPChatMembersChanged") {
       const listener = function (data) {
        chSDK.d('js onVoIPChatMembersChanged click', data);
        data.call_type = "onVoIPChatMembersChanged_click";
        chdynCall(data, callback);
      };
      chSDK.onVoIPChatMembersChanged(listener);
      return;
    }

    if (strFunName == "onVoIPChatSpeakersChanged") {
       const listener = function (data) {
        chSDK.d('js onVoIPChatSpeakersChanged click', data);
        data.call_type = "onVoIPChatSpeakersChanged_click";
        chdynCall(data, callback);
      };
      chSDK.onVoIPChatSpeakersChanged(listener);
      return;
    }

    if (strFunName == "onVoIPChatInterrupted") {
       const listener = function (data) {
        chSDK.d('js onVoIPChatInterrupted click', data);
        data.call_type = "onVoIPChatInterrupted_click";
        chdynCall(data, callback);
      };
      chSDK.onVoIPChatInterrupted(listener);
      return;
    }

    if (strFunName == "onShareInvitationToLiveRoom") {
      let shareConfig = null;
      if (strParams && strParams !== "") {
        try {
          shareConfig = JSON.parse(strParams);
        } catch (error) {
          chSDK.d('onShareInvitationToLiveRoom JSON.parse error', strParams, error);
        }
      }
      
      const onShareEvent = function() {
        chSDK.d('onShareInvitationToLiveRoom event triggered');
        var data = {
          "code": 200,
          "msg": "share invitation event triggered",
          "call_type": "onShareInvitationToLiveRoom_event"
        };
        chdynCall(data, callback);
      };
      
      chSDK.onShareInvitationToLiveRoom(shareConfig, onShareEvent);
      return;
    }

    if (strFunName == "showShareMenu") {
      const listener = function () {
        chSDK.d('share menu click');
        var data = {
          "code":200,
          "msg":"share click",
          "call_type": "share_click"
        }
        chdynCall(data, callback);
      };
      if (strParams == "" || strParams == null) {
        chSDK.showShareMenu(null, listener);
      } else {
        let jsonParams = JSON.parse(strParams);
        chSDK.showShareMenu(jsonParams, listener);
      }
      return;
    }

    if (strParams == "" || strParams == null) {
      chSDK[strFunName]().then((data) => {
        chSDK.d(strFunName, 'then', data);
        data.call_type = strFunName;
        chdynCall(data, callback);
      });
    } else {
      let jsonParams = undefined;
      try {
          jsonParams = JSON.parse(strParams);
      } catch (error) {
        chSDK.d('JSCommonFunction JSON.parse error', strParams, error);
        jsonParams = strParams;
      }
      chSDK[strFunName](jsonParams).then((data) => {
        chSDK.d(strFunName, 'then', data);
        data.call_type = strFunName;
        chdynCall(data, callback);
      });
    }
  },

  JSCommonFunctionSync: function (funName, params) {
    var strFunName = UTF8ToString(funName);
    var strParams = UTF8ToString(params);
    chSDK.d('JSCommonFunctionSync', strFunName, strParams);
    if (strParams == "" || strParams == null) {
      let rtn = chSDK[strFunName]();
      chSDK.d('JSCommonFunctionSync rtn', strFunName, rtn);
      if (rtn) {
        var returnStr = JSON.stringify(rtn);
        var bufferSize = lengthBytesUTF8(returnStr) + 1;
        var buffer = _malloc(bufferSize);
        stringToUTF8(returnStr, buffer, bufferSize);
        return [buffer];
      }
      return rtn;
    } else {
       let jsonParams = undefined;
       try {
         jsonParams = JSON.parse(strParams);
       } catch (error) {
         chSDK.d('JSCommonFunctionSync JSON.parse error', strParams, error);
         jsonParams = strParams;
       }
       let rtn = chSDK[strFunName](jsonParams);
       chSDK.d('JSCommonFunctionSync rtn2', strFunName, jsonParams, rtn);
       if (rtn) {
        var returnStr = JSON.stringify(rtn);
        var bufferSize = lengthBytesUTF8(returnStr) + 1;
        var buffer = _malloc(bufferSize);
        stringToUTF8(returnStr, buffer, bufferSize);
        return [buffer];
      }
      return rtn;
    }
  },
};

autoAddDeps(LibraryJsCallCs, '$chdynCall');
mergeInto(LibraryManager.library, LibraryJsCallCs);