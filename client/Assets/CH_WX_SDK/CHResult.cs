using UnityEngine;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace CH
{
    public class CHResult
    {
        public int code;
        public string msg;

        public string origin_data;

        public Dictionary<string, object> data_dict;

        public string getStr(string key)
        {
            if (data_dict != null && data_dict.ContainsKey(key))
            {
                return data_dict[key].ToString();
            }
            return "";
        }

        public object getObject(string key)
        {
            if (data_dict != null && data_dict.ContainsKey(key))
            {
                return data_dict[key];
            }
            return null;
        }

        public string getDataStr(string key)
        {
            if (data_dict != null && data_dict.ContainsKey("data"))
            {
                var dataObj = data_dict["data"];
                
                if (dataObj is Dictionary<string, object> dataDict && dataDict.ContainsKey(key))
                {
                    return dataDict[key].ToString();
                }
                else if (dataObj is JObject jObject && jObject[key] != null)
                {
                    return jObject[key].ToString();
                }
            }
            return "";
        }

        public object getDataObject(string key)
        {
            if (data_dict != null && data_dict.ContainsKey("data"))
            {
                var dataObj = data_dict["data"];
                
                if (dataObj is Dictionary<string, object> dataDict && dataDict.ContainsKey(key))
                {
                    return dataDict[key];
                }
                else if (dataObj is JObject jObject && jObject[key] != null)
                {
                    return jObject[key];
                }
            }
            return null;
        }
    }
}