# MiniGameKit 可选 Spine 场景动画

MiniGameKit.Animation.Spine 位于 Scripts/Systems/Spine，依赖 Core.Contracts 与 spine-unity。通过 IAssetService 加载 SkeletonDataAsset，使用场景 SkeletonAnimation 播放；不包含 SkeletonGraphic UI 封装或业务资源映射。

## 接入与所有权

- 使用已初始化的 IAssetService 创建 SpineAnimationService，在主线程调用 LoadAsync(address, parent, cancellationToken)。
- 返回 ISpineAnimationInstance，提供 Root、InitialBounds、Play、Stop、SetPaused、Speed、SetSorting、Dispose。
- Root 返回时未激活，调用方选择动画、设置位置尺寸与排序后再激活。
- 实例持有场景对象和资源句柄，页面/战斗结束时必须 Dispose。失败和取消路径释放已取得的资源；成功返回后取消原 token 不会自动销毁实例。
- Stop 保留姿态并停止更新；SetPaused(false) 不会重新启动已 Stop 的动画。
- 不建立跨局缓存或对象池；不提前释放仍被实例使用的资源。

## 模板资源收集

当前模板不包含业务骨骼或预置 Spine 收集组。若创建 `Assets/YooAssets/DefaultPackage/Spine` 后执行模板 Configure Collectors，TemplateYooAssetBuild 会按当前模板预设添加 SpineAssets 分组，使用 CollectAll、PackSeparately、TemplateAddressRule；它不是来源项目的骨骼专用过滤规则。

新游戏应明确把 SkeletonDataAsset 作为播放入口，并按实际需要提供骨骼过滤规则及打包策略。Atlas、材质、纹理、bytes/JSON 应随依赖收集并验证；不要把原始图片或骨骼 bytes 当作本服务的 address。

来源项目 PhotonDrift 曾按 ship_icon 映射 Spine 地址，并提供飞船缩放、图片回退与船表配置。这些属于外部业务示例，不在本模板中，也不构成本模板的验收条件。

## 性能和版本

每次使用周期只加载和创建一次，复用组件并使用 SDK 正常更新。避免每帧 SetAnimation、查询组件、重算 Bounds；保持正常帧率。暂停时禁用 SkeletonAnimation 并保留状态，恢复继续播放。使用共享材质，避免 Renderer.material 隐式复制材质。

SDK 为 `spine-unity 3.8 / 2021-11-10`，版本见 Assets/Spine/version.txt，程序集修补见 [集成补丁](../Spine/FRAMEWORK-INTEGRATION.md)。普通导入设置不改版本头；独立的 3.8.75 → 3.8.99 修补只修改标记，不转换数据格式。正式数据应由匹配版本编辑器导出。

## 验证

命令见 [验证工具](../../../tools/README.md)。来源仓库的 SpineService.Runner、BattleShipSpine.Runner 和 tests/ 脚本不在本仓库。

Unity 验证自己的动画循环、排序、尺寸、暂停恢复、加载取消、失败释放和连续创建/销毁。重新生成资源包后，在目标平台检查图集、材质、Shader 和骨骼依赖。Profiler 记录主线程、GC、Draw Call 和纹理内存；编译通过不能代替真机或性能验收。
