namespace MiniGameKit.Core
{
    /// <summary>
    /// Registers and resolves services within a composition boundary.
    /// Modules receive this contract so they can extend an existing scope without depending on its implementation.
    /// </summary>
    public interface IServiceRegistry
    {
        void Register<T>(T service) where T : class;

        T Resolve<T>() where T : class;

        bool TryResolve<T>(out T service) where T : class;
    }
}
