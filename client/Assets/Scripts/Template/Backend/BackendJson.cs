using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MiniGameKit.Backend
{
    /// <summary>Object boundaries for cloud transport. Local JSON text is never a wire field.</summary>
    internal static class BackendJson
    {
        internal static JObject ParseObject(string json)
        {
            try
            {
                using (var input = new StringReader(json ?? string.Empty))
                using (var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 })
                {
                    var value = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (reader.Read()) throw new FormatException("Unexpected content after JSON object.");
                    return value;
                }
            }
            catch (JsonException error) { throw new FormatException("Invalid JSON object; original data retained.", error); }
        }

        internal static JObject ParseGameData(string json)
        {
            var value = ParseObject(json);
            ValidateArchives(value);
            return value;
        }

        private static void ValidateArchives(JToken token)
        {
            if (token is JObject value)
                foreach (var property in value.Properties())
                {
                    if ((property.Name == "level_config_archive" || property.Name == "legacy_payload")
                        && property.Value.Type != JTokenType.Object && property.Value.Type != JTokenType.Null)
                        throw new FormatException("Cloud archives must be JSON objects, not encoded strings.");
                    ValidateArchives(property.Value);
                }
            else if (token is JArray array)
                foreach (var child in array) ValidateArchives(child);
        }
    }
}
