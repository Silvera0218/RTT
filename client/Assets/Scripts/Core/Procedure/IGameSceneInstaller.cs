using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Core
{
    public readonly struct GameSceneContext
    {
        private static readonly Action NoOp = () => { };

        public GameSceneContext(UnityEngine.Camera mainCamera, Transform servicesRoot, Action requestRunRebuild)
            : this(mainCamera, servicesRoot, requestRunRebuild, NoOp)
        {
        }

        /// <summary>
        /// Creates the scene installation context with independent run-rebuild and host-return requests.
        /// </summary>
        /// <param name="mainCamera">The application-owned camera used by the installed scene.</param>
        /// <param name="servicesRoot">The application-owned root for scene services.</param>
        /// <param name="requestRunRebuild">Requests a fresh run without leaving the scene host.</param>
        /// <param name="requestReturnToMain">Requests navigation from the run back to the main view.</param>
        public GameSceneContext(
            UnityEngine.Camera mainCamera,
            Transform servicesRoot,
            Action requestRunRebuild,
            Action requestReturnToMain)
        {
            MainCamera = mainCamera;
            ServicesRoot = servicesRoot;
            RequestRunRebuild = requestRunRebuild ?? NoOp;
            RequestReturnToMain = requestReturnToMain ?? NoOp;
        }

        public UnityEngine.Camera MainCamera { get; }
        public Transform ServicesRoot { get; }
        public Action RequestRunRebuild { get; }

        /// <summary>
        /// Gets the host navigation request used to leave the installed run and return to the main view.
        /// </summary>
        public Action RequestReturnToMain { get; }
    }

    public interface IGameSceneInstaller
    {
        Task InstallAsync(
            IServiceScope applicationScope,
            GameSceneContext sceneContext,
            CancellationToken cancellationToken);

        void Uninstall();
    }
}
