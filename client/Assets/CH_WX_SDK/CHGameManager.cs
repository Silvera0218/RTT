#if UNITY_WEBGL || WEIXINMINIGAME || UNITY_EDITOR

using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using AOT;

using Newtonsoft.Json;

namespace CH
{
	public class CHGameManager
	{

	    private static Callback _callback;
			
	    private static Callback _init_callback;
			private static Callback _login_callback;
			private static Callback _entergame_callback;
			private static Callback _updaterole_callback;
			private static Callback _getFriendGiftCount_callback;
			private static Callback _checkFriendGift_callback;
			// 右上角分享点击回调
	    private static Callback _share_callback;
	    private static Callback _onVoIPChatMembersChanged_callback;
	    private static Callback _onVoIPChatSpeakersChanged_callback;
	    private static Callback _onVoIPChatInterrupted_callback;
	    private static Callback _joinVoIPChat_callback;
	    private static Callback _exitVoIPChat_callback;
		
			// 游戏圈点击回调
	    private static Callback _club_callback;
		//广告回调
		private static Callback _showad_callback;
		//订阅消息回调
		private static Callback _subscribeWxMsg_callback;
		//订阅系统消息回调
		private static Callback _subscribeWxSystemMsg_callback;
		//充值回调
		private static Callback _pay_callback;
		//直播相关回调
		private static Callback _onShareInvitationToLiveRoom_callback;
		private static string _appID = "";

		// 定义一个回调类型
		public delegate void Callback(CHResult result);

		[DllImport("__Internal")]
    	public static extern void JSInit (int AppId, int WechatID, 
    		string AppKey, int OfferId, string GV, Action<string> action);

		[DllImport("__Internal")]
		public static extern void JSSetWasmToken(string WasmToken);

		[DllImport("__Internal")]
		public static extern void JSLogin (Action<string> action);

    	[DllImport("__Internal")]
    	public static extern void JSEnterGame(string cr, string pn, 
    		string ps, int rl, int vl,string rn, Action<string> action);

    	[DllImport("__Internal")]
    	public static extern void JSUpdateRole(string cr, string pn, 
    		string ps, int rl, int vl,string rn, Action<string> action);

    	[DllImport("__Internal")]
    	public static extern void JSPay(string co, string cppn, 
    		string ge, string nu, int oa,string pidf, Action<string> action);

    	[DllImport("__Internal")]
    	public static extern void JSShare(string content);

    	[DllImport("__Internal")]
    	public static extern void JSLogout (Action<string> action);

    	[DllImport("__Internal")]
    	public static extern void JSCommonFunction (string funName, string content, Action<string> action);

			[DllImport("__Internal")]
    	public static extern string JSCommonFunctionSync (string funName, string content);

	    [MonoPInvokeCallback(typeof(Action<string>))]
	    public static void JSCallback (string rtn)
	    {
	        // 登录回调包含 token，禁止把 SDK 原始响应写入客户端日志。
					CHResult result = JsonUtility.FromJson<CHResult>(rtn);
					Dictionary<string, object> dict = JsonConvert.DeserializeObject<Dictionary<string, object>>(rtn);
			    result.data_dict = dict;
					result.origin_data = rtn;
					string call_type = result.getStr("call_type");

			// 仅记录已知接口与状态码，不输出 msg、凭证、用户信息或原始响应。
			if (call_type == "init" || call_type == "login" || call_type == "entergame")
			{
				Debug.Log("[草花SDK] " + call_type + " 回调 code=" + result.code
					+ " success=" + (result.code == 200));
			}

			if (call_type == "entergame" && _entergame_callback != null)
			{
				// 先释放旧槽再通知业务，避免同步续体注册的新回调被清掉。
				Callback callback = _entergame_callback;
				_entergame_callback = null;
				callback(result);
			}
			else if (call_type == "init" && _init_callback != null)
			{
				Callback callback = _init_callback;
				_init_callback = null;
				callback(result);
			}
			else if (call_type == "login" && _login_callback != null)
			{
				Callback callback = _login_callback;
				_login_callback = null;
				callback(result);
			}
			else if (call_type == "updaterole" && _updaterole_callback != null)
			{
				Callback callback = _updaterole_callback;
				_updaterole_callback = null;
				callback(result);
			}
			else if (call_type == "share_click" && _share_callback != null)
			{
				_share_callback(result);
				// _share_callback = null;
			}
			else if (call_type == "club_click" && _club_callback != null)
			{
				_club_callback(result);
				// _club_callback = null;
			}
			else if (call_type == "onVoIPChatMembersChanged_click" && _onVoIPChatMembersChanged_callback != null)
			{
				_onVoIPChatMembersChanged_callback(result);
			}
			else if (call_type == "onVoIPChatSpeakersChanged_click" && _onVoIPChatSpeakersChanged_callback != null)
			{
				_onVoIPChatSpeakersChanged_callback(result);
			}
			else if (call_type == "onVoIPChatInterrupted_click" && _onVoIPChatInterrupted_callback != null)
			{
				_onVoIPChatInterrupted_callback(result);
			}
			else if (call_type == "joinVoIPChat" && _joinVoIPChat_callback != null)
			{
				_joinVoIPChat_callback(result);
			}
			else if (call_type == "exitVoIPChat" && _exitVoIPChat_callback != null)
			{
				_exitVoIPChat_callback(result);
			}
			else if (call_type == "showRewardAd" && _showad_callback != null)
			{
				_showad_callback(result);
			}
			else if (call_type == "subscribeWxMsg" && _subscribeWxMsg_callback != null)
			{
				_subscribeWxMsg_callback(result);
			}
			else if (call_type == "subscribeWxSystemMsg" && _subscribeWxSystemMsg_callback != null)
			{
				_subscribeWxSystemMsg_callback(result);
			}
			else if (call_type == "pay" && _pay_callback != null)
			{
				_pay_callback(result);
			}
			else if (call_type == "onShareInvitationToLiveRoom_event" && _onShareInvitationToLiveRoom_callback != null)
			{
				_onShareInvitationToLiveRoom_callback(result);
			}
			else if (call_type == "checkFriendGift" && _checkFriendGift_callback != null)
			{
				_checkFriendGift_callback(result);
				_checkFriendGift_callback = null;
			}
			else if (call_type == "getFriendGiftCount" && _getFriendGiftCount_callback != null)
			{
				_getFriendGiftCount_callback(result);
				_getFriendGiftCount_callback = null;
			}
			else
			{
				if (_callback != null)
				{
					var tempCallback = _callback;
					_callback = null;
					tempCallback(result);
				} else {
					Debug.Log("CHGameManager&JSCallback no callback");
				}
			}
	    }

		public static void Init(Dictionary<string, object> sdkParam, Callback callback)
		{
			Debug.Log("[草花SDK] Init 调用开始，等待回调确认结果。");

			_init_callback = callback;
			_appID = Convert.ToString(sdkParam["appID"]);

			JSInit((int)sdkParam["appID"], (int)sdkParam["wechatID"], (string)sdkParam["appKey"], 
				(int)sdkParam["offerID"], (string)sdkParam["gv"], JSCallback);
		}

		public static void SetShareMenu(Dictionary<string, object> sdkParam, Callback callback)
		{
			Debug.Log("CHGameManager&SetShareMenu");
			_share_callback = callback;
			if (sdkParam != null)
			{
				string jsonString = JsonConvert.SerializeObject(sdkParam);
				JSCommonFunction("showShareMenu", jsonString, JSCallback);
			}
			else
			{
				JSCommonFunction("showShareMenu", "", JSCallback);
			}
		}

		public static void Login(Callback callback)
		{
			Debug.Log("[草花SDK] Login 调用开始，等待回调确认结果。");

			_login_callback = callback;

			string wToken = GenerateWasmToken(_appID);
			JSSetWasmToken(wToken);
			JSLogin(JSCallback);
		}

		public static void EnterGame(Dictionary<string, object> sdkParam, Callback callback)
		{
			Debug.Log("[草花SDK] EnterGame 调用开始，等待回调确认结果。");
			_entergame_callback = callback;
			
			JSEnterGame((string)sdkParam["cr"], (string)sdkParam["pn"], (string)sdkParam["ps"], 
				(int)sdkParam["rl"], (int)sdkParam["vl"], (string)sdkParam["rn"], JSCallback);
		}

		public static void UpdateRole(Dictionary<string, object> sdkParam, Callback callback)
		{
			Debug.Log("CHGameManager&UpdateRole");
			_updaterole_callback = callback;
			
			JSUpdateRole((string)sdkParam["cr"], (string)sdkParam["pn"], (string)sdkParam["ps"], 
				(int)sdkParam["rl"], (int)sdkParam["vl"], (string)sdkParam["rn"], JSCallback);
		}

		public static void Pay(Dictionary<string, object> sdkParam, Callback callback)
		{
			Debug.Log("CHGameManager&Pay");
			_pay_callback = callback;
			
			JSPay((string)sdkParam["co"], (string)sdkParam["cppn"], (string)sdkParam["ge"], 
				(string)sdkParam["nu"], (int)sdkParam["oa"], (string)sdkParam["pidf"], JSCallback);
		}

		public static void Logout(Callback callback)
		{
			Debug.Log("CHGameManager&Logout");
			_callback = callback;
			
			JSLogout(JSCallback);
		}

		public static void Share(Dictionary<string, object> sdkParam)
		{
			Debug.Log("CHGameManager&Share");
			string jsonString = JsonConvert.SerializeObject(sdkParam);
			JSShare(jsonString);
		}

		public static void CommonFunction(string funName, string param, Callback callback)
		{
			Debug.Log("CHGameManager&CommonFunction");

			if ("joinVoIPChat" == funName)
			{
				_joinVoIPChat_callback = callback;
			}
			else if ("exitVoIPChat" == funName)
			{
				_exitVoIPChat_callback = callback;
			}
			else if ("onVoIPChatInterrupted" == funName)
			{
				_onVoIPChatInterrupted_callback = callback;
			}
			else if ("onVoIPChatSpeakersChanged" == funName)
			{
				_onVoIPChatSpeakersChanged_callback = callback;
			}
			else if ("onVoIPChatMembersChanged" == funName)
			{
				_onVoIPChatMembersChanged_callback = callback;
			}
			else if ("showGameClubBtn" == funName)
			{
				_club_callback = callback;
			}
			else if ("showRewardAd" == funName)
			{
				_showad_callback = callback;
			}
			else if ("subscribeWxMsg" == funName)
			{
				_subscribeWxMsg_callback = callback;
			}
			else if ("subscribeWxSystemMsg" == funName)
			{
				_subscribeWxSystemMsg_callback = callback;
			}
			else if ("onShareInvitationToLiveRoom" == funName)
			{
				_onShareInvitationToLiveRoom_callback = callback;
			}
			else if (funName == "checkFriendGift")
			{
				_checkFriendGift_callback = callback;
			}
			else if ("getFriendGiftCount" == funName)
			{
				_getFriendGiftCount_callback = callback;
			}
			else
			{
				_callback = callback;
			}
			JSCommonFunction(funName, param, JSCallback);
		}

		public static string CommonFunctionSync(string funName, string param)
		{
			if (funName == "initTXSDK" || funName == "trackByTX")
			{
				Debug.Log("[草花SDK] " + funName + " 调用开始，不代表后台已接收。");
			}
			string result = JSCommonFunctionSync(funName, param);
			return result;
		}

		public static string ConvertJson(Dictionary<string, object> sdkParam)
		{
			return JsonConvert.SerializeObject(sdkParam);
		}

		public static string ConvertJson(List<Dictionary<string, object>> sdkParam)
		{
			return JsonConvert.SerializeObject(sdkParam);
		}

		public static string ConvertJson(List<string> sdkParam)
		{
			return JsonConvert.SerializeObject(sdkParam);
		}

		private static string GenerateWasmToken(string wasmSecret)
		{
				wasmSecret = wasmSecret ?? "";
				// 获取当前时间戳（秒）
				long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				// 生成一个随机数防重放
				string nonce = Guid.NewGuid().ToString("N").Substring(0, 8);

				// 签名格式：时间戳:随机数:密钥
				string rawStr = $"{timestamp}:{nonce}:{wasmSecret}";

				// 计算 SHA256
				using (SHA256 sha256 = SHA256.Create())
				{
						byte[] bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(rawStr));
						StringBuilder sb = new StringBuilder();
						foreach (byte b in bytes) sb.Append(b.ToString("x2"));
						string sign = sb.ToString().Substring(0, 8);

						// 最终传给 JS 的格式为：时间戳|随机数|签名结果
						return $"{timestamp}|{nonce}|{sign}";
				}
		}
	}
}

#endif
