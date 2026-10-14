using System.Collections.Generic;

namespace MiniGameKit.UI.Controls
{
    public interface IDataProvider<T>
    {
        int Count { get; }
        T GetItem(int index);
        void SetData(IList<T> data);
        void Insert(int index, T data);
        void RemoveAt(int index);
        void Clear();
    }

    public sealed class ListDataProvider<T> : IDataProvider<T>
    {
        private readonly List<T> _items = new List<T>();

        public int Count => _items.Count;

        public T GetItem(int index)
        {
            return _items[index];
        }

        public void SetData(IList<T> data)
        {
            _items.Clear();
            if (data == null)
            {
                return;
            }

            for (int i = 0; i < data.Count; i++)
            {
                _items.Add(data[i]);
            }
        }

        public void Insert(int index, T data)
        {
            _items.Insert(index, data);
        }

        public void RemoveAt(int index)
        {
            _items.RemoveAt(index);
        }

        public void Clear()
        {
            _items.Clear();
        }
    }
}

