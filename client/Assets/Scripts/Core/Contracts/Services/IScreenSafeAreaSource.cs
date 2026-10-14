namespace MiniGameKit.Core
{
    /// <summary>Optional platform metrics source. Failure allows Unity safe-area fallback and later retry.</summary>
    public interface IScreenSafeAreaSource
    {
        bool TryGetSafeArea(bool forceRefresh, out SafeAreaInsets insets);
    }
}
