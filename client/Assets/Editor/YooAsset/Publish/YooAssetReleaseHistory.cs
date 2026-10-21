using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    public static class YooAssetReleaseHistory
    {
        private const string DirectoryPath = "Library/MiniGameKit/YooAssetPublish";
        private const string FilePath = DirectoryPath + "/ReleaseHistory.json";
        private static readonly object Gate = new object();

        public static void Upsert(ReleaseRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.PackageVersion))
                return;
            lock (Gate)
            {
                HistoryFile history = LoadUnsafe();
                List<ReleaseRecord> records = new List<ReleaseRecord>(history.Records ?? Array.Empty<ReleaseRecord>());
                records.RemoveAll(item => item.PackageVersion == record.PackageVersion && item.PointerKey == record.PointerKey);
                records.Insert(0, record);
                if (records.Count > 50)
                    records.RemoveRange(50, records.Count - 50);
                Directory.CreateDirectory(DirectoryPath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(new HistoryFile { Records = records.ToArray() }, true));
            }
        }

        public static ReleaseRecord[] GetAll()
        {
            lock (Gate)
                return LoadUnsafe().Records ?? Array.Empty<ReleaseRecord>();
        }

        public static ReleaseRecord[] GetRecentSuccessful(int maximum = 5)
        {
            List<ReleaseRecord> result = new List<ReleaseRecord>();
            foreach (ReleaseRecord record in GetAll())
            {
                if (string.Equals(record.Status, "Succeeded", StringComparison.Ordinal))
                    result.Add(record);
                if (result.Count >= maximum)
                    break;
            }
            return result.ToArray();
        }

        private static HistoryFile LoadUnsafe()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonUtility.FromJson<HistoryFile>(File.ReadAllText(FilePath)) ?? new HistoryFile();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[MiniGameKitPublish] Ignoring invalid local release history: " + exception.Message);
            }
            return new HistoryFile();
        }

        [Serializable]
        private sealed class HistoryFile
        {
            public ReleaseRecord[] Records = Array.Empty<ReleaseRecord>();
        }
    }
}

