using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiniGameKit.UI.Controls
{
    public sealed class RecyclePool
    {
        private readonly RectTransform _parent;
        private readonly Func<RectTransform, ScrollCellBase> _factory;
        private readonly Stack<ScrollCellBase> _pool = new Stack<ScrollCellBase>();

        public RecyclePool(RectTransform parent, Func<RectTransform, ScrollCellBase> factory, int preloadCount)
        {
            _parent = parent;
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));

            for (int i = 0; i < preloadCount; i++)
            {
                Release(Create());
            }
        }

        public ScrollCellBase Get()
        {
            while (_pool.Count > 0)
            {
                ScrollCellBase cell = _pool.Pop();
                if (cell != null)
                {
                    cell.transform.SetParent(_parent, false);
                    cell.gameObject.SetActive(true);
                    return cell;
                }
            }

            ScrollCellBase created = Create();
            created.gameObject.SetActive(true);
            return created;
        }

        public void Release(ScrollCellBase cell)
        {
            if (cell == null)
            {
                return;
            }

            cell.OnRecycle();
            cell.transform.SetParent(_parent, false);
            _pool.Push(cell);
        }

        public void Clear()
        {
            while (_pool.Count > 0)
            {
                ScrollCellBase cell = _pool.Pop();
                if (cell != null)
                {
                    UnityEngine.Object.Destroy(cell.gameObject);
                }
            }
        }

        private ScrollCellBase Create()
        {
            ScrollCellBase cell = _factory(_parent);
            if (cell == null)
            {
                throw new InvalidOperationException("RecyclePool factory returned null cell.");
            }

            return cell;
        }
    }
}

