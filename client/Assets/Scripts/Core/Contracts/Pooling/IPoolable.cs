namespace MiniGameKit.Core
{
    /// <summary>定义可复用对象进入和离开活跃状态时必须完成的重置契约。</summary>
    public interface IPoolable
    {
        /// <summary>对象从池中取出后调用；实现应恢复本次使用需要的初始状态。</summary>
        void OnRent();

        /// <summary>对象归还池前调用；实现应清除所有跨次使用的临时状态。</summary>
        void OnReturn();
    }
}
