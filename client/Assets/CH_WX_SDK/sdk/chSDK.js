import md5 from "./chMD5.js";
import { SDK } from "./index.js"
export default class chSDK {

  static txSdk;

  static default = {
    isHeart: 0,
    heartInterval: 1000 * 60 * 5,
    apid: 'wx89682f3d7e227113', //ios支付小程序appid，所有应用共用该参数值
    appkey: '', // 草花appkey
    bind_mobile: '',/* 绑定手机 */
    code: '',/* 微信登录结果 */
    dn: '',
    g: 0,
    gv: '1',
    idfa: '',
    mt: '',
    nw: '',
    ornu: '',
    ofid: '',// 微信小程序offerID，安卓端请求微信支付
    pweid: 32, // 支付小程序草花ID
    sysv: '',/* 操作系统及版本 */
    v: '3.0.11',/* sdk版本号 */
    sdktime: '202610301800',/* sdk开发时间戳 */
    sdktype: 'wx',/* 区分sdk类型 */
    weid: 0,/* 草花微信小程序wechatID */
    plfoid: 0,
    paylock: 0,
    payCheckCount: 0,
    payCheckCountInterval: 0,
    lastHeartTime: 0,
    lastPayCheckTime: 0,
    wxversion: '',//微信基础库版本号, 广告组件要求(小游戏端要求 >= 2.0.4， 小程序端要求 >= 2.6.0)
    wt: ''
  }

  // 初始化接口返回的参数
  static chInitData = {}

  // 草花登录接口返回结果
  static chLoginData = {}

  // 研发entergame接口传入的参数
  static cpGameData = {}

  // 草花entergame接口获取的参数
  static chGameData = {}

  // 研发支付接口传入的参数
  static cpPayData = {}

  static cpConfig = { debug: 1 }

  static setCPConfig(config) {
    chSDK.d('setCPConfig', config);
    if (config && JSON.stringify(config) != '{}') {
      chSDK.cpConfig = config;
    }
  }

  static setWasmToken(wt) {
    chSDK.default.wt = wt || '';
  }

  static ydGetToken(opid, unid) {
    if (!GameGlobal.pt) {
      chSDK.e('YdProtector', 'error');
      // GameGlobal.pt = createProtector({
      //   productId: 'YD00415320658564',
      //   timeout: 6000
      // });
    } else {
      chSDK.d('YdProtector', 'ydGetToken', opid, unid);
      GameGlobal.pt.getToken({ openid: opid, unionid: unid }).then(result => {
        chSDK.d('YdProtector', 'getToken result', result);
        if (result.code === 200) { // 正常情况
          // result.token
        }
        if (result.code === 201) { // 离线模式
        }
        if (result.token) {
          let d = {
            ydtok: result.token,
            ui: opid
          }
          chSDK.request({ url: 'wechat/riskCheck', data: d }).then((data) => {
            chSDK.d('YdProtector', 'riskCheck', data, data.data);
            if (data.data && data.data.behaviorType && data.data.behaviorType != 0) {
              chSDK.handleRisk()
            }
          })
        }
      })
    }
  }

  static handleRisk() {
    wx.showModal({
      title: '检测到异常行为',
      content: '请退出游戏或联系客服',
      cancelText: '退出',
      confirmText: '联系客服',
      success: res => {
        if (res.confirm) {
          chSDK.customer().then(() => {
            setTimeout(() => {
              wx.exitMiniProgram({
                complete: () => {
                  chSDK.d('exitMiniProgram')
                }
              })
            }, 1000);
          })
        } else {
          wx.exitMiniProgram({
            complete: () => {
              chSDK.d('exitMiniProgram')
            }
          })
        }
      },
      fail: () => {
        wx.exitMiniProgram({
          complete: () => {
            chSDK.d('exitMiniProgram')
          }
        })
      }
    })
  }

  static canUserRcmd() {
    chSDK.e('canUserRcmd');
    const sdkVersion = wx.getSystemInfoSync().SDKVersion
    if (chSDK.compareVersion(sdkVersion, '3.8.0') >= 0) {
      return 1
    }
    chSDK.e('initRcmdPage not available');
    return 0
  }

  static initRcmdPage() {
    return new Promise((resolve, reject) => {
      if (!wx.createPageManager) {
        chSDK.e('initRcmdPage not available');
        reject()
        return
      }
      if (chSDK.rcmdPager) {
        chSDK.e('initRcmdPage 推荐组件已初始化');
        resolve()
        return
      }
      chSDK.d('initRcmdPage createPageManager');
      chSDK.rcmdPager = wx.createPageManager();
      chSDK.d('initRcmdPage load', chSDK.rcmdPager);
      if (chSDK.rcmdPager) {
        try {
          chSDK.rcmdPager.load({
            openlink: 'TWFRCqV5WeM2AkMXhKwJ03MhfPOieJfAsvXKUbWvQFQtLyyA5etMPabBehga950uzfZcH3Vi3QeEh41xRGEVFw'
          }).then((data) => {
            chSDK.d('initRcmdPage load then', data);
            resolve();
          }).catch((e) => {
            chSDK.e('initRcmdPage load fail', e);
            chSDK.rcmdPager = null;
            reject();
          });
        } catch (e) {
          chSDK.e('initRcmdPage load fail2', e);
          chSDK.rcmdPager = null;
          reject();
        }
      } else {
        chSDK.e('initRcmdPage load fail3');
        reject();
      }
    })
  }

  static showRcmdPage() {
    if (!chSDK.rcmdPager) {
      chSDK.d('showRcmdPage initRcmdPage');
      chSDK.initRcmdPage().then(() => {
        if (chSDK.rcmdPager) {
          chSDK.showRcmdPageInternal();
        }
      });
    } else {
      chSDK.showRcmdPageInternal();
    }
  }

  static showRcmdPageInternal() {
    chSDK.d('showRcmdPageInternal');
    try {
      chSDK.rcmdPager.show().then((data) => {
        chSDK.d('showRcmdPageInternal show then', data);
      }).catch((e) => {
        chSDK.e('showRcmdPageInternal show catch', e);
      });
    } catch (e) {
      chSDK.e('showRcmdPageInternal show catch2', e);
    }
  }

  static initTXSDK(config) {
    chSDK.d('initTXSDK', config);
    if (chSDK.txSdk) {
      chSDK.e('initTXSDK', '不允许重复广告初始化');
      return;
    }
    SDK.setDebug(true);
    chSDK.txSdk = new SDK(config);
  }

  static trackByTX(params) {
    chSDK.d('trackByTX', params);
    if (chSDK.txSdk) {
      if (params) {
        if (params.params) {
          let jsonObject = JSON.parse(params.params);
          chSDK.txSdk.track(params.type, jsonObject);
          chSDK.d('trackByTX1', params.type, jsonObject);
        } else {
          chSDK.txSdk.track(params.type);
          chSDK.d('trackByTX2', params.type);
        }
      }
    }
  }

  static trackByTXInternal(type, params) {
    chSDK.d('trackByTXInternal', type, params);
    if (chSDK.txSdk) {
      if (params) {
        chSDK.txSdk.track(type, params);
      } else {
        chSDK.txSdk.track(type)
      }
    }
  }

  static sdkInit(params) {
    chSDK.d('sdkInit', params);

    // 初始化腾讯广告sdk
    // chSDK.initTXSDK({
    //   // 数据源ID，数字，必填
    //   user_action_set_id: 1207327012,
    //   // 加密key，必填
    //   secret_key: 'ef066e38f242ec1c77e832dbaaf44d6c',
    //   // 微信小游戏APPID，wx开头，必填
    //   appid: 'wx5d08f8487e0c15c4'
    // })

    chSDK.default.g = params.appID;
    chSDK.default.weid = params.wechatID;
    chSDK.default.appkey = params.appKey;
    chSDK.default.ofid = params.offerID;

    if (params.gv) {
      chSDK.default.gv = params.gv;
    }

    chSDK.setSystemInfo();
    chSDK.setInitStatus();

    return new Promise((resolve, rej) => {
      var cpres = {
        code: 200,
        msg: '成功'
      };
      resolve(cpres);
    });
  }

  static setSystemInfo() {
    var sys = wx.getSystemInfoSync();
    chSDK.default.wxversion = sys.version + '_' + sys.SDKVersion;
    chSDK.default.sysv = sys.system;//鸿蒙： OpenHarmonyOS 6.1.0
    chSDK.default.mt = sys.model; // 鸿蒙：ALN-AL00
    if (String(sys.system).toLowerCase().includes('ios') || String(sys.system).includes('macOS')) {
      chSDK.d('ios系统', sys.system);
      chSDK.default.plfoid = 2;
    } else if (String(sys.system).toLowerCase().includes('android')) {
      chSDK.d('android系统', sys.system);
      chSDK.default.plfoid = 1;
    } else {
      chSDK.d('其他系统', sys.system); //鸿蒙： OpenHarmonyOS 6.1.0
      chSDK.default.plfoid = 1;
    }

    chSDK.d('sdkInit', 'wxversion', chSDK.default.wxversion, 'sysv', chSDK.default.sysv, 'model', chSDK.default.mt, sys.platform);// sys.platform: ohos

    // 处理设备号
    let deviceNo = chSDK.getStorageSync('ch_device_no');
    if (deviceNo && deviceNo != '') {
      chSDK.default.dn = deviceNo;
      chSDK.default.idfa = deviceNo;
    } else {
      var dn = md5.hexMD5(sys.SDKVersion + '' + sys.brand + sys.language + sys.model + sys.system + sys.version + String((new Date()).getTime()));
      deviceNo = dn.substr(16);
      chSDK.default.dn = deviceNo;
      chSDK.default.idfa = deviceNo;
      chSDK.d('第一次生成设备号', chSDK.default.dn);
      chSDK.setStorageSync('ch_device_no', deviceNo);
    }

    wx.getNetworkType({
      success(res) {
        chSDK.d('当前网络', res.networkType);
        chSDK.default.nw = res.networkType;
      }
    });
  }

  static setInitStatus() {
    chSDK.request({ url: 'wechat/init' }).then((res) => {
      if (res.code == 200) {
        chSDK.chInitData = res.data;
        if (res.data.show_game_club == 1) {
          // 显示游戏圈
          // chSDK.showGameClubBtn();
        }
        if (res.data.show_share_menu == 1) {
          // 显示菜单分享按钮
          // chSDK.showShareMenu();
        }
        if (res.data.show_pop == 1) {
          chSDK.chShowPop = 1;
        }
      }
    });

    wx.onAddToFavorites(() => {
      chSDK.d('onAddToFavorites');
      if (chSDK.txSdk) {
        chSDK.txSdk.onAddToWishlist()
      }
    });

    // 监听小游戏回到前台，立即检查一次是否有由于支付跳转导致积压的订单
    wx.onShow(() => {
        chSDK.d('Global onShow');
        // 只有当有待处理订单时才去请求，节省资源
        const pending = chSDK.getStorageSync('pendingOrders') || [];
        if (pending.length > 0) {
            chSDK.d('Global onShow', '触发补单检查');
            chSDK.intervalCheck();
        }
    });
  }

  static isLogined() {
    return JSON.stringify(chSDK.chLoginData) != "{}" && chSDK.chLoginData.ui;
  }

  static checkFriendGift() {
    chSDK.d('checkFriendGift');
    return new Promise((resolve, reject) => {
      if (!chSDK.isLogined()) {
        chSDK.d('checkFriendGift', '未登录');
        var cpres = {
          code: 201,
          msg: '未登录',
          count: 0
        }
        resolve(cpres);
        return;
      }
      wx.getUserInteractiveStorage({
        keyList: ['1'],
        success: ({encryptedData, iv}) => {
          chSDK.d('checkFriendGift', 'getUserInteractiveStorage success', encryptedData, iv);
          let d = {
            enda: encryptedData,
            iv: iv
          };
          chSDK.request({ url: 'wechat/userInteractiveData', data: d }).then((data) => {
            chSDK.d('checkFriendGift', 'decrypt userInteractiveData', data);
            if (data.code == 200 && data.data && data.data.kv_list) {
              // 解析kv_list中的value，转换为数字
              let giftCount = 0;
              if (data.data.kv_list.length > 0 && data.data.kv_list[0].value) {
                giftCount = parseInt(data.data.kv_list[0].value) || 0;
              }
              let ret = {
                code: 200,
                msg: '成功',
                count: giftCount,
                data: data.data // 保留原始数据
              };
              resolve(ret);
            } else {
              let ret = {
                code: 201,
                msg: '处理失败',
                count: 0
              };
              resolve(ret);
            }
          }).catch((error) => {
            chSDK.e('checkFriendGift', 'request error', error);
            let ret = {
              code: 201,
              msg: '网络请求失败',
              count: 0
            };
            resolve(ret);
          });
        },
        fail: (res) => {
          chSDK.d('checkFriendGift', 'getUserInteractiveStorage fail', res);
          let ret = {
            code: 201,
            msg: '获取数据失败',
            count: 0
          };
          resolve(ret);
        }
      })
    })
  }

  static getFriendGiftCount() {
    chSDK.d('getFriendGiftCount');
    return new Promise((resolve, rej) => {
      if (!chSDK.isLogined()) {
        chSDK.d('getFriendGiftCount', '未登录');
         var cpres = {
          code: 201,
          msg: '未登录',
          count: 0
        }
        resolve(cpres);
        return;
      }
      wx.getUserInteractiveStorage({
        keyList: ['1'],
        success: ({encryptedData, iv}) => {
          chSDK.d('getFriendGiftCount', 'getUserInteractiveStorage success', encryptedData, iv);
          let d = {
            enda: encryptedData,
            iv: iv
          };
          chSDK.request({ url: 'wechat/decrypt', data: d }).then((data) => {
            chSDK.d('getFriendGiftCount', 'decrypt userInteractiveData', data);
            if (data.code == 200 && data.data && data.data.kv_list) {
              // 解析kv_list中的value，转换为数字
              let giftCount = 0;
              if (data.data.kv_list.length > 0 && data.data.kv_list[0].value) {
                giftCount = parseInt(data.data.kv_list[0].value) || 0;
              }
              let ret = {
                code: 200,
                msg: '成功',
                count: giftCount,
                data: data.data // 保留原始数据以备需要
              };
              resolve(ret);
            } else {
              let ret = {
                code: 201,
                msg: '解密失败',
                count: 0
              };
              resolve(ret);
            }
          });
        },
        fail: (res) => {
          chSDK.d('getFriendGiftCount', 'getUserInteractiveStorage fail', res);
          let ret = {
            code: 201,
            msg: '获取数据失败',
            count: 0
          };
          resolve(ret);
        }
      })
    })
  }

  /* 登录 */
  static login() {
    chSDK.d('login');
    if (!chSDK.default.appkey || chSDK.default.appkey == '') {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用sdkInit接口,并传入正确的参数'
        }
        resolve(cpres);
      });
    }

    if (chSDK.isLogined()) {
      chSDK.e('已经登录成过了');
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 200,
          msg: '成功',
          ui: parseInt(chSDK.chLoginData.ui),
          un: chSDK.chLoginData.un,
          t: chSDK.chLoginData.t,
          openId: chSDK.chLoginData.opid,
          isreg: chSDK.chLoginData.isreg,
          bind_mobile: chSDK.default.bind_mobile
        }
        resolve(cpres);
      });
    }

    wx.showLoading({ title: '处理中' });
    return new Promise((resolve, rej) => {
      chSDK.chlogin().then((data) => {
        wx.hideLoading();
        resolve(data);
      });
    });
  }

  /* 登录流程 */
  static chlogin() {
    chSDK.d('chlogin');
    return new Promise((resolve, rej) => {
      wx.login({
        success(res) {
          chSDK.d('chlogin', 'wx.login success', res);
          if (res.code) {
            chSDK.default.code = res.code;

            var data = wx.getEnterOptionsSync();
            var queryData = wx.getLaunchOptionsSync();

            let path = '';
            if (data) {
              path = JSON.stringify(data.query);
              if (path == '{}') {
                path = '';
              }
            }

            let query = '';
            if (queryData) {
              query = JSON.stringify(queryData.query);
              if (query == '{}') {
                query = '';
              }
            }

            var ch_login_param = {
              code: chSDK.default.code,
              idfa: chSDK.default.idfa,
              mt: chSDK.default.mt,
              nw: chSDK.default.nw,
              path: path,
              query: query,
              sysv: chSDK.default.sysv
            }
            chSDK.request({ url: 'wechat/login', data: ch_login_param }).then((data) => {
              const ret = data;
              if (ret.code == 200) {
                chSDK.default.bind_mobile = ret.data.bind_mobile;
                chSDK.chLoginData = { t: ret.data.token, ui: ret.data.userid, un: ret.data.username, opid: ret.data.opid, isreg: ret.data.isRegister };
                chSDK.d('login', 'chLoginData', chSDK.chLoginData);

                let isReg = ret.data.isRegister
                let isReactiveUser = ret.data.isSleepAwake
                let unid = ret.data.unid
                chSDK.ydGetToken(ret.data.opid, unid)
                if (chSDK.txSdk) {
                  chSDK.txSdk.setOpenId(ret.data.opid)
                  if (isReg) {
                    chSDK.txSdk.onRegister()
                  }
                  if (isReactiveUser) {
                    chSDK.trackByTXInternal('RE_ACTIVE', { backFlowDay: ret.data.sleepAwakeDay })
                  }
                }

                var cpres = {
                  code: 200,
                  msg: '成功',
                  ui: parseInt(chSDK.chLoginData.ui),
                  un: chSDK.chLoginData.un,
                  t: chSDK.chLoginData.t,
                  openId: chSDK.chLoginData.opid,
                  isreg: chSDK.chLoginData.isreg,
                  bind_mobile: chSDK.default.bind_mobile
                }
                resolve(cpres);
              } else {
                resolve(ret);
              }
            })
          } else {
            var cpres = {
              code: 201,
              msg: '登录失败(02)'
            }
            chSDK.postElkLog('loginFail', 'login_fail_02_' + JSON.stringify(res));
            resolve(cpres);
          }
        },
        fail(res) {
          chSDK.e('login', 'fail', res);
          let msg = '登录失败(01)';
          if (res) {
            msg += res.errMsg;
          }
          var cpres = {
            code: 201,
            msg: msg
          }
          chSDK.postElkLog('loginFail', 'login_fail_01_' + JSON.stringify(res));
          resolve(cpres);
        }
      })
    })
  }

  static logOut() {
    chSDK.d('logOut');

    chSDK.chLoginData = {};
    chSDK.chGameData = {};
    chSDK.cpGameData = {};
    chSDK.cpPayData = {};
    chSDK.default.bind_mobile = '';

    if (chSDK.default.isHeart != 0) {
      clearInterval(chSDK.default.isHeart);
      chSDK.d('logOut', '停用心跳');
      chSDK.default.isHeart = 0;
    }

    // if (chSDK.default.payCheckCountInterval != 0) {
    //   clearInterval(chSDK.default.payCheckCountInterval);
    //   chSDK.d('logOut', '停用订单检查');
    //   chSDK.default.payCheckCountInterval = 0;
    // }

    return new Promise((resolve, rej) => {
      var cpres = {
        code: 200,
        msg: '成功'
      }
      resolve(cpres);
    });
  }

  // 避免cp短时间重复调用，设置时间值
  static checkBindPhone() {
    chSDK.d('checkBindPhone');

    let curTime = new Date().getTime();
    if (curTime < chSDK.lastcheckPhoneTime) {
      chSDK.lastcheckPhoneTime = 0;
    }
    if (chSDK.lastcheckPhoneTime > 0 && curTime - chSDK.lastcheckPhoneTime < 60000) {
      chSDK.e('checkBindPhone', 'in post time interval');
      return;
    }

    chSDK.lastcheckPhoneTime = curTime;

    const result = Object.assign({}, chSDK.cpGameData, chSDK.chGameData);
    chSDK.request({ url: 'wechat/pop', data: result }).then((ret) => {
      if (ret.code == 200) {
        let popList = ret.data.popList;
        chSDK.bindDialogTitle = ret.data.title;
        if (popList && popList instanceof Array) {
          for (let i = 0; i < popList.length; i++) {
            let pop = popList[i];
            if (pop.popType == '2') {
              chSDK.bindPhoneData = pop;
              // pop.delay = 0;
              if (pop.delay > 0) {
                setTimeout(() => {
                  chSDK.showBindPhoneDialog(1);
                }, pop.delay * 1000);
                chSDK.d('checkBindPhone', '延迟', pop.delay);
              } else {
                chSDK.showBindPhoneDialog(1);
              }
            }
          }
        }
      }
    });
  }

  static showBindPhoneDialog(popEvent) {
    chSDK.d('showBindPhoneDialog');
    if (popEvent == 1) {
      chSDK.popEvent(1, chSDK.bindPhoneData.popID, chSDK.bindPhoneData.popType);
    }

    let title = '绑定手机号\r\n用于发放实物奖励时联系您.';
    if (chSDK.bindDialogTitle) {
      title = chSDK.bindDialogTitle;
    }

    wx.showModal({
      title: title,
      editable: true,
      placeholderText: '请输入手机号',
      content: '',
      success: res => {
        if (res.confirm) {
          let phoneNum = res.content;
          if (phoneNum && phoneNum != '') {
            chSDK.sendCode(phoneNum);
          } else {
            chSDK.showBindPhoneDialog(0);
          }
        }
      }
    });
  }

  static sendCode(phoneNum) {
    let d = {
      mobi: phoneNum
    };
    const result = Object.assign({}, chSDK.cpGameData, chSDK.chGameData, d);
    chSDK.request({ url: 'wechat/sendCode', data: result }).then((ret) => {
      if (ret.code == 200) {
        wx.showModal({
          title: '请输入验证码\r\n' + '已发送至手机号:' + phoneNum,
          editable: true,
          placeholderText: '请输入验证码',
          content: '',
          confirmText: '绑定',
          success: res => {
            if (res.confirm) {
              let code = res.content;
              if (code && code != '') {
                chSDK.bindPhone(phoneNum, code);
              } else {
                wx.showToast({
                  title: '输入为空',
                  icon: 'error',
                  duration: 2000
                });
              }
            }
          }
        });
      } else {
        let errMsg = '发送验证码失败'
        if (ret.msg) {
          errMsg = '发送验证码失败(' + ret.msg + ')'
        }
        wx.showToast({
          title: errMsg,
          icon: 'error',
          duration: 2000
        });
        setTimeout(() => {
          chSDK.showBindPhoneDialog(0);
        }, 2100);
      }
    });
  }

  static bindPhone(phoneNum, code) {
    let d = {
      mobi: phoneNum,
      code: code,
      popid: chSDK.bindPhoneData.popID,
      popty: chSDK.bindPhoneData.popType
    };
    const result = Object.assign({}, chSDK.cpGameData, chSDK.chGameData, d);
    chSDK.request({ url: 'wechat/authCode', data: result }).then((ret) => {
      if (ret.code == 200) {
        wx.showToast({
          title: '绑定成功',
          icon: 'success',
          duration: 2000
        });
      } else {
        wx.showToast({
          title: '绑定失败',
          icon: 'error',
          duration: 2000
        });
      }
    });
  }

  static popEvent(evt, evid, poty) {
    let d = {
      evt: evt,
      evid: evid,
      poty: poty
    };
    const result = Object.assign({}, chSDK.cpGameData, d);
    chSDK.request({ url: 'wechat/userEvent', data: result });
  }

  /* 新增广告点击接口,由研发进行调用，传参事件名称 */
  // 广告完播 | WatchAdFinish | 广告完整播放结束后调用 |
  // 广告曝光 | AdExposure | 每次广告展示后调用 |
  // 广告点击 | AdClick | 用户点击广告后调用 |
  static adEvent(eventName) {
    chSDK.d('adEvent', eventName);
    return new Promise((resolve, rej) => {
      let d = {
        adev: eventName,
        chroid: chSDK.chGameData.ri,
        chseid: chSDK.chGameData.si
      };
      let data = Object.assign({}, chSDK.cpGameData, d);
      chSDK.request({
        url: 'wechat/adEvent', data: data
      }).then((data) => {
        resolve(data);
      })
    })
  }

  static enterGame(params) {
    chSDK.d('enterGame', params);

    if (chSDK.default.isHeart != 0) {
      clearInterval(chSDK.default.isHeart);
      chSDK.d('enterGame', '停用心跳');
      chSDK.default.isHeart = 0;
    }

    if (!chSDK.isLogined()) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用登录接口'
        }
        resolve(cpres);
      });
    }

    chSDK.cpGameData = params;
    chSDK.d('enterGame', 'cpGameData', chSDK.cpGameData);

    return new Promise((resolve, rej) => {
      let d = {
        idfa: chSDK.default.idfa,
        mt: chSDK.default.mt,
        nw: chSDK.default.nw,
        sysv: chSDK.default.sysv
      };
      const result = Object.assign({}, chSDK.cpGameData, d);
      chSDK.request({ url: 'wechat/enterGame', data: result }).then((data) => {
        const ret = data;
        if (ret.code == 200) {
          chSDK.chGameData = { ri: ret.data.role_id, si: ret.data.server_id, ssid: ret.data.session_id };
          chSDK.d('enterGame', 'chGameData', chSDK.chGameData);

          chSDK.checkGameHeart();
          let isCreateRole = ret.data.create_role;
          if (isCreateRole) {
            if (chSDK.txSdk) {
              chSDK.txSdk.onCreateRole(chSDK.cpGameData.rn)
              chSDK.d('txsdk', 'onCreateRole', chSDK.cpGameData.rn);
            }
          }

          var cpres = {
            code: 200,
            msg: '成功',
            ri: parseInt(chSDK.chGameData.ri),
            si: parseInt(chSDK.chGameData.si),
            pd: ret.data.pd
          }
          resolve(cpres);
        } else {
          var cpres = {
            code: ret.code,
            msg: ret.msg,
            ri: 0,
            si: 0
          }
          resolve(cpres);
        }
      })
    })
  }

  static checkGameHeart() {
    chSDK.d('checkGameHeart', chSDK.default.isHeart, chSDK.chShowPop);

    if (chSDK.chShowPop == 1) {
      var sys = wx.getSystemInfoSync();
      if (String(sys.platform).includes('windows') || String(sys.platform).includes('mac')) {
        chSDK.e('pc端不设置手绑');
      } else {
        chSDK.checkBindPhone();
      }
    }
    if (chSDK.default.isHeart == 0) {
      chSDK.default.isHeart = setInterval(function () {
        chSDK.sendGameHeart();
        chSDK.intervalCheck();
      }, chSDK.default.heartInterval);
      chSDK.d('checkGameHeart', 'isHeart', chSDK.default.isHeart);
      chSDK.sendGameHeart();
      chSDK.intervalCheck();
    }
  }

  static sendGameHeart() {
    const now = Date.now();
    if (chSDK.default.lastHeartTime > 0 && now - chSDK.default.lastHeartTime < 3000) {
      chSDK.d('sendGameHeart 短时间重复调用');
      return;
    }
    chSDK.default.lastHeartTime = now;
    let d = {
      idfa: chSDK.default.idfa,
      mt: chSDK.default.mt,
      nw: chSDK.default.nw,
      sysv: chSDK.default.sysv,
    };
    const result = Object.assign({}, chSDK.cpGameData, chSDK.chGameData, d);
    chSDK.request({ url: 'wechat/gameHeart', data: result });
  }

  // 不需要登录信息该接口也可以请求成功，不过流程上是cp在进入游戏后拿到返回的pd进行处理后再进行调用
  static userEvent(params) {
    chSDK.d('userEvent', params);
    // evt:事件类型
    // evid:事件ID
    return new Promise((resolve, rej) => {
      let d = {
        idfa: chSDK.default.idfa,
        mt: chSDK.default.mt,
        nw: chSDK.default.nw,
        sysv: chSDK.default.sysv,
        evt: params.evt,
        evid: params.evid
      }
      const result = Object.assign({}, chSDK.cpGameData, d);
      chSDK.request({ url: 'wechat/userEvent', data: result }).then((data) => {
        resolve(data);
      })
    })
  }

  static navigateToMiniProgram(params) {
    chSDK.d('navigateToMiniProgram', params);
    let appId = params.wx_app_id;
    let path = params.wx_path || '';
    let query = params.wx_query || '';
    if (query && query.length > 0) {
      const sep = path.indexOf('?') >= 0 ? '&' : '?';
      path = path + sep + query;
    }
    if (!appId) {
      return new Promise((resolve, rej) => {
        resolve({ code: 400, msg: '缺少appId' });
      });
    }
    return new Promise((resolve, rej) => {
      wx.navigateToMiniProgram({
        appId: appId,
        path: path,
        extraData: params.extraData || {},
        envVersion: params.envVersion || 'release',
        success(res) {
          resolve({ code: 200, msg: '打开成功', data: res });
        },
        fail(err) {
          resolve({ code: 500, msg: '打开失败', data: err });
        }
      });
    });
  }

  static heartBeat(params) {
    chSDK.d('heartBeat', params);

    if (!chSDK.isLogined()) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用登录接口'
        }
        resolve(cpres);
      });
    }

    if (JSON.stringify(chSDK.chGameData) == "{}" || !chSDK.chGameData.si) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用进入游戏接口并执行成功'
        }
        resolve(cpres);
      });
    }

    chSDK.d('heartBeat', '更新cpGameData前', chSDK.cpGameData);

    if (params) {
      if (params.cr) {
        chSDK.cpGameData.cr = params.cr;
      }
      if (params.pn) {
        chSDK.cpGameData.pn = params.pn;
      }
      if (params.ps) {
        chSDK.cpGameData.ps = params.ps;
      }
      if (params.rl) {
        chSDK.cpGameData.rl = params.rl;
        if (chSDK.txSdk) {
          chSDK.txSdk.track('UPDATE_LEVEL', { level: params.rl })
          chSDK.d('txsdk', 'UPDATE_LEVEL', params.rl);
        }
      }
      if (params.vl) {
        chSDK.cpGameData.vl = params.vl;
      }
      if (params.rn) {
        chSDK.cpGameData.rn = params.rn;
      }
    }
    chSDK.d('heartBeat', '更新cpGameData后', chSDK.cpGameData);

    return new Promise((resolve, rej) => {
      var cpres = {
        code: 200,
        msg: '更新角色信息',
      }
      resolve(cpres);
    })
  }

  /* 检测 session_key */
  static checkWxSession(data) {
    chSDK.d('checkWxSession', data);

    return new Promise((resolve, rej) => {
      wx.checkSession({
        success(res) {
          chSDK.d('checkWxSession', 'success', res);
          // session_key 未过期，并且在本生命周期一直有效
          resolve(data);
        },
        fail(res) {
          chSDK.e('checkWxSession', 'fail', res);
          // session_key 已经失效，需要重新执行登录流程
          chSDK.postElkLog('checkSession', res);
          chSDK.chlogin().then((loginData) => {
            resolve(data);
          });
        }
      });
    });
  }

  static isQuerying = false;

  // https://gravityengine.feishu.cn/wiki/L9JHwNcDfiDVfbkqpkmc1Pzknnf
  static intervalCheck() {
    if (chSDK.isQuerying) {
      chSDK.d('intervalCheck', '上一次查询未结束，跳过本次');
      return;
    }
    const pendingSnapshot = chSDK.getStorageSync('pendingOrders') || [];
    chSDK.d('intervalCheck', '开始检查', pendingSnapshot);

    if (pendingSnapshot.length === 0) {
      chSDK.d('intervalCheck', '无待检查订单');
      if (chSDK.default.payCheckCountInterval != 0) {
        clearInterval(chSDK.default.payCheckCountInterval);
        chSDK.default.payCheckCountInterval = 0;
        chSDK.d('intervalCheck', '停用订单检查');
      }
      return;
    }

    const now = Date.now();
    if (chSDK.default.lastPayCheckTime > 0 && now - chSDK.default.lastPayCheckTime < 1500) {
      chSDK.e('intervalCheck 短时间重复调用');
      return;
    }
    
    // 加锁
    chSDK.isQuerying = true;
    chSDK.default.lastPayCheckTime = now;
    chSDK.default.payCheckCount = chSDK.default.payCheckCount + 1;

    chSDK.queryOrderStatus(pendingSnapshot).then(results => {
      chSDK.isQuerying = false;
      if (!results) {
        return;
      }

      // 3. 收集需要移除的订单号（已支付 或 超时）
      const ordersToRemove = new Set();
      
      results.forEach(item => {
        if (item.stau == "1" || item.stau == 1) {
          // --- 已支付 ---
          ordersToRemove.add(item.orno);
          chSDK.d('intervalCheck', '已支付，准备移除', item.orno);
          
          if (chSDK.txSdk) {
            // 单位分
            chSDK.txSdk.onPurchase(item.oamt)
            chSDK.d('txsdk', 'onPurchase', item.oamt);
          }
        } else if (item.stau == "2" || item.stau == 2) {
          // --- 已超时/取消 ---
          ordersToRemove.add(item.orno);
          chSDK.d('intervalCheck', '已超时，准备移除', item.orno);
        }
      });

      // =========================================================
      // 【核心修复】: 再次读取最新的 Storage，防止覆盖网络请求期间新加入的订单
      // =========================================================
      const currentStorage = chSDK.getStorageSync('pendingOrders') || [];
      
      // 只保留：(不在移除列表中的订单)
      const newStorage = currentStorage.filter(orno => !ordersToRemove.has(orno));
      
      chSDK.d('intervalCheck', '更新缓存', '原:', currentStorage, '移除:', Array.from(ordersToRemove), '新:', newStorage);
      chSDK.setStorageSync('pendingOrders', newStorage);

    }).catch(err => {
      chSDK.e('intervalCheck', '批量查询失败', err);
      chSDK.isQuerying = false;
    });
  }
  
  static addInCheckList(ornu) {
    const pending = chSDK.getStorageSync('pendingOrders') || [];
    chSDK.d('addInCheckList pendingOrders', pending);

    if (pending.includes(ornu)) { // 检查订单号是否已存在
      chSDK.d('addInCheckList', '订单已存在无需重复添加', ornu);
    } else {
      pending.push(ornu);
    }

    if (pending.length > 20) {
      chSDK.d('addInCheckList', '超过20个删除最早订单');
      pending.shift();
    }
    chSDK.d('addInCheckList', '已加入待检查列表', ornu, pending);

    chSDK.setStorageSync('pendingOrders', pending);

    chSDK.default.payCheckCount = 0;

    chSDK.d('addInCheckList', '检查器是否启动', chSDK.default.payCheckCountInterval != 0);
    if (chSDK.default.payCheckCountInterval == 0) {
      chSDK.default.payCheckCountInterval = setInterval(function () {
        if (chSDK.default.payCheckCount > 18) {
          chSDK.d('addInCheckList', '检查超过18次');
          if (chSDK.default.payCheckCountInterval != 0) {
            clearInterval(chSDK.default.payCheckCountInterval);
            chSDK.d('addInCheckList', '停用订单检查');
            chSDK.default.payCheckCountInterval = 0;
          }
          return;
        }
        chSDK.d('addInCheckList', '定时检查', chSDK.default.payCheckCount);
        chSDK.intervalCheck();
      }, 10000);
      chSDK.d('addInCheckList', 'setInterval', chSDK.default.payCheckCountInterval);
    }
    setTimeout(() => {
        chSDK.intervalCheck();
    }, 0);
  }

  static queryOrderStatus(orderNumbers) {
    // 模拟查询接口，返回订单状态数组
    return new Promise((resolve) => {
      let d = {
        ornos: orderNumbers,
      }
      const result = Object.assign({}, chSDK.cpGameData, chSDK.cpPayData, d);
      chSDK.request({ url: 'wechat/ornos', data: result }).then((data) => {
        chSDK.d('queryOrderStatus', '查询结果', data);
        if (data.code == 200) {
          let list = data.data
          // 检查 results 是否为数组
          if (list && !Array.isArray(list)) {
            chSDK.e('intervalCheck', '批量查询结果不是数组', list);
            list = null;
          }
          resolve(list);
        } else {
          resolve(null);
        }
      });
    });
  };

  static iosPay(resolve) {
    chSDK.d('iosPay');

    var dp = {
      co: chSDK.cpPayData.co,
      cppn: chSDK.cpPayData.cppn,
      pn: chSDK.cpGameData.pn,
      rn: chSDK.cpGameData.rn,
      ornu: chSDK.default.ornu,
      oa: chSDK.cpPayData.oa,
      t: chSDK.chLoginData.t,
      g: chSDK.default.g,
      v: chSDK.default.v,
      dn: chSDK.default.dn,
      gv: chSDK.default.gv,
      ui: chSDK.chLoginData.ui,
      apid: chSDK.default.apid,
      pweid: chSDK.default.pweid,
      weid: chSDK.default.weid,
      opid: chSDK.chLoginData.opid
    };

    chSDK.d('iosPay', 'dp', dp);

    wx.showModal({
      title: '充值教程',
      content: '即将跳转官方【客服会话】充值,在客服会话中点击右下角图片即可获取充值链接',
      showCancel: false,
      confirmText: '客服充值',
      success() {
        wx.openCustomerServiceConversation({
          sessionFrom: encodeURIComponent(JSON.stringify(dp)),
          showMessageCard: true,
          sendMessageTitle: '支付请求已接收,充值链接3秒后生成，请等待',
          sendMessagePath: '',
          sendMessageImg: 'https://cdn-sdk-cos.caohua.com/public/ui/act/202210170909/images/box1.png?v=' + (new Date()).getTime(),
          complete(res) {
            chSDK.d('iosPay', 'wx.openCustomerServiceConversation', res);
            setTimeout(function () {
              chSDK.default.paylock = 0;
            }, 2000);
            var cpres = {
              code: 0,
              msg: res.errMsg,
              chorder: dp.ornu,
              oa: dp.oa
            }

            chSDK.addInCheckList(dp.ornu);
            resolve(cpres);
          }
        });
      },
      fail(res) {
        chSDK.e('iosPay', 'wx.showModal fail', res);
        setTimeout(function () {
          chSDK.default.paylock = 0;
        }, 2000);
        var cpres = {
          code: 201,
          msg: res.errMsg,
          chorder: dp.ornu,
          oa: dp.oa
        }
        resolve(cpres);
      }
    });
  }

  static setOnWxShowListener() {
    if (chSDK.isWxShowCheckTime < 1) {
      chSDK.e('setOnWxShowListener', '停用微信onShow监听');
      return;
    }

    chSDK.onWxShowState = 1;
    let tmpListener = chSDK.onShowListener;
    if (tmpListener != null) {
      chSDK.e('setOnWxShowListener offShow');
      wx.offShow(tmpListener);
    }

    chSDK.onShowListener = function (res) {
      chSDK.e('onShowListener', res);
      let tmpListener = chSDK.onShowListener;
      if (tmpListener != null) {
        chSDK.e('onShowListener offShow');
        wx.offShow(tmpListener);
        chSDK.onShowListener = null;
      }

      if (chSDK.onWxShowState == 1) {
        chSDK.e('onShowListener', '延迟' + chSDK.isWxShowCheckTime + '秒后开始检查');
        setTimeout(function () {
          if (chSDK.onWxShowState == 1) {
            chSDK.onWxShowState = 0;
            chSDK.wechatPayOnShow();
          } else {
            chSDK.e('onShowListener', '不需要延时检查补单2');
          }
        }, chSDK.isWxShowCheckTime * 1000);
      } else {
        chSDK.e('onShowListener', '不需要延时检查补单');
      }
    };
    wx.onShow(chSDK.onShowListener);
  }

  static androidPay(resolve) {
    chSDK.d('androidPay');
    chSDK.setOnWxShowListener();
    chSDK.addInCheckList(chSDK.default.ornu);
    if (chSDK.default.plfoid == 2) {
      setTimeout(function () {
        chSDK.default.paylock = 0;
      }, 2000);
    }

    wx.requestMidasPayment({
      mode: 'game',
      env: 0,
      offerId: chSDK.default.ofid,
      currencyType: 'CNY',
      // platform: 'android', 弃用
      buyQuantity: parseInt(chSDK.cpPayData.oa / 100) * 10,
      zoneId: '1',
      // outTradeNo: chSDK.default.ornu,
      success(res) {
        chSDK.d('androidPay', 'requestMidasPayment success', res);
        // if (chSDK.txSdk) {
        //   // 单位分
        //   chSDK.txSdk.onPurchase(chSDK.cpPayData.oa)
        //   chSDK.d('txsdk', 'onPurchase', chSDK.cpPayData.oa);
        // }
        chSDK.onWxShowState = 0;
        setTimeout(function () {
          chSDK.default.paylock = 0;
        }, 2000);
        chSDK.wechatPay().then((data) => {
          resolve(data);
        })
      },
      fail(res) {
        chSDK.e('androidPay', 'requestMidasPayment fail', res);
        chSDK.onWxShowState = 0;

        // iOS 设备，降级到客服支付方式
        if (chSDK.default.plfoid == 2 && (res.errCode != -2)) {
          chSDK.d('androidPay', 'iOS降级到客服支付');
          chSDK.iosPay(resolve);
          return;
        }

        setTimeout(function () {
          chSDK.default.paylock = 0;
        }, 2000);
        var cpres = {
          code: 0,
          msg: res.errMsg,
          chorder: chSDK.default.ornu,
          oa: chSDK.cpPayData.oa
        }
        resolve(cpres);
      }
    })
  }

  static wechatPayOnShow() {
    chSDK.d('wechatPayOnShow');
    let d = {
      amnu: chSDK.cpPayData.oa,
      ext: chSDK.cpPayData.ge,
      ofid: chSDK.default.ofid,
      ornu: chSDK.default.ornu,
      payv: 2,
      plfo: chSDK.default.plfoid == 2 ? 'ios' : 'android',
      prna: chSDK.cpPayData.cppn,
      zoid: '1'
    }
    const result = Object.assign({}, chSDK.cpGameData, chSDK.cpPayData, d);
    chSDK.request({ url: 'wechat/onShow', data: result }).then((data) => {
      chSDK.postElkLog('wechatOnShow', d);
    });
  }

  static wechatPay() {
    chSDK.d('wechatPay');

    return new Promise((resolve, rej) => {
      let d = {
        amnu: chSDK.cpPayData.oa,
        ext: chSDK.cpPayData.ge,
        ofid: chSDK.default.ofid,
        ornu: chSDK.default.ornu,
        payv: 2,
        plfo: chSDK.default.plfoid == 2 ? 'ios' : 'android',
        prna: chSDK.cpPayData.cppn,
        zoid: '1'
      }
      const result = Object.assign({}, chSDK.cpGameData, chSDK.cpPayData, d);
      chSDK.request({ url: 'pay/wechatPay', isPay: 1, data: result }).then((data) => {
        const ret = data;
        if (ret.code == 200) {
          var cpres = {
            code: 200,
            msg: '成功',
            chorder: chSDK.default.ornu,
            oa: chSDK.cpPayData.oa
          }
          resolve(cpres);
        } else {
          var cpres = {
            code: ret.code,
            msg: ret.msg,
            chorder: chSDK.default.ornu,
            oa: chSDK.cpPayData.oa
          }
          chSDK.postElkLog('wechatPay', cpres);
          resolve(cpres);
        }
      })
    })
  }

  static order(params) {
    chSDK.d('order', params);

    if (!chSDK.isLogined()) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用登录接口'
        }
        resolve(cpres);
      });
    }

    if (JSON.stringify(chSDK.chGameData) == "{}" || !chSDK.chGameData.si) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用进入游戏接口并执行成功'
        }
        resolve(cpres);
      });
    }

    if (chSDK.chInitData.switch == 1 && chSDK.default.plfoid == 2) {
      return new Promise((resolve, rej) => {
        chSDK.msg({ info: '暂未开通支付', code: 0 }).then(() => {
          var cpres = {
            code: 201,
            msg: '暂未开通支付',
            chorder: '',
            oa: 0
          }
          resolve(cpres);
        });
      });
    }

    if (chSDK.default.paylock == 1) {
      chSDK.e('order', '正在支付中,请在支付完成后发起支付');
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '正在支付中,请在支付完成后发起支付',
          chorder: '',
          oa: 0
        }
        resolve(cpres);
      });
    }

    chSDK.default.paylock = 1;

    chSDK.cpPayData = params;

    // 20260617 新增ios虚拟支付，
    // 原流程：pt=0，由服务端根据平台判定是 37（安卓）还是38（ios网页支付）
    // 问题：当走ios虚拟支付时（103），同时触发onshow兜底方案，则服务端会采用订单生成时的支付类型38，导致支付类型不符合实际情况
    return new Promise((resolve, rej) => {
      let d = {
        idfa: chSDK.default.idfa,
        pt: chSDK.default.plfoid == 2 ? '103' : '37',
        // 严格正整数表示客户端支持服务端返回的Android切客服支付协议
        pay_switch_version: '1'
      };

      // todo: 在pc端调试时出现过一次Object.assign丢失属性的情况，后面没有复现，待反复测试确认
      const result = Object.assign({}, chSDK.cpGameData, chSDK.chGameData, chSDK.cpPayData, d);

      wx.showLoading({ title: '处理中' });

      chSDK.request({ url: 'pay/order', isPay: 1, data: result }).then((data) => {
        return chSDK.checkWxSession(data);
      }).then((data) => {
        chSDK.d('order', 'then', data);
        wx.hideLoading();
        const ret = data;
        if (ret.code == 200) {
          chSDK.default.ornu = ret.data.sdk_orderno;
          chSDK.isWxShowCheckTime = ret.data.onShowFlag;
          if (parseInt(ret.data.force_customer_pay || 0) === 1) {
            chSDK.d('order', 'force_customer_pay', ret.data.force_customer_reason || '');
            chSDK.iosPay(resolve);
            return;
          }
          if (chSDK.default.plfoid == 2) {
            if (wx.checkIsSupportMidasPayment) {
              wx.checkIsSupportMidasPayment({
                success(res) {
                  chSDK.d('order', 'checkIsSupportMidasPayment success', res);
                  if (res.data && res.data.allow_pay) {
                    chSDK.androidPay(resolve);
                  } else {
                    chSDK.iosPay(resolve);
                  }
                },
                fail(err) {
                  chSDK.e('order', 'checkIsSupportMidasPayment fail', err);
                  chSDK.iosPay(resolve);
                }
              });
            } else {
              chSDK.e('order', 'checkIsSupportMidasPayment no exist');
              chSDK.iosPay(resolve);
            }
          } else {
            chSDK.androidPay(resolve);
          }
        } else {
          setTimeout(function () {
            chSDK.default.paylock = 0;
          }, 2000);
          var cpres = {
            code: ret.code,
            msg: ret.msg,
            chorder: '',
            oa: 0
          }
          resolve(cpres);
        }
      })
    })
  }

  static decryptWechatData(params) {
    chSDK.d('decryptWechatData',  params);
    return new Promise((resolve) => {
      if (!params.encryptedData || !params.iv) {
        let ret = {
          code: 201,
          msg: '参数错误：缺少加密数据或初始化向量'
        };
        resolve(ret);
        return;
      }

      let d = {
        enda: params.encryptedData,
        iv: params.iv
      };

      chSDK.request({ url: 'wechat/decrypt', data: d }).then((data) => {
        if (data.code == 200 && data.data) {
          let ret = {
            code: 200,
            msg: '成功',
            data: data.data
          };
          resolve(ret);
        } else {
          let ret = {
            code: 201,
            msg: '解密失败'
          };
          resolve(ret);
        }
      }).catch((error) => {
        chSDK.e('decryptWechatData', 'request error', error);
        let ret = {
          code: 201,
          msg: '网络请求失败'
        };
        resolve(ret);
      });
    });
  }

  static customer() {
    chSDK.d('customer');
    return new Promise((resolve, rej) => {
      wx.openCustomerServiceConversation({
        success(res) {
          chSDK.d('customer', 'openCustomerServiceConversation success', res);
          var ret = {
            code: 200,
            msg: '成功',
            data: res
          }
          resolve(ret);
        },
        fail(res) {
          chSDK.e('customer', 'openCustomerServiceConversation fail', res);
          var ret = {
            code: 201,
            msg: res.errMsg
          }
          resolve(ret);
        }
      });
    });
  }

  /* 检查文本 */
  static msgSecCheck(params) {
    chSDK.d('msgSecCheck', params);

    if (!chSDK.isLogined()) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用登录接口'
        }
        resolve(cpres);
      });
    }

    return new Promise((resolve, rej) => {
      let d = {
        code: chSDK.default.code,
        cont: params.cont,
        scen: params.scen
      };
      chSDK.request({ url: 'wechat/msgSecCheck', data: d }).then((data) => {
        resolve(data);
      });
    })
  }

  /* 检查视频/图片 */
  static mediaCheckAsync(params) {
    chSDK.d('mediaCheckAsync', params);

    if (!chSDK.isLogined()) {
      return new Promise((resolve, rej) => {
        var cpres = {
          code: 201,
          msg: '请先调用登录接口'
        }
        resolve(cpres);
      });
    }

    return new Promise((resolve, rej) => {
      let d = {
        code: chSDK.default.code,
        medty: params.medty,
        medur: params.medur,
        scen: params.scen
      };
      chSDK.request({ url: 'wechat/mediaCheckAsync', data: d }).then((data) => {
        resolve(data);
      });
    })
  }

  static compareVersion(v1, v2) {
    const v1Arr = v1.split('.');
    const v2Arr = v2.split('.');
    for (let i = 0; i < v1Arr.length || i < v2Arr.length; i++) {
      let x = parseInt(v1Arr[i]) || 0;
      let y = parseInt(v2Arr[i]) || 0;
      if (x > y) return 1;
      if (x < y) return -1;
    }
    return 0;
  }

  static getSetting() {
    chSDK.d('getSetting');
    return new Promise((resolve, rej) => {
      wx.getSetting({
        withSubscriptions: true,
        success(res) {
          chSDK.d('getSetting success', res);
          var ret = {
            code: 200,
            msg: '成功',
            data: res
          }
          resolve(ret);
          // res.authSetting = {
          //   "scope.userInfo": true,
          //   "scope.userLocation": true
          // }

          // res.subscriptionsSetting = {
          //   mainSwitch: true, // 订阅消息总开关
          //   itemSettings: {   // 每一项开关
          //     SYS_MSG_TYPE_INTERACTIVE: 'accept', // 小游戏系统订阅消息
          //     SYS_MSG_TYPE_RANK: 'accept'
          //     zun-LzcQyW-edafCVvzPkK4de2Rllr1fFpw2A_x0oXE: 'reject', // 普通一次性订阅消息
          //     ke_OZC_66gZxALLcsuI7ilCJSP2OJ2vWo2ooUPpkWrw: 'ban',
          //   }
          // }
        },
        fail(res) {
          chSDK.e('getSetting', 'fail', res);
          var ret = {
            code: 201,
            msg: res.errMsg
          };
          resolve(ret);
        }
      })
    })
  }

  // https://developers.weixin.qq.com/minigame/dev/api/open-api/setting/wx.openSetting.html
  static openSetting() {
    chSDK.d('openSettings');
    return new Promise((resolve, rej) => {
      wx.showModal({
        title: '打开设置界面',
        content: '',
        success: (res) => {
          if (res.confirm) {
            wx.openSetting({
              withSubscriptions: true, 
              success: (res) => {
                chSDK.d('openSettings', 'success', res);
                // res.authSetting = {
                //   "scope.userInfo": true,
                //   "scope.userLocation": true
                // }
                var ret = {
                  code: 200,
                  msg: '成功',
                  data: res
                }
                resolve(ret);
              },
              fail: (res) => {
                chSDK.e('openSettings', 'fail', res);
                var ret = {
                  code: 201,
                  msg: 'fail'
                };
                resolve(ret);
              }
            })
          } else {
            chSDK.e('openSettings', 'cancel', res);
            var ret = {
              code: 201,
              msg: 'cancel'
            };
            resolve(ret);
          }
        },
        fail(res) {
          chSDK.e('openSettings', 'fail', res);
          var ret = {
            code: 201,
            msg: res.errMsg
          };
          resolve(ret);
        }
      });
    });

  }

  static subscribeWxSystemMsg(msgTypeList) {
    chSDK.d('subscribeWxSystemMsg', msgTypeList);
    return new Promise((resolve, rej) => {
      wx.showModal({
        title: '订阅系统消息',
        content: '订阅后，有消息会通过微信通知您',
        success: (res) => {
          if (res.confirm) {
            // * 需要先使用 compareVersion 判断接口是否可用
            const sdkVersion = wx.getSystemInfoSync().SDKVersion
            if (chSDK.compareVersion(sdkVersion, '2.32.1') >= 0) {
              wx.requestSubscribeSystemMessage({
                msgTypeList: msgTypeList,
                success(res) {
                  chSDK.d('subscribeWxSystemMsg', 'success', res);
                  var ret = {
                    code: 200,
                    msg: '成功',
                    data: res
                  }
                  resolve(ret);
                },
                fail(res) {
                  chSDK.e('subscribeWxSystemMsg', 'fail', res);
                  var ret = {
                    code: 201,
                    msg: res.errMsg
                  };
                  // chSDK.postElkLog('subscribeMessageWarning', res);
                  resolve(ret);
                }
              });
            } else {
              chSDK.e('subscribeWxSystemMsg', '低版本不支持', sdkVersion);
              var ret = {
                code: 201,
                msg: '低版本不支持'
              };
              resolve(ret);
            }
          } else {
            chSDK.e('subscribeWxSystemMsg', 'cancel', res);
            var ret = {
              code: 201,
              msg: 'cancel'
            };
            resolve(ret);
          }
        },
        fail(res) {
          chSDK.e('subscribeWxSystemMsg', 'fail', res);
          var ret = {
            code: 201,
            msg: res.errMsg
          };
          resolve(ret);
        }
      });
    });
  }

  /* 研发调用订阅 */
  // https://developers.weixin.qq.com/minigame/dev/guide/open-ability/subscribe-message.html
  // https://blog.csdn.net/weixin_42269163/article/details/128282873
  static subscribeWxMsg(tmplIds) {
    chSDK.d('subscribeWxMsg', tmplIds);
    return new Promise((resolve, rej) => {
      wx.showModal({
        title: '订阅消息',
        content: '订阅后，有消息会通过微信通知您',
        success: (res) => {
          if (res.confirm) {
            wx.requestSubscribeMessage({
              tmplIds: tmplIds,
              success(res) {
                chSDK.d('subscribeWxMsg', 'success', res);
                var ret = {
                  code: 200,
                  msg: '成功',
                  data: res
                }
                resolve(ret);
              },
              fail(res) {
                chSDK.e('subscribeWxMsg', 'fail', res);
                var ret = {
                  code: 201,
                  msg: res.errMsg
                };
                chSDK.postElkLog('subscribeMessageWarning', res);
                resolve(ret);
              }
            });
          } else {
            chSDK.e('subscribeWxMsg', 'cancel', res);
            var ret = {
              code: 201,
              msg: 'cancel'
            };
            resolve(ret);
          }
        },
        fail(res) { 
          chSDK.e('subscribeWxMsg', 'fail', res);
          var ret = {
            code: 201,
            msg: res.errMsg
          };
          resolve(ret);
        }
      });
    });
  }

  static subscribeWxMsg2(tmplIds) {
    chSDK.d('subscribeWxMsg', tmplIds);
    return new Promise((resolve, rej) => {
      const listener = function (res) {
        chSDK.d('subscribeWxMsg', 'onTouchEnd响应');
        wx.offTouchEnd(listener);
        wx.requestSubscribeMessage({
          tmplIds: tmplIds,
          success(res) {
            chSDK.d('subscribeWxMsg', 'success', res);
            var ret = {
              code: 200,
              msg: '成功',
              data: res
            }
            resolve(ret);
          },
          fail(res) {
            chSDK.e('subscribeWxMsg', 'fail', res);
            var ret = {
              code: 201,
              msg: res.errMsg
            };
            chSDK.postElkLog('subscribeMessageWarning', res);
            resolve(ret);
          }
        });
      };
      wx.onTouchEnd(listener);
    });
  }

  // 激励视频广告
  // https://developers.weixin.qq.com/minigame/dev/guide/open-ability/ad/rewarded-video-ad.html
  // 参考：https://blog.csdn.net/u013383669/article/details/127809429
  static showRewardAd(adUnitId) {
    chSDK.d('showRewardAd', adUnitId, chSDK.lastAd);
    chSDK.adEvent('AdClick');
    return new Promise((resolve, rej) => {
      var sys = wx.getSystemInfoSync();
      if (sys.SDKVersion < '2.0.4') {
        chSDK.e('showRewardAd', '客户端版本不支持');
        var ret = {
          code: 201,
          msg: '客户端版本不支持'
        };
        resolve(ret);
      } else {
        chSDK.lastAd = wx.createRewardedVideoAd({ adUnitId: adUnitId, multiton: true });
        chSDK.d('showRewardAd', 'createRewardedVideoAd', chSDK.lastAd);
        if (chSDK.lastAd) {
          chSDK.setAdListener(chSDK.lastAd).then(res => {
            chSDK.lastAd.destory();
            chSDK.d('广告销毁1', chSDK.lastAd);
            resolve(res);
          });

          chSDK.loadAd(chSDK.lastAd).then(res => {
            chSDK.lastAd.destory();
            chSDK.d('广告销毁2', chSDK.lastAd);
            resolve(res);
          });
        } else {
          var ret = {
            code: 201,
            msg: '创建广告组件失败'
          };
          chSDK.postElkLog('rewardAdWarning', ret);
          resolve(ret);
        }
      }
    });
  }

  static setAdListener(ad) {
    chSDK.d('setAdListener');
    ad.offLoad();
    ad.offError();
    ad.offClose();

    ad.onLoad(() => {
      chSDK.d('setAdListener', 'onLoad 广告加载成功');
      ad.offLoad();
    });

    // 当没有配置广告时，直接调用show，并不会回调这里
    // 在show出错后, 调用load出错时，会回调这里，然后再回调到load catch中
    ad.onError(err => {
      chSDK.e('setAdListener', 'onError 广告加载异常', err.errCode, err.errMsg);
      ad.offError();
      chSDK.postElkLog('rewardAdWarning', 'onError_' + JSON.stringify(err));
    });

    return new Promise((resolve, rej) => {
      ad.onClose(res => {
        ad.offClose();
        // 用户点击了【关闭广告】按钮
        // 小于 2.1.0 的基础库版本，res 是一个 undefined
        if (res && res.isEnded || res === undefined) {
          // 正常播放结束，可以下发游戏奖励
          chSDK.d('setAdListener', 'onClose 正常播放结束');
          var ret = {
            code: 200,
            msg: '广告正常播放结束'
          };
          resolve(ret);
          chSDK.adEvent('WatchAdFinish');
        }
        else {
          // 播放中途退出，不下发游戏奖励
          chSDK.d('setAdListener', 'onClose 播放中途退出');
          var ret = {
            code: 200,
            msg: '播放中途退出'
          };
          resolve(ret);
        }
      });
    });
  }

  static loadAd(ad) {
    chSDK.d('loadAd');

    return new Promise((resolve, rej) => {
      wx.showLoading({ title: '处理中' });
      ad.load().then(() => {
        chSDK.d('loadAd', 'load 广告加载成功');
        wx.hideLoading();
        return chSDK.showAdInternal(ad);
      }).catch(err => {
        chSDK.e('loadAd', 'load 广告加载异常', err);
        wx.hideLoading();
        var ret = {
          code: 201,
          msg: '广告加载失败',
          data: err
        };
        resolve(ret);
      });
    });
  }

  static showAdInternal(ad) {
    chSDK.d('showAdInternal');
    return new Promise((resolve, rej) => {
      ad.show().then(() => {
        chSDK.d('showAdInternal', '广告显示成功');
        chSDK.adEvent('AdExposure');
      }).catch(err => {
        chSDK.e('showAdInternal', '广告显示异常, 调用load', err);
        chSDK.postElkLog('rewardAdWarning', 'show_catch_' + JSON.stringify(err));
        chSDK.loadAd(ad);
      });
    });
  }

  static showAdInternalTest(ad) {
    chSDK.d('showAdInternal');
    return new Promise((resolve, rej) => {
      ad.show().then(() => {
        chSDK.d('showRewardAd', '广告显示成功');
      }).catch(err => {
        chSDK.e('showRewardAd', 'show catch 广告显示异常, load', err);
        ad.load().then(() => {
          chSDK.d('showRewardAd', 'load 重新拉取广告成功');
          ad.show().then(() => {
            chSDK.d('showRewardAd', '广告显示成功(重新拉取广告成功)');
          }).catch(err => {
            chSDK.e('showRewardAd', 'show catch 广告显示异常(重新拉取广告成功)', err);
          });
        }).catch(err => {
          // 广告显示失败，可能是触发每个人每天10次限制，可走分享流程
          chSDK.e('showRewardAd', 'load catch 重新拉取广告失败', err);
        });
      });
    });
  }

  // 主动转发
  // https://developers.weixin.qq.com/minigame/dev/guide/open-ability/share/share.html
  // 格式 { title: '转发标题', imageUrl: '', path: '' }
  static share(param) {
    chSDK.d('share', param);
    wx.shareAppMessage(param);
  }

  // 设置菜单转发显示
  static showShareMenu(param, onShareEvent) {
    chSDK.d('showShareMenu', param)
    wx.showShareMenu({
      withShareTicket: true,
      menus: ['shareAppMessage', 'shareTimeline']
    });

    // 被动转发的样式设置
    wx.onShareAppMessage(function () {
      chSDK.d('onShareAppMessage')
      if (chSDK.txSdk) {
        chSDK.txSdk.track('SHARE', {
          target: 'APP_MESSAGE'
        });
      }
      if (onShareEvent) {
        onShareEvent();
      }
      if (param) {
        return param;
      }
      // 用户点击了“转发”按钮
      return {};
    });

    // 分享到朋友圈
    wx.onShareTimeline(() => {
      chSDK.d('onShareTimeline')
      if (chSDK.txSdk) {
        chSDK.txSdk.track('SHARE', {
          target: 'TIME_LINE'
        });
      }
    });

    chSDK.setShowShareMenu = 1;
  }

  static hasSetShowShareMenu() {
    return chSDK.setShowShareMenu == 1;
  }

  static hideShareMenu() {
    if (chSDK.setShowShareMenu == 1) {
      chSDK.setShowShareMenu = 0;
      chSDK.d('hideShareMenu')
      wx.hideShareMenu({
        menus: ['shareAppMessage', 'shareTimeline']
      });
    }
  }

  // 游戏圈
  // https://developers.weixin.qq.com/minigame/dev/guide/open-ability/game-club.html
  static showGameClubBtn(param, onTapEvent) {
    chSDK.hideGameClubBtn();
    chSDK.d('showGameClubBtn', param);

    let button = wx.createGameClubButton(param);
    let listener = function () {
      chSDK.d('showGameClubBtn', 'onTap');
      if (onTapEvent) {
        onTapEvent();
      }
    };
    button.onTap(listener);
    button.show();

    chSDK.chGameClubButton = button;
    chSDK.chGameClubButton.listener = listener;
  }

  static hideGameClubBtn() {
    if (chSDK.isGameClubBtnShown()) {
      chSDK.d('hideGameClubBtn');
      chSDK.chGameClubButton.offTap(chSDK.chGameClubButton.listener);
      chSDK.chGameClubButton.hide();
      chSDK.chGameClubButton = undefined;
    }
  }

  static isGameClubBtnShown() {
    return chSDK.chGameClubButton;
  }

  static getGameClubData(dataTypeList) {
    chSDK.d('getGameClubData', dataTypeList);
    return new Promise((resolve, rej) => {
      wx.getGameClubData({
        dataTypeList: dataTypeList,
        success: (res) => {
          chSDK.d('getGameClubData', 'success', res);
          if (res && res.encryptedData) {
            let d = {
              enda: res.encryptedData,
              iv: res.iv
            };
            chSDK.request({ url: 'wechat/decrypt', data: d }).then((data) => {
              if (data.code == 200 && data.data && data.data.dataList) {
                let ret = {
                  code: 200,
                  msg: '成功',
                  dataList: data.data.dataList
                };
                resolve(ret);
              } else {
                let ret = {
                  code: 201,
                  msg: '失败(01)'
                };
                resolve(ret);
              }
            });
          } else {
            let ret = {
              code: 201,
              msg: '失败(02)'
            };
            resolve(ret);
          }
        },
        fail: (res) => {
          chSDK.e('getGameClubData', 'fail', res);
          let ret = {
            code: 201,
            msg: '失败(03)',
            data: res
          };
          resolve(ret);
        }
      })
    });
  }

  // 打开视频号活动页
  static openChannelsEvent(eventId, listener) {
    chSDK.d('openChannelsEvent', eventId);
    wx.openChannelsEvent({
      'finderUserName': 'sph6TZhPeJrxW8s',
      'eventId': eventId,
      success: (res) => {
        chSDK.d('openChannelsEvent', 'success', res);
        let ret = {
          code: 200,
          msg: '成功'
        };
        if (listener) {
          listener(ret);
        }
      },
      fail: (res) => {
        chSDK.e('openChannelsEvent', 'fail', res);
        let ret = {
          code: 201,
          msg: '失败',
          data: res
        };
        if (listener) {
          listener(ret);
        }
      }
    });
  }

  static openChannelsEvent2(eventId, listener) {
    chSDK.d('openChannelsEvent2', eventId);
    const touchListener = function (res) {
      chSDK.d('openChannelsEvent2', 'onTouchEnd响应');
      wx.offTouchEnd(touchListener);
      wx.openChannelsEvent({
        'finderUserName': 'sph6TZhPeJrxW8s',
        'eventId': eventId,
        success: (res) => {
          chSDK.d('openChannelsEvent2', 'success', res);
          let ret = {
            code: 200,
            msg: '成功'
          };
          if (listener) {
            listener(ret);
          }
        },
        fail: (res) => {
          chSDK.e('openChannelsEvent2', 'fail', res);
          let ret = {
            code: 201,
            msg: '失败',
            data: res
          };
          if (listener) {
            listener(ret);
          }
        }
      });
    };
    wx.onTouchEnd(touchListener);
  }

  // 打开视频号
  static openChannelsUserProfile(param) {
    chSDK.d('openChannelsUserProfile', param);
    return new Promise((resolve, rej) => {
      wx.showModal({
        title: '打开视频号主页',
        content: '是否前往视频号主页？',
        success: (res) => {
          if (res.confirm) {
            wx.openChannelsUserProfile({
              'finderUserName': (param && param.finderUserName) ? param.finderUserName : 'sph6TZhPeJrxW8s',
              success: (res) => {
                chSDK.d('openChannelsUserProfile', 'success', res);
                let ret = { code: 200, msg: '成功' };
                resolve(ret);
              },
              fail: (res) => {
                chSDK.e('openChannelsUserProfile', 'fail', res);
                let ret = { code: 201, msg: '失败', data: res };
                resolve(ret);
              }
            });
          } else {
            let ret = { code: 201, msg: 'cancel' };
            resolve(ret);
          }
        },
        fail: (res) => {
          chSDK.e('openChannelsUserProfile', 'modalFail', res);
          let ret = { code: 201, msg: res.errMsg };
          resolve(ret);
        }
      });
    });
  }

  static openChannelsUserProfile2() {
    chSDK.d('openChannelsUserProfile2');
    return new Promise((resolve, rej) => {
      wx.openChannelsUserProfile({
        'finderUserName': 'sph6TZhPeJrxW8s',
        success: (res) => {
          chSDK.d('openChannelsUserProfile2', 'success', res);
          let ret = {
            code: 200,
            msg: '成功'
          };
          resolve(ret);
        },
        fail: (res) => {
          chSDK.e('openChannelsUserProfile2', 'fail', res);
          let ret = {
            code: 201,
            msg: '失败',
            data: res
          };
          resolve(ret);
        }
      });
    });
  }

  static openChannelsUserProfile3(listener) {
    chSDK.d('openChannelsUserProfile3');
    wx.openChannelsUserProfile({
      'finderUserName': 'sph6TZhPeJrxW8s',
      success: (res) => {
        chSDK.d('openChannelsUserProfile3', 'success', res);
        let ret = {
          code: 200,
          msg: '成功'
        };
        if (listener) {
          listener(ret);
        }
      },
      fail: (res) => {
        chSDK.e('openChannelsUserProfile3', 'fail', res);
        let ret = {
          code: 201,
          msg: '失败',
          data: res
        };
        if (listener) {
          listener(ret);
        }
      }
    });
  }

  /** 社交组件 */
  // https://mp.weixin.qq.com/wxopen/plugindevdoc?appid=wx2ea687f4258401a9&token=&lang=zh_CN
  // https://developers.weixin.qq.com/minigame/dev/guide/open-ability/game-chat.html
  static createGameCenter(options, callback) {
    chSDK.d('createGameCenter', GameGlobal.minigameCenter);
    if (GameGlobal.minigameCenter) {
      if (callback) {
        callback(GameGlobal.minigameCenter);
      }
      return;
    }

    let MiniGameCenter;
    try {
      if (typeof requirePlugin !== 'undefined') {
        chSDK.d('requirePlugin !== undefined');
        if (!MiniGameCenter) {
          MiniGameCenter = requirePlugin('MiniGameCenter', {
            enableRequireHostModule: true,
            customEnv: {
              wx,
            },
          }).default;
          chSDK.d('requirePlugin');
        }
        if (!MiniGameCenter) {
          chSDK.e('插件初始化失败');
          return;
        }
        const minigameCenter = new MiniGameCenter(options);
        if (typeof minigameCenter === 'undefined' || typeof minigameCenter.on === 'undefined') {
          // 插件初始化失败
          chSDK.e('minigameCenter create error');
        } else {
          // 等待插件初始化完成
          minigameCenter.on('ready', () => {
            chSDK.d('minigameCenter.on', 'ready');
            // 插件ready之后再在其他场景使用，后续通过是否存在GameGlobal.minigameCenter对象来判断组件是否初始化完成
            GameGlobal.minigameCenter = minigameCenter;

            // do something
            if (callback) {
              callback(GameGlobal.minigameCenter);
            }
          });

          minigameCenter.on('error', (err) => {
            chSDK.e('minigameCenter.on', 'error', err);
          });

          minigameCenter.on('open', () => {
            chSDK.d('minigameCenter.on', 'open');
            // 执行一些打开组件成功后的事件，比如数据上报
          });

          minigameCenter.on('show', () => {
            chSDK.d('minigameCenter.on', 'show');
            // 执行一些打开组件显示后的事件，比如数据上报
          });

          minigameCenter.on('authorize', (authorizeData) => {
            chSDK.d('minigameCenter.on', 'authorize', authorizeData);
            if (authorizeData.rawData) {
              chSDK.gameCenterAuth(authorizeData.rawData);
            }
          });

          minigameCenter.on('interact', (res) => {
            chSDK.d('minigameCenter.on', 'interact', res);
            if (res.is_self) {
              //'不能响应自己的互动消息'
            } else {
              //'响应互动消息' res.interactID
            }
          });
        }
      } else {
        chSDK.e('requirePlugin undefined');
      }
    } catch (e) {
      console.error(e);
      // 基础库版本过低
      chSDK.e('createGameCenter', 'catch', e);
    }
  }

  static gameCenterAuth(data) {
    chSDK.request({
      url: 'wechat/gameChatEncrypt', data: {
        rada: data
      }
    }).then((ret) => {
      if (ret.code == 200) {
        if (GameGlobal.minigameCenter) {
          chSDK.d('gameCenterAuth', 'setChatSignature');
          GameGlobal.minigameCenter.setChatSignature({ signature: ret.data.sign });
        }
      }
    });
  }

  static showGameCenter(options) {
    chSDK.d('showGameCenter', GameGlobal.minigameCenter, options);
    if (GameGlobal.minigameCenter) {
      GameGlobal.minigameCenter.show();
      if (!options) {
        options = ['chat', 'player', 'live', 'bulletin'];
      }
      GameGlobal.minigameCenter.setTabs(options);
    }
  }

  static hideGameCenter() {
    chSDK.d('hideGameCenter', GameGlobal.minigameCenter);
    if (GameGlobal.minigameCenter) {
      GameGlobal.minigameCenter.hide();
    }
  }

  static closeGameCenter() {
    chSDK.d('closeGameCenter', GameGlobal.minigameCenter);
    if (GameGlobal.minigameCenter) {
      // 不等待用户点击页面中的关闭，强制关闭组件
      GameGlobal.minigameCenter.close();
    }
  }

  static openGameCenterTab(tab) {
    chSDK.d('openGameCenterTab', GameGlobal.minigameCenter, tab);
    if (GameGlobal.minigameCenter) {
      // tab : 'rank'
      GameGlobal.minigameCenter.open(tab);
      // 不通过入口点击，直接调用api打开组件，可以通过传参数来默认打开的tab，也可以不传
    }
  }

  static gameCenterInteract(data) {
    chSDK.d('gameCenterInteract', GameGlobal.minigameCenter, data);
    if (GameGlobal.minigameCenter) {
      GameGlobal.minigameCenter
        .sendInteract(data)
        .then((res) => {
          chSDK.d('gameCenterInteract', 'then', res);
        }).catch((err) => {
          chSDK.e('gameCenterInteract', 'catch', err);
        });
    }
  }

  static setGameCenterChatEnable(canChat, tip) {
    chSDK.d('setGameCenterChatEnable', GameGlobal.minigameCenter, canChat, tip);
    if (canChat) {
      // 当前用户有发言权限
      GameGlobal.minigameCenter.setChatEnable(true);
    } else {
      // 当前用户没有权限
      GameGlobal.minigameCenter.setChatEnable(false, { msg: tip });
    }
  }

  static gameCenterLiveSticky(data) {
    chSDK.d('gameCenterLiveSticky', data);
    if (GameGlobal.minigameCenter) {
      GameGlobal.minigameCenter.setLiveStickyOpenIds(data);
    }
  }

  /*
  上报elk预警:
  激励广告 rewardAdWarning
  分享 wechatShareWarning
  视频号 channelLiveWarning
  游戏圈 gameClubWarning
  订阅 subscribeMessageWarning
  */
  static postElkLog(title, msg) {
    chSDK.e('postElkLog', title, msg);
    let curTime = new Date().getTime();
    if (curTime < chSDK.lastPostElkTime) {
      chSDK.lastPostElkTime = 0;
    }
    if (chSDK.lastPostElkTime > 0 && curTime - chSDK.lastPostElkTime < 4000) {
      chSDK.e('postElkLog', 'in post time interval');
      return;
    }

    chSDK.lastPostElkTime = curTime;

    let data = {
      title: title,
      msg: msg,
      idfa: chSDK.default.idfa,
      mt: chSDK.default.mt,
      nw: chSDK.default.nw,
      sysv: chSDK.default.sysv
    };
    chSDK.request({ url: 'wechat/uploadLog', data: data });
  }

  static postElkLogTest(title, msg) {
    chSDK.e('ppostElkLogTest', title, msg);
    let str = '';
    // 服务端只能接收字符串值,不能是对象
    if (msg && msg instanceof Object) {
      if (JSON.stringify(msg) != '{}') {
        for (const i in msg) {
          if (str == null) {
            str = i + ':' + msg[i];
          } else {
            str += '&' + i + ':' + msg[i];
          }
        }
      }
    }
    chSDK.request({ url: 'wechat/uploadLog', data: { title: title, msg: str } });
  }

  static msg() {
    chSDK.d('msg');

    const params = arguments.length > 0 && void 0 !== arguments[0] ? arguments[0] : {}
    return new Promise((resolve, rej) => {
      wx.showModal({
        title: '小提示',
        content: params.info,
        success(res) {
          if (res.confirm) {
            resolve({ code: params.code });
          }
        }
      });
    })
  }

  static joinVoIPChat(params) {
    chSDK.d('joinVoIPChat', params);
    return new Promise((resolve, rej) => {
      chSDK.voiceChatSign(params).then((ret) => {
        if (ret.code == 200) {
          chSDK.d('voiceChatSign', 'success', ret);
          let signature = ret.data.sign;
          wx.joinVoIPChat({
            roomType: params.roomType,
            groupId: params.groupId,
            signature: signature,
            nonceStr:params.nonceStr,
            timeStamp: params.timeStamp,
            success: (res) => {
              chSDK.d('joinVoIPChat', 'success', res);
              let ret = {
                code: 200,
                msg: '成功',
                data: res
              }
              resolve(ret);
            },
            fail: (res) => {
              chSDK.e('joinVoIPChat', 'fail', res);
              let ret = {
                code: 201,
                msg: '失败',
                data: res
              }
              resolve(ret);
            }
          })
        } else{
          resolve(ret);
        }
      })
    })
  }

  static voiceChatSign(params) {
    chSDK.d('voiceChatSign', params);
    let d = {
      groupid: params.groupId,
      noncestr: params.nonceStr,//"随机字符串，长度应小于 128(选填)"
      timestamp: params.timeStamp,// "时间戳秒(秒,选填)"
    }
    return chSDK.request({ url: 'wechat/voiceChatSign', data: d});
  }

  static exitVoIPChat() {
    chSDK.d('exitVoIPChat');
    return new Promise((resolve, rej) => {
      wx.exitVoIPChat({
        success: (res) => {
          chSDK.d('exitVoIPChat','success', res);
          let ret = {
            code: 200,
            msg: '成功',
            data: res
          }
          resolve(ret);
        },
        fail: (res) => {
          chSDK.e('exitVoIPChat', 'fail', res);
          let ret = {
            code: 201,
            msg: '失败',
            data: res
          }
          resolve(ret);
        }
      })
    })
  }

  static updateVoIPChatMuteConfig(params) {
    chSDK.d('updateVoIPChatMuteConfig', params);
    return new Promise((resolve, rej) => {
      wx.updateVoIPChatMuteConfig({
        muteConfig: params,
        success: (res) => {
          chSDK.d('updateVoIPChatMuteConfig','success', res);
          let ret = {
            code: 200,
            msg: '成功',
            data: res
          }
          resolve(ret);
        },
        fail: (res) => {
          chSDK.e('updateVoIPChatMuteConfig', 'fail', res);
          let ret = {
            code: 201,
            msg: '失败',
            data: res
          }
          resolve(ret);
        }
      })
    })
  }

  static onVoIPChatMembersChanged(onEvent) {
    chSDK.d('onVoIPChatMembersChanged');
    wx.onVoIPChatMembersChanged((res) => {
      chSDK.d('onVoIPChatMembersChanged','success', res);
      let ret = {
        code: 200,
        msg: '成功',
        data: res
      }
      onEvent(ret);
    })
  }
  
  static onVoIPChatSpeakersChanged(onEvent) {
    chSDK.d('onVoIPChatSpeakersChanged');
    wx.onVoIPChatSpeakersChanged((res) => {
      chSDK.d('onVoIPChatSpeakersChanged','success', res);
      let ret = {
        code: 200,
        msg: '成功',
        data: res
      }
      onEvent(ret);
    })
  }
  
  static onVoIPChatInterrupted(onEvent) {
    chSDK.d('onVoIPChatInterrupted');
    wx.onVoIPChatInterrupted((res) => {
      chSDK.d('onVoIPChatInterrupted','success', res);
      let ret = {
        code: 200,
        msg: '成功',
        data: res
      }
      onEvent(ret);
    })
  }

  // 新增直播相关接口
  static createActivityId() {
    chSDK.d('createActivityId');
    return new Promise((resolve) => {
      chSDK.request({ url: 'wechat/createActivityId'}).then((data) => {
        if (data.code == 200 && data.data) {
          let ret = {
            code: 200,
            msg: '成功',
            data: data.data
          };
          resolve(ret);
        } else {
          let ret = {
            code: data.code,
            msg: data.msg
          };
          resolve(ret);
        }
      }).catch((error) => {
        chSDK.e('createActivityId', 'request error', error);
        let ret = {
          code: 201,
          msg: '请求失败'
        };
        resolve(ret);
      });
    });
  }

  static setUpdatableMsg(params) {
    chSDK.d('setUpdatableMsg', params);
    return new Promise((resolve) => {
      let data = {
        activityId: params.activityId,
        targetState: params.targetState,
        templateInfo: params.templateInfo
      }
      chSDK.request({ url: 'wechat/setUpdatableMsg', data: data}).then((data) => {
        if (data.code == 200) {
          let ret = {
            code: 200,
            msg: '成功',
          };
          resolve(ret);
        } else {
          let ret = {
            code: data.code,
            msg: data.msg
          };
          resolve(ret);
        }
      }).catch((error) => {
        chSDK.e('setUpdatableMsg', 'request error', error);
        let ret = {
          code: 201,
          msg: '请求失败'
        };
        resolve(ret);
      });
    });
  }

  static shareInvitationToLiveRoom(params) {
    chSDK.d('shareInvitationToLiveRoom', params);
    return new Promise((resolve, rej) => {
      if (!wx.shareInvitationToLiveRoom) {
        chSDK.e('shareInvitationToLiveRoom', 'API not available');
        let ret = {
          code: 201,
          msg: 'API不可用，请检查微信版本'
        }
        resolve(ret);
        return;
      }

      wx.showModal({
        title: '分享邀请',
        content: '邀请好友到直播间一起观看',
        success: (res) => {
          if (res.confirm) {
            let shareParams = {
              title: params.title || '邀请你来直播间',
              query: params.query || '',
              success: (res) => {
                chSDK.d('shareInvitationToLiveRoom', 'success', res);
                let ret = {
                  code: 200,
                  msg: '分享成功',
                }
                resolve(ret);
              },
              fail: (res) => {
                chSDK.e('shareInvitationToLiveRoom', 'fail', res);
                let ret = {
                  code: 201,
                  msg: res.errMsg,
                }
                resolve(ret);
              }
            };

            // 添加可选参数
            if (params.roomId) {
              shareParams.roomId = params.roomId;
            }
            
            if (params.imageUrl) {
              shareParams.imageUrl = params.imageUrl;
            }

            if (params.activityId) {
              shareParams.activityId = params.activityId;
            }

            if (params.subTitle) {
              shareParams.subTitle = params.subTitle;
            }

            if (params.templateInfo) {
              shareParams.templateInfo = {
                parameterList: params.templateInfo.parameterList || []
              };
            }

            wx.shareInvitationToLiveRoom(shareParams);
          } else {
            chSDK.e('shareInvitationToLiveRoom', 'cancel', res);
            let ret = {
              code: 201,
              msg: 'cancel'
            };
            resolve(ret);
          }
        },
        fail: (res) => {
          chSDK.e('shareInvitationToLiveRoom', 'fail', res);
          let ret = {
            code: 201,
            msg: res.errMsg
          };
          resolve(ret);
        }
      });
    });
  }

  /**
   * 监听分享邀请到直播间事件
   */
  static onShareInvitationToLiveRoom(shareConfig, onShareEvent) {
    chSDK.d('onShareInvitationToLiveRoom', shareConfig);
    if (!wx.onShareInvitationToLiveRoom) {
      chSDK.e('onShareInvitationToLiveRoom', 'API not available');
      return;
    }

    wx.onShareInvitationToLiveRoom(() => {
      chSDK.d('onShareInvitationToLiveRoom', 'triggered');
      
      if (onShareEvent && typeof onShareEvent === 'function') {
        onShareEvent();
      }
      
      if (shareConfig) {
        let result = {
          query: shareConfig.query || '',
          title: shareConfig.title || '邀请你来一起玩',
        };

        if (shareConfig.activityId) {
          result.activityId = shareConfig.activityId;
        }

        if (shareConfig.subTitle) {
          result.subTitle = shareConfig.subTitle;
        }

        if (shareConfig.templateInfo) {
          result.templateInfo = {
            parameterList: shareConfig.templateInfo.parameterList || []
          };
        }

        if (shareConfig.imageUrl) {
          result.imageUrl = shareConfig.imageUrl;
        }

        if (shareConfig.roomId) {
          result.roomId = shareConfig.roomId;
        }

        return result;
      }
      
      return {
        query: '',
        title: '邀请你来直播间'
      };
    });
  }

  /**
   * 更新游戏直播面板菜单
   */
  static updateGameLivePanelMenu(params) {
    chSDK.d('updateGameLivePanelMenu', params);
    return new Promise((resolve, rej) => {
      if (!wx.updateGameLivePanelMenu) {
        chSDK.e('updateGameLivePanelMenu', 'API not available');
        let ret = {
          code: 201,
          msg: 'API不可用，请检查微信版本'
        }
        resolve(ret);
        return;
      }

      let menuParams = {
        enableInvitationMenu: params.enableInvitationMenu,
        success: (res) => {
          chSDK.d('updateGameLivePanelMenu', 'success', res);
          let ret = {
            code: 200,
            msg: '菜单更新成功',
            data: res
          }
          resolve(ret);
        },
        fail: (res) => {
          chSDK.e('updateGameLivePanelMenu', 'fail', res);
          let ret = {
            code: 201,
            msg: '菜单更新失败',
            data: res
          }
          resolve(ret);
        }
      };

      wx.updateGameLivePanelMenu(menuParams);
    });
  }

  static generateRequestData(inParam) {
    let param = {};
    param['g'] = chSDK.default.g;
    param['v'] = chSDK.default.v;
    param['dn'] = chSDK.default.dn;
    param['plfoid'] = chSDK.default.plfoid;
    param['gv'] = chSDK.default.gv;
    param['ts'] = parseInt(String(new Date().getTime()).substr(0, 10));
    param['sdktp'] = chSDK.default.sdktype;
    param['sdktm'] = chSDK.default.sdktime;
    param['wxv'] = chSDK.default.wxversion;
    param['weid'] = chSDK.default.weid;
    if (chSDK.default.wt) {
      param['wt'] = chSDK.default.wt;
    }
    if (chSDK.chLoginData && chSDK.chLoginData.ui) {
      param['ui'] = chSDK.chLoginData.ui;
      param['t'] = chSDK.chLoginData.t;
      param['un'] = chSDK.chLoginData.un;
      param['opid'] = chSDK.chLoginData.opid;
    }

    if (inParam != null) {
      for (var key in inParam) {
        if (inParam[key] instanceof Object) {
          param[key.toString()] = JSON.stringify(inParam[key]);
        } else {
          param[key.toString()] = inParam[key];
        }
      }
    }

    let arr = [];
    for (var key in param) {
      arr.push(key)
    }
    arr.sort();

    let str;
    for (var i in arr) {
      if (str == null) {
        str = arr[i] + '=' + param[arr[i]];
      } else {
        str += '&' + arr[i] + '=' + param[arr[i]];
      }
    }

    param['sn'] = md5.hexMD5(str + chSDK.default.appkey).toUpperCase();
    return param;
  }

  static request(params) {
    let url = '';
    if (params.isPay) {
      url = 'https://pay-ios.caohua.com/' + params.url;
    } else {
      url = 'https://passport-ios.caohua.com/' + params.url;
    }

    let header;
    if (params.header) {
      header = params.header;
    } else {
      header = { 'content-type': 'application/json' }
    }

    let inData = chSDK.generateRequestData(params.data);

    return new Promise((resolve, rej) => {
      chSDK.d('request', url, inData);
      wx.request({
        method: 'POST',
        url: url,
        data: inData,
        header: header,
        success: (res) => {
          if (res) {
            if (res.statusCode == 200) {
              if (res.data) {
                if (res.data.code == 200) {
                  chSDK.d('request success', url, res.data);
                } else {
                  if (res.data.code == 205 || res.data.code == 206) {
                    if (url.includes('wechat/gameHeart')) {
                      // 心跳不处理token问题，避免频繁调用微信登录出现失败的情况
                      chSDK.e('token失效', '心跳不刷新token');
                      if (!chSDK.gameHeartToken) {
                        chSDK.gameHeartToken = 1;
                      }
                    } else {
                      if (params.requestRetry == 1) {
                        chSDK.e('token失效', '请求已经重试过，不再执行');
                        chSDK.postElkLog('tokenInvalid', 'already retry');
                      } else {
                        chSDK.e('token失效', '重新调用chSDK.chlogin');
                        return chSDK.chlogin().then((data) => {
                          chSDK.e('token失效', '完成chSDK.chlogin再次发起request');
                          params.requestRetry = 1;
                          return chSDK.request(params).then((data1) => {
                            chSDK.e('token失效', '重新request后', data1);
                            resolve(data1)
                          });
                        });
                      }
                    }
                  } else {
                    chSDK.e('request success', url, res.data);
                  }
                }
                resolve(res.data)
              } else {
                chSDK.e('request success', 'res.data null', url, res);
                resolve({ 'code': 207, 'data': [], 'msg': '微信请求异常(05 ' + url + ')' })
              }
            } else {
              chSDK.e('request success', '!=200', url, res);
              resolve({ 'code': 207, 'data': [], 'msg': '微信请求异常(04 ' + url + ')(' + res.statusCode + ')' })
            }
          } else {
            resolve({ 'code': 207, 'data': [], 'msg': '微信请求异常(03 ' + url + ')' })
          }
        },
        fail: (err) => {
          chSDK.e('request fail', url, err);
          if (err) {
            resolve({ 'code': 207, 'data': [], 'msg': '微信请求异常(02 ' + url + ')(' + err.errMsg + ')' })
          } else {
            resolve({ 'code': 207, 'data': [], 'msg': '微信请求异常(01 ' + url + ')' })
          }
        }
      })
    })
  }

  static removeStorageSync(key) {
    chSDK.d('removeStorageSync', key)
    try {
      wx.removeStorageSync(key);
    } catch (e) {
      chSDK.e('removeStorageSync', 'error', e);
    }
  }

  static setStorageSync(key, data) {
    chSDK.d('setStorageSync', key, data);
    try {
      wx.setStorageSync(key, data);
    } catch (e) {
      chSDK.e('setStorageSync', 'error', e);
    }
    // wx.setStorage({
    //   key: "chuser",
    //   data: JSON.stringify(chuser)
    // })
  }

  static getStorageSync(key) {
    chSDK.d('getStorageSync', key);
    try {
      var value = wx.getStorageSync(key);
      if (value) {
        // Do something with return value
      }
      return value;
    } catch (e) {
      // Do something when catch error
      chSDK.e('getStorageSync', 'error', e);
    }
  }

  static getArgumentStr(data) {
    if (data == null) {
      return 'null';
    } else {
      let tmp = JSON.stringify(data);
      if (tmp == null) {
        return data;
      } else {
        return tmp;
      }
    }
  }

  static getLogTime() {
    let date = new Date();
    let mill = date.getMilliseconds();
    if (mill < 10) {
      mill = "00" + mill;
    } else if (mill < 100) {
      mill = "0" + mill;
    }
    return date.toTimeString().substring(0, 8) + '_' + mill;
  }

  // 输出正常日志
  static d() {
    if (!chSDK.cpConfig.debug || chSDK.cpConfig.debug == 0) {
      return;
    }

    let log;
    for (let i = 0; i < arguments.length; i++) {
      let str = chSDK.getArgumentStr(arguments[i]);
      if (i == 0) {
        log = str;
      } else if (i == 1) {
        log += ": " + str;
      } else {
        log += " & " + str;
      }
    }
    log = chSDK.getLogTime() + "_CH - " + log;
    console.log(log);
  }

  // 输出错误日志
  static e() {
    if (!chSDK.cpConfig.debug || chSDK.cpConfig.debug == 0) {
      return;
    }

    let log;
    for (let i = 0; i < arguments.length; i++) {
      let str = chSDK.getArgumentStr(arguments[i]);
      if (i == 0) {
        log = str;
      } else if (i == 1) {
        log += ": " + str;
      } else {
        log += " & " + str;
      }
    }
    log = chSDK.getLogTime() + "_CH - " + log;
    console.log("%c" + log, 'color: orange;');
  }
}

const globalObject = typeof globalThis !== 'undefined' ? globalThis : (typeof window !== 'undefined' ? window : {});
globalObject.chSDK = chSDK;