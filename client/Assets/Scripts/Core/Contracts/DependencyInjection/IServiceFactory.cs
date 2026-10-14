namespace MiniGameKit.Core
{
    public interface IServiceFactory<in TContext>
    {
        IServiceScope CreateScope(TContext context, IServiceScope parent = null);
    }
}
