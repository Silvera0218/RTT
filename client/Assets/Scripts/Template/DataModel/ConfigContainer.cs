using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Data
{
    public abstract class ConfigContainer : IConfigContainer
    {
        private const string DefaultJsonRoot = "Config/Json";

        private readonly IConfigAssetProvider assetProvider;
        private bool disposed;

        protected ConfigContainer(IConfigAssetProvider assetProvider)
        {
            this.assetProvider = assetProvider ?? throw new ArgumentNullException(nameof(assetProvider));
        }

        public string ConfigName => GetConfigName();
        public bool IsLoaded { get; protected set; }

        public abstract Task LoadAsync(CancellationToken ct = default);

        public void Unload()
        {
            if (disposed)
            {
                return;
            }

            ClearData();
            IsLoaded = false;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            Unload();
            disposed = true;
        }

        protected async Task<T> LoadObjectAsync<T>(CancellationToken ct = default)
            where T : class
        {
            string assetKey = BuildAssetKey();
            TextAsset textAsset = null;
            try
            {
                textAsset = await assetProvider.LoadTextAssetAsync(assetKey, ct);
                string json = RequireJsonText(textAsset, assetKey);
                T value = JsonUtility.FromJson<T>(json);
                if (value == null)
                {
                    throw new InvalidOperationException("Config file deserialize failed: " + assetKey);
                }

                return value;
            }
            finally
            {
                if (textAsset != null)
                {
                    assetProvider.Release(assetKey);
                }
            }
        }

        protected async Task<TRow[]> LoadArrayAsync<TRow>(CancellationToken ct = default)
            where TRow : class
        {
            string assetKey = BuildAssetKey();
            TextAsset textAsset = null;
            try
            {
                textAsset = await assetProvider.LoadTextAssetAsync(assetKey, ct);
                string json = RequireJsonText(textAsset, assetKey);
                JsonArrayWrapper<TRow> wrapper = JsonUtility.FromJson<JsonArrayWrapper<TRow>>("{\"Items\":" + json + "}");
                if (wrapper == null || wrapper.Items == null)
                {
                    return Array.Empty<TRow>();
                }

                return wrapper.Items;
            }
            finally
            {
                if (textAsset != null)
                {
                    assetProvider.Release(assetKey);
                }
            }
        }

        protected virtual string BuildAssetKey()
        {
            return DefaultJsonRoot + "/" + ConfigName;
        }

        protected abstract void ClearData();

        public abstract Type GetRowType();

        public virtual Type GetElementType()
        {
            return null;
        }

        public virtual string GetConfigName()
        {
            Type elementType = GetElementType();
            if (elementType != null)
            {
                return elementType.Name + "s";
            }

            Type rowType = GetRowType();
            if (rowType == null)
            {
                throw new InvalidOperationException(GetType().Name + " has no valid row type.");
            }

            return rowType.Name + "s";
        }

        protected void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }
        }

        private static string RequireJsonText(TextAsset textAsset, string assetKey)
        {
            if (textAsset == null || string.IsNullOrWhiteSpace(textAsset.text))
            {
                throw new InvalidOperationException("Config file is empty or missing: " + assetKey);
            }

            return textAsset.text;
        }

        [Serializable]
        private sealed class JsonArrayWrapper<TRow>
            where TRow : class
        {
            public TRow[] Items = Array.Empty<TRow>();
        }
    }

    public abstract class ConfigContainer<TKey, TRow> : ConfigContainer
        where TRow : class
    {
        private static readonly TRow[] EmptyRows = Array.Empty<TRow>();

        protected readonly Dictionary<TKey, TRow> m_Datas = new Dictionary<TKey, TRow>();
        private TRow[] rows = EmptyRows;

        protected ConfigContainer(IConfigAssetProvider assetProvider)
            : base(assetProvider)
        {
        }

        public int Count => m_Datas.Count;

        public override async Task LoadAsync(CancellationToken ct = default)
        {
            ThrowIfDisposed();
            if (IsLoaded)
            {
                return;
            }

            await LoadToDictionaryAsync(ct);
            IsLoaded = true;
        }

        public bool TryGetData(TKey key, out TRow row)
        {
            return m_Datas.TryGetValue(key, out row);
        }

        public virtual TRow GetData(TKey key)
        {
            m_Datas.TryGetValue(key, out TRow row);
            return row;
        }

        public TRow[] GetRowsNoAlloc()
        {
            return rows;
        }

        public IReadOnlyDictionary<TKey, TRow> GetDatas()
        {
            return m_Datas;
        }

        protected override void ClearData()
        {
            m_Datas.Clear();
            rows = EmptyRows;
        }

        protected async Task LoadToDictionaryAsync(CancellationToken ct = default)
        {
            TRow[] loadedRows = await LoadArrayAsync<TRow>(ct);
            m_Datas.Clear();
            rows = loadedRows ?? EmptyRows;

            for (int i = 0; i < rows.Length; i++)
            {
                TRow row = rows[i];
                if (row == null)
                {
                    continue;
                }

                TKey key = GetKey(row);
                if (m_Datas.ContainsKey(key))
                {
                    throw new InvalidOperationException("Config primary key duplicated: " + ConfigName + ", key=" + key);
                }

                m_Datas.Add(key, row);
            }
        }

        protected abstract TKey GetKey(TRow row);

        public override Type GetRowType()
        {
            return typeof(TRow);
        }

        public override Type GetElementType()
        {
            return typeof(TRow);
        }
    }

    public abstract class ConstConfigContainer<T> : ConfigContainer
        where T : class
    {
        private T value;

        protected ConstConfigContainer(IConfigAssetProvider assetProvider)
            : base(assetProvider)
        {
        }

        public T Value => value;

        public override async Task LoadAsync(CancellationToken ct = default)
        {
            ThrowIfDisposed();
            if (IsLoaded)
            {
                return;
            }

            value = await LoadObjectAsync<T>(ct);
            IsLoaded = true;
        }

        protected override void ClearData()
        {
            value = null;
        }

        public override Type GetRowType()
        {
            return typeof(T);
        }

        public override string GetConfigName()
        {
            return typeof(T).Name + "s";
        }
    }
}
