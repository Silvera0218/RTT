namespace MiniGameKit.UI.Controls
{
    public interface ICellBinder<T>
    {
        void Bind(ScrollCellBase cell, int index, T data);
        void Unbind(ScrollCellBase cell);
    }
}

