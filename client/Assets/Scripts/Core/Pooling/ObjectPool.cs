using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace MiniGameKit.Core
{
    /// <summary>
    /// 主线程使用的定容通用对象池。资源创建和最终销毁由持有者提供，池本身不依赖 Unity 或资源系统。
    /// </summary>
    public sealed class ObjectPool<T> : IDisposable where T : class, IPoolable
    {
        private readonly Func<T> create;
        private readonly Action<T> destroy;
        private readonly Stack<T> inactive;
        private readonly HashSet<T> all;
        private readonly HashSet<T> active;
        private readonly T[] activeBuffer;
        private readonly int maxCapacity;
        private bool disposed;

        /// <summary>创建一个最多持有 <paramref name="maxCapacity"/> 个对象的池。</summary>
        public ObjectPool(Func<T> create, Action<T> destroy, int maxCapacity)
        {
            this.create = create ?? throw new ArgumentNullException(nameof(create));
            this.destroy = destroy ?? throw new ArgumentNullException(nameof(destroy));
            if (maxCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCapacity), maxCapacity, "对象池容量必须大于零。");
            }

            this.maxCapacity = maxCapacity;
            var comparer = ReferenceComparer.Instance;
            inactive = new Stack<T>(maxCapacity);
            all = new HashSet<T>(maxCapacity, comparer);
            active = new HashSet<T>(maxCapacity, comparer);
            activeBuffer = new T[maxCapacity];
        }

        /// <summary>池当前拥有的对象总数。</summary>
        public int CountAll => all.Count;

        /// <summary>当前已租出的对象数。</summary>
        public int CountActive => active.Count;

        /// <summary>当前可立即复用的对象数。</summary>
        public int CountInactive => inactive.Count;

        /// <summary>在热路径开始前创建指定数量的空闲对象。</summary>
        public void Prewarm(int count)
        {
            ThrowIfDisposed();
            if (count < 0 || count > maxCapacity)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "预热数量必须位于零和最大容量之间。");
            }

            while (all.Count < count)
            {
                T item = CreateItem();
                try
                {
                    item.OnReturn();
                }
                catch
                {
                    DestroyUntracked(item);
                    throw;
                }

                all.Add(item);
                inactive.Push(item);
            }
        }

        /// <summary>尝试租用一个对象；达到最大容量时返回 false。</summary>
        public bool TryRent(out T item)
        {
            ThrowIfDisposed();
            if (inactive.Count > 0)
            {
                item = inactive.Pop();
            }
            else
            {
                if (all.Count >= maxCapacity)
                {
                    item = null;
                    return false;
                }

                item = CreateItem();
                all.Add(item);
            }

            active.Add(item);
            try
            {
                item.OnRent();
                return true;
            }
            catch
            {
                active.Remove(item);
                all.Remove(item);
                T faultedItem = item;
                item = null;
                DestroyUntracked(faultedItem);
                throw;
            }
        }

        /// <summary>尝试归还对象；外部对象或重复归还均返回 false。</summary>
        public bool TryReturn(T item)
        {
            if (disposed || ReferenceEquals(item, null) || !active.Remove(item))
            {
                return false;
            }

            try
            {
                item.OnReturn();
                inactive.Push(item);
                return true;
            }
            catch
            {
                all.Remove(item);
                DestroyUntracked(item);
                throw;
            }
        }

        /// <summary>归还当前全部活跃对象；单个回调失败不会阻断其余对象清理。</summary>
        public void ReturnAll()
        {
            ThrowIfDisposed();
            int count = active.Count;
            active.CopyTo(activeBuffer);
            ExceptionDispatchInfo firstFailure = null;
            for (int index = 0; index < count; index++)
            {
                T item = activeBuffer[index];
                activeBuffer[index] = null;
                try
                {
                    TryReturn(item);
                }
                catch (Exception exception)
                {
                    if (firstFailure == null)
                    {
                        firstFailure = ExceptionDispatchInfo.Capture(exception);
                    }
                }
            }

            firstFailure?.Throw();
        }

        /// <summary>归还活跃对象并最终销毁池拥有的全部对象。</summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            ExceptionDispatchInfo firstFailure = null;
            try
            {
                ReturnAll();
            }
            catch (Exception exception)
            {
                firstFailure = ExceptionDispatchInfo.Capture(exception);
            }

            disposed = true;
            foreach (T item in all)
            {
                try
                {
                    destroy(item);
                }
                catch (Exception exception)
                {
                    if (firstFailure == null)
                    {
                        firstFailure = ExceptionDispatchInfo.Capture(exception);
                    }
                }
            }

            all.Clear();
            active.Clear();
            inactive.Clear();
            Array.Clear(activeBuffer, 0, activeBuffer.Length);
            firstFailure?.Throw();
        }

        private T CreateItem()
        {
            T item = create();
            if (ReferenceEquals(item, null))
            {
                throw new InvalidOperationException("对象池创建函数返回了 null。");
            }

            if (all.Contains(item))
            {
                throw new InvalidOperationException("对象池创建函数返回了已经属于该池的对象。");
            }

            return item;
        }

        private void DestroyUntracked(T item)
        {
            try
            {
                destroy(item);
            }
            catch
            {
                // 生命周期回调的原始异常更能定位池对象为何失效；销毁失败不覆盖它。
            }
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(ObjectPool<T>));
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<T>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(T first, T second)
            {
                return ReferenceEquals(first, second);
            }

            public int GetHashCode(T value)
            {
                return RuntimeHelpers.GetHashCode(value);
            }
        }
    }
}
