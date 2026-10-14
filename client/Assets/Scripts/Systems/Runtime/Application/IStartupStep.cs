using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.Application
{
    /// <summary>
    /// Represents one reversible unit of application startup.
    /// Stable identifiers make ordering and diagnostics independent from a concrete product module.
    /// </summary>
    public interface IStartupStep
    {
        string Id { get; }

        string DisplayName { get; }

        float ProgressWeight { get; }

        Task ExecuteAsync(MiniGameKit.Core.IServiceScope serviceScope, CancellationToken cancellationToken);

        Task RollbackAsync(MiniGameKit.Core.IServiceScope serviceScope, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Allows an interactive startup step to defer the shared loading overlay until a later step.
    /// Steps that do not implement this policy keep the default loading-overlay behaviour.
    /// </summary>
    public interface IStartupStepLoadingPolicy
    {
        bool RequiresLoadingOverlay { get; }
    }
}
