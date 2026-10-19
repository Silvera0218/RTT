# MiniGameKit 0.3.1 小游戏通用框架与模板

基于 Unity `2022.3.62f3c1`、YooAsset `2.3.19` 和微信小游戏 SDK。公共框架提供启动流程、作用域、事件、输入、UI、资源与平台适配；模板提供点击计分、配置表、登录、存档、排行和激励视频示例。

## 快速启动

1. 用指定 Unity 版本打开 `client/`，等待正常导入及脚本编译。
2. 打开 `Assets/Scenes/Bootstrap.unity`，它是 Build Settings 中的启动场景。
3. 当前 Rotation 入口：编辑器及普通平台显示 Loading → 输入测试账号 → Main；微信、抖音通过平台自动登录进入 Main。游戏 ID 为 `1003`，编辑器实际连接测试后端。
4. 登录及构建配置见 [Rotation 登录接入说明](docs/RotationLoginFlow.md)。平台构建前通过 `MiniGameKit/Rotation/Build Profile` 选择 Manual、WeChat 或 Douyin；首次导入后检查四页绑定与三份图集。

模板 Sample 源码和迁移工具保留作参考，当前启动入口已不再创建示例计分 UI；不要对现有 Rotation 入口执行模板迁移覆盖。

入口预制体和配置已经提供，现有模板无需先执行迁移菜单。旧 `Assets/Scenes/Sample.unity` 是历史资产，已退出启动列表。LoadingView 使用模板中文字体；Sample 是代码创建的基础 UI 示例，正式页面需自行接入字体、安全区及生命周期。

## 目录与程序集

路径相对于 `client/Assets`：

| 职责 | 目录 | 程序集 |
| --- | --- | --- |
| 通用接口 | `Scripts/Core/Contracts` | `MiniGameKit.Core.Contracts` |
| DI、事件、池、输入、存储 | `Scripts/Core` | `MiniGameKit.Core` |
| 应用入口与有序启动/关闭 | `Scripts/Systems/Runtime/Application` | `MiniGameKit.Application` |
| 六层 UI、加载、绑定、安全区 | `Scripts/UI/Framework` | `MiniGameKit.UI` |
| YooAsset 适配 | `Scripts/Systems/Remote` | `MiniGameKit.Assets.YooAsset`；微信文件系统为 `YooAsset.MiniGame` |
| 微信安全区 | `Scripts/Wechat` | `MiniGameKit.Wechat` |
| 可选 Spine 场景动画 | `Scripts/Systems/Spine` | `MiniGameKit.Animation.Spine` |
| 模板业务与辅助能力 | `Scripts/Template` | `MiniGameKit.Template` |
| 模板构建、资源、入口预设 | `Editor/Template` | `MiniGameKit.Template.Editor`、`MiniGameKit.Template.Bootstrap.Editor` |
| 通用 Editor 工具 | `Editor/MiniGameKit`、`Editor/UI`、`Editor/YooAsset` | 各自 Editor 程序集 |

`Scripts/Template` 内分为 `Sample / Backend / Ads / DataModel / Camera / UI / Runtime / Wechat`。生成行类型保留在 `YooAssets/DefaultPackage/Config/Json/DataModel`，通过 asmref 纳入 Template。

新增业务放入 Template 或独立业务 asmdef；Scripts 根不再默认收纳业务。公共程序集不能引用 Template。移动文件必须同步移动 .meta。共享目录与已有 GUID 保持兼容；当前维护补丁以本仓库为准，与来源库同步时先审查差异，不能用旧同步脚本覆盖本地修复。

## 配置来源

路径相对于 `client/Assets`：

| 用途 | 资产 | 类型 |
| --- | --- | --- |
| gameId、API、登录、HTTP 超时 | `Resources/MiniGameKitSettings.asset` | `MiniGameKit.MiniGameKitSettings`（模板后端） |
| YooAsset 包名、CDN、资源超时、主场景 | `Resources/Config/MiniGameKitSettings.asset` | `MiniGameKit.Assets.YooAsset.MiniGameKitSettings` |
| 页面地址、层级 | `Resources/Config/UIConfig.asset` | `MiniGameKit.UI.UIConfig` |
| 激励视频 | `Resources/Config/RewardedAdSettings.asset` | `MiniGameKit.Ads.RewardedAdSettings` |

后端设置的旧资源字段只供迁移使用。两种 Settings 保留类型和资产兼容，同时引用时使用类型别名。Android 应用包名在 Player Settings 中设置，与 YooAsset 包名、构建输出文件名相互独立。

模板地址为 `Scenes/SampleScene`、`UIPrefab/LoadingView`、`Config/ItemCfgs`、`Config/ConstCfgs`；Loading key 为 `sample.loading`。玩法配置通过 cehua_config 的 Excel 生成链路维护。

## 构建与可选依赖

- Android：先修改 Player Settings 的 Package Name。默认 `com.example.minigamekit` 或空包名停止构建并提示改名；开发窗口在切平台/资源构建前检查，标准 Build Settings 与脚本 BuildPipeline 由构建预处理检查。batchmode 输出错误而不弹窗。
- `MiniGameKit/Fix Android Build Settings` 只补齐网络权限，保留包名和方向。
- `MiniGameKit/Template/Configure Collectors` 配置模板资源；`MiniGameKit/Template/Release Center` 提供候选包、OBS 发布和微信构建。新游戏须替换示例地址与预设。
- 微信 SDK 固定到提交 `ede3ca53521b0c8749c0d29e5d485434f92b6404`。完整模板声明了 SDK 依赖；裁剪微信能力须同步调整 Template/Editor 引用及平台代码。
- Spine SDK 为 `3.8 / 2021-11-10`，模板不附带业务骨骼。Spine、OBS 发布、PSD、Hierarchy 工具的可选范围见抽离清单。

## 文档入口

- [模块速查与新游戏接入清单](docs/模块速查与接入清单.md)
- [源码抽离与依赖边界](client/Assets/Docs/MiniGameKit-Framework-Extraction.md)
- [目录迁移与升级说明](client/Assets/Docs/MiniGameKit-Template-Migration.md)
- [Editor 菜单与构建说明](client/Assets/Docs/Editor-Tools.md)
- [输入](client/Assets/Docs/MiniGameKit-Input.md)、[Spine](client/Assets/Docs/MiniGameKit-Spine.md)、[Spine SDK 补丁](client/Assets/Spine/FRAMEWORK-INTEGRATION.md)
- [本仓库验证工具](tools/README.md)
- [0.3.0 历史验证记录](docs/minigame-framework-sync-verification.md)、[历史逐文件清单](docs/minigame-framework-sync-0.3.0.json)
- [0.3.1 维护验证记录](docs/framework-maintenance-verification.md)

静态检查与非 Unity 编译不等于 Unity 导入、Prefab 序列化、Play Mode、微信真机或发布验收。
