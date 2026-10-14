using System.Collections.Generic;

namespace MiniGameKit.Application
{
    /// <summary>
    /// Extends a generic application scope with one product module.
    /// The coordinator owns ordering and lifecycle; modules own their product services and startup work.
    /// </summary>
    public interface IApplicationModule
    {
        string Id { get; }

        void RegisterServices(MiniGameKit.Core.IServiceRegistry registry);

        IEnumerable<IStartupStep> CreateStartupSteps();

        void OnApplicationPause(bool paused);

        void OnApplicationQuit();

        void Shutdown();
    }
}
