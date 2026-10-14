using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.Data
{
    public sealed class DataManager : IDisposable
    {
        private readonly Dictionary<Type, IConfigContainer> containers = new Dictionary<Type, IConfigContainer>();
        private readonly IConfigAssetProvider assetProvider;
        private bool initialized;
        private bool disposed;

        public DataManager(MiniGameKit.Core.IAssetService assetService)
            : this(new ResourcesConfigAssetProvider(assetService))
        {
        }

        public DataManager(IConfigAssetProvider assetProvider)
        {
            this.assetProvider = assetProvider ?? throw new ArgumentNullException(nameof(assetProvider));
        }

        public bool IsInitialized => initialized;

        /// <summary>
        /// 注册模板内置的配置表容器。接新游戏时在这里增删自己的表容器即可。
        /// 模板保留了道具表 <see cref="ItemCfgs"/>（对应策划表 D_道具表.xlsx）与常量表
        /// <see cref="ConstCfgs"/>（对应 C_常量表.xlsx）作为示例。
        /// </summary>
        public void RegisterDefaults()
        {
            Register(new ItemCfgs(assetProvider));
            Register(new ConstCfgs(assetProvider));
        }

        public void Register(IConfigContainer container)
        {
            if (container == null)
            {
                throw new ArgumentNullException(nameof(container));
            }

            ThrowIfDisposed();
            Type containerType = container.GetType();
            if (containers.ContainsKey(containerType))
            {
                throw new InvalidOperationException("Config container already registered: " + containerType.FullName);
            }

            containers.Add(containerType, container);
        }

        public async Task InitializeAsync(CancellationToken ct = default)
        {
            ThrowIfDisposed();
            if (initialized)
            {
                return;
            }

            foreach (IConfigContainer container in containers.Values)
            {
                await container.LoadAsync(ct);
                ct.ThrowIfCancellationRequested();
                ThrowIfDisposed();
            }

            initialized = true;
        }

        public TContainer GetContainer<TContainer>()
            where TContainer : class, IConfigContainer
        {
            ThrowIfDisposed();
            if (containers.TryGetValue(typeof(TContainer), out IConfigContainer container))
            {
                return container as TContainer;
            }

            throw new KeyNotFoundException("Config container is not registered: " + typeof(TContainer).FullName);
        }

        public bool TryGetContainer<TContainer>(out TContainer container)
            where TContainer : class, IConfigContainer
        {
            ThrowIfDisposed();
            if (containers.TryGetValue(typeof(TContainer), out IConfigContainer found))
            {
                container = found as TContainer;
                return container != null;
            }

            container = null;
            return false;
        }

        public void UnloadAll()
        {
            if (disposed)
            {
                return;
            }

            foreach (IConfigContainer container in containers.Values)
            {
                container.Unload();
            }

            initialized = false;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            foreach (IConfigContainer container in containers.Values)
            {
                container.Dispose();
            }

            containers.Clear();
            if (assetProvider is IDisposable providerOwner) providerOwner.Dispose();
            else assetProvider.ReleaseAll();
            initialized = false;
            disposed = true;
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(DataManager));
            }
        }
    }
}
