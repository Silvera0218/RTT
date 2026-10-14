#if UNITY_WEBGL && WEIXINMINIGAME
using YooAsset;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    internal sealed class WXFSInitializeOperation : FSInitializeFileSystemOperation
    {
        private readonly WechatFileSystem _fileSystem;

        public WXFSInitializeOperation(WechatFileSystem fileSystem)
        {
            _fileSystem = fileSystem;
        }
        internal override void InternalStart()
        {
            Status = EOperationStatus.Succeed;
        }
        internal override void InternalUpdate()
        {
        }
    }
}
#endif
