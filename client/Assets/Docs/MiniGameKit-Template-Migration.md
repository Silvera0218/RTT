# MiniGameKit 模板迁移与维护（0.3.1）

## 当前范围

0.3.0 完成公共框架和入口资产导入；0.3.1 修复释放容错、Android 构建前检查，收拢模板目录并同步接入文档。当前公共源码包含本仓库维护补丁，不能假定与来源仓库逐字一致。

本次保持已有脚本、目录和资产 GUID、namespace、运行时程序集名、配置生成路径、资源地址和入口 prefab 不变。新目录的 .meta 由 Unity 正常导入生成。模板 Editor 的旧根目录工具现在编入显式模板 Editor 程序集。

## 目录映射

路径相对于 Assets：

| 旧位置 | 当前位置 |
| --- | --- |
| Scripts/Sample、Backend、Ads、Camera | Scripts/Template 下同名目录 |
| Scripts/Core/DataModel | Scripts/Template/DataModel |
| Scripts/UI 下的 VirtualJoystick、TipsViewController、NonDrawingRaycastGraphic | Scripts/Template/UI |
| Scripts/Systems/Runtime 下的音效、特效、账号辅助 | Scripts/Template/Runtime |
| Scripts/MiniGameKit.Template.asmdef | Scripts/Template/MiniGameKit.Template.asmdef |
| Editor/Sample | Editor/Template/Sample |
| Editor 根的 Android、DevBuild、YooAsset 兼容入口和微信模板辅助 | Editor/Template |

公共 Application、Core、UI/Framework、Wechat、YooAsset 和 Spine 模块位置不变。配置生成行类型仍通过 `YooAssets/DefaultPackage/Config/Json/DataModel/MiniGameKit.Template.asmref` 指向 Template，DataModel 内原 asmref 也保留。

## 旧 API 对照

| 旧 API | 当前方式 |
| --- | --- |
| 静态 EventBus | 注入 IEventBus，持有并释放订阅 |
| Pool/Get/Release | Core/Pooling 的 ObjectPool、IPoolable、TryRent/TryReturn |
| ProcedureMachine | 应用启动使用 IApplicationModule/IStartupStep，业务流程自行实现 |
| UIManager/UIView | UIConfig、IUIViewLoader、IUIService、页面 Component 与 IUIViewLifecycle |
| YooAssetBootstrap/全局缓存 | 项目组合 IAssetService，公共启动初始化，使用方持有资源句柄 |
| SampleApp 自动启动 | SampleApplicationRoot、SampleApplicationModule、SampleSceneInstaller |
| 单份 Settings | 后端 Settings 与资源 Settings 分离 |

完整示例见 [模块清单](../../../docs/模块速查与接入清单.md)。删除运行时 Sample 前，必须替换 AppRoot 组件、主场景安装器、资源预设和 Editor/Template/Sample 的类型引用。

## 入口与迁移工具

现有模板直接导入并打开 Assets/Scenes/Bootstrap.unity，无需再次 Apply Migration。资源入口为 Scenes/SampleScene，Loading key 为 sample.loading、地址为 UIPrefab/LoadingView，示例配置为 Config/ItemCfgs、Config/ConstCfgs。

完整复制模板会带上共享基础 prefab。若修复尚未完成入口迁移的旧模板，先保存/撤销脏场景及 prefab，使用 Tools/MiniGameKit/Bootstrap/Preview Migration 查看范围，再手动 Apply Migration。菜单需要现有共享基础 prefab，失败恢复，重复执行完成迁移只验证。

Unity 菜单备份在 Library/MiniGameKitBootstrap。Rollback Last Migration 会校验后续改动，不能撤销其他工具或手工操作；它也不能撤销本次源码目录整理。

## 历史记录与源仓库同步

0.3.0 的来源库路径、离线入口备份和测试结果保存在 [历史验证记录](../../../docs/minigame-framework-sync-verification.md) 和 [历史清单](../../../docs/minigame-framework-sync-0.3.0.json)。其中旧目录、机器临时路径和工具属于当时快照，不是当前接入步骤。

来源库的 sync_minigame_framework.py、validate_minigame_sync.py、migrate_minigame_entry_assets.py 没有随模板交付。将来源改动同步到当前模板前，先检查 ServiceScope 修复、文档、本地模板目录映射及逐文件差异，不能直接覆盖。此次未修改来源项目。

当前检查命令见 [验证工具](../../../tools/README.md)，结果见 [0.3.1 维护记录](../../../docs/framework-maintenance-verification.md)。Unity 导入/序列化/运行、Android 与微信构建、真机、OBS 发布分别验收。
