using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Animation.Spine
{
    /// <summary>Creates caller-owned Spine displays. Invoke on Unity's main thread with an initialized asset service.</summary>
    public interface ISpineAnimationService
    {
        /// <summary>
        /// Loads a SkeletonDataAsset and initializes its mesh under parent. The returned root is inactive;
        /// the caller selects an animation and lays it out before activating it, and must dispose it when finished.
        /// Cancellation applies to loading only; it does not dispose a successfully returned instance.
        /// </summary>
        Task<ISpineAnimationInstance> LoadAsync(string address, Transform parent, CancellationToken cancellationToken);
    }
}
