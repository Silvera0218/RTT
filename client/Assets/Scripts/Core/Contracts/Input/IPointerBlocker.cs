using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>Injectable UI boundary; Core does not reference the UI implementation.</summary>
    public interface IPointerBlocker
    {
        /// <summary>Returns whether this screen position belongs to a blocking UI target.</summary>
        bool IsBlocked(int pointerId, Vector2 screenPosition);
    }
}
