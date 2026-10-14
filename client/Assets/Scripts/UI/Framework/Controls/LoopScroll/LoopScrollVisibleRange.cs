namespace MiniGameKit.UI.Controls
{
    public readonly struct LoopScrollVisibleRange
    {
        public LoopScrollVisibleRange(int startIndex, int endIndex)
        {
            StartIndex = startIndex;
            EndIndex = endIndex;
        }

        public int StartIndex { get; }
        public int EndIndex { get; }
        public bool IsValid => EndIndex >= StartIndex;
    }
}

