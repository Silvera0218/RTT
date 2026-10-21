# MiniGameKit 源码抽离清单（0.3.1）

本清单用于从当前框架模板复制公共能力到新游戏。禁止整体复制 Assets/Scripts 来解决依赖问题；Template 为示例业务，不属于公共框架。公共目录保留来源布局及已有 GUID，当前 ServiceScope 与文档维护补丁以本仓库为准。

## 版本与复制规则

- Unity：2022.3.62f3c1；YooAsset：2.3.19。
- 微信 SDK：提交 ede3ca53521b0c8749c0d29e5d485434f92b6404；OBS SDK：3.22.11.4。
- 复制源码、asmdef、已有 .meta，保留 GUID；新增文件/目录元数据由 Unity 正常导入生成。
- 不复制另一个项目的业务表、账号配置、应用标识、发布凭据或机器缓存。
- 结构版本 0.3.1：当前模板目录已收拢，旧目录映射见迁移说明。升级时同步修订脚本工具中的路径。

## 必需白名单

下列目录逐项复制，附带目录 .meta 及内部文件元数据，不扩大成整个 Scripts 或 Systems：

- Assets/Scripts/Core/Contracts
- Assets/Scripts/Core/DependencyInjection
- Assets/Scripts/Core/Events
- Assets/Scripts/Core/Input
- Assets/Scripts/Core/Lifecycle
- Assets/Scripts/Core/Pooling
- Assets/Scripts/Core/Procedure
- Assets/Scripts/Core/Randomness
- Assets/Scripts/Core/Services
- Assets/Scripts/Core/Storage
- Assets/Scripts/Core/AssemblyInfo.cs 及 .meta
- Assets/Scripts/Core/MiniGameKit.Core.asmdef 及 .meta
- Assets/Scripts/Systems/Runtime/Application
- Assets/Scripts/UI/Framework
- Assets/Editor/MiniGameKit
- Assets/Editor/UI

以上实际包含八个程序集：

| 类型 | 程序集 |
| --- | --- |
| Runtime | MiniGameKit.Core.Contracts、MiniGameKit.Core、MiniGameKit.UI、MiniGameKit.Application |
| Editor | MiniGameKit.Editor、MiniGameKit.Editor.Bootstrap、MiniGameKit.Editor.UI、MiniGameKit.UI.LoopScroll.Editor |

Bootstrap Editor 位于 Editor/MiniGameKit/Bootstrap；LoopScroll Editor 位于 UI/Framework 内。UI 与相关 Editor 程序集需要 UGUI、TextMeshPro。Core.Contracts 不依赖业务，部分契约包含 Unity 类型。

## 可选模块与依赖

| 能力 | 路径（附带已有 .meta） | 程序集/依赖 |
| --- | --- | --- |
| YooAsset Runtime | Assets/Scripts/Systems/Remote/Assets，父级 MiniGameKit.Assets.YooAsset.asmdef | MiniGameKit.Assets.YooAsset → Core.Contracts、YooAsset |
| YooAsset Editor | Assets/Editor/YooAsset | MiniGameKit.Editor.YooAsset → YooAsset.Editor |
| 微信文件系统 | 上述 Assets/Wechat 子目录 | YooAsset.MiniGame → YooAsset、Wx，WebGL + ROTATION_WECHAT |
| 微信构建 | 上述 Editor/YooAsset/Wechat 子目录 | MiniGameKit.Editor.Wechat → Assets.YooAsset、WxEditor |
| OBS 发布 | 上述 Editor/YooAsset/Publish 与 ThirdParty | MiniGameKit.Editor.YooAsset.Publish，Editor-only OBS 插件 |
| 微信安全区 | Assets/Scripts/Wechat | MiniGameKit.Wechat → Core.Contracts、Wx |
| Spine 场景动画 | Assets/Scripts/Systems/Spine | MiniGameKit.Animation.Spine → Core.Contracts、spine-unity |

完整 YooAsset 路径包含两个基础适配程序集及微信文件系统、微信构建、OBS 发布三个扩展程序集，共五个。只选择基础 YooAsset 时应排除 Wechat、Publish、ThirdParty 扩展子目录及其 .meta；保留选择模块所需的依赖。Application 只依赖 IAssetService，目标也可提供其他实现。

Spine SDK 位于 Assets/Spine/Runtime、Assets/Spine/Editor，版本 3.8 / 2021-11-10。选择运行时模块时提供匹配的 Runtime；导入新美术还需配套 Editor。保留许可证、材质、Shader、已有 GUID，不复制第二份 SDK。目标动画地址、图集依赖、失败回退由业务维护，见 [Spine](MiniGameKit-Spine.md)。

独立开发工具：Assets/Editor/HierarchyRename 与 Packages/com.ai-psd.prefab-tool。PSD 包自身为嵌入包，需要在目标 manifest 中声明；程序集引用 UGUI。完整模板附带这些工具，最小框架按需选择。

## 模板与项目组合

以下属于当前模板专有内容，复制公共框架时不带入：

- Assets/Scripts/Template，以及该目录的 MiniGameKit.Template.asmdef。
- Assets/Editor/Template，包括 Sample 入口迁移、构建窗口、平台辅助和资源预设。
- Assets/YooAssets/DefaultPackage 的示例场景、UI 和配置；生成类型的 Template asmref。
- 项目 AppRoot 变体、Bootstrap、Resources 配置、ProjectSettings 及发布参数。

完整复制模板作为起点时这些内容可以保留，随后按照 [接入清单](../../../docs/模块速查与接入清单.md) 替换。单独复制公共模块时需自行创建项目入口、UIConfig、资源设置、场景安装器及必需地址校验。

共享基础 prefab 为 Assets/Resources/Prefabs/MiniGameKit/ApplicationRoot.prefab 与 UIRoot.prefab。选择复用这套入口时连同已有 .meta 复制，并建立自己的项目变体；不能从不同来源重复引入相同 GUID。它们不等于项目 AppRoot、场景和配置。

依赖方向：业务组合层依赖 Application/UI/所选资源与平台适配器；Application 依赖 Core、Contracts、UI；Core/UI 依赖 Contracts。公共模块不得引用 Template 或其他游戏程序集。

## Editor 接入责任

| 公共实现 | 项目责任 |
| --- | --- |
| DirectorySpriteAtlasService | 提供目录、打包参数、过滤与备份范围 |
| YooAssetCollectorService / BuildService / AddressValidator | 提供包名、规则、原生构建参数、必需地址及事务保存 |
| YooAssetCandidateService / ReleaseCenterWindow | 项目适配器连接构建、发布设置和允许输出目录 |
| BootstrapPrefabMigration | 项目适配器指定入口类型、资产、引用与升级步骤 |

本模板对应实现位于 Editor/Template，实际菜单见 [Editor 工具](Editor-Tools.md)。旧 YooAsset 规则/菜单名称作为兼容入口保留，内部转到 TemplateAddressRule 与 TemplateYooAssetBuild；不包含 PhotonDrift 项目菜单、地图、船表或发布适配器。

## 生命周期与验证

项目入口继承 ApplicationRootBase，提供 AppServiceContext、IApplicationModule；模块注册业务服务并提供 IStartupStep。框架负责启动顺序、取消、逆序回滚和关闭。持有者负责资源句柄、订阅和页面释放；输入 Reset、存档 schema、退出持久化由业务明确接入。

ServiceScope 逆序尝试释放全部服务，完成后重抛首个异常，重复 Dispose 安全。新游戏的服务 Shutdown/Dispose 同样应容忍部分初始化状态。

本仓库使用 [验证工具](../../../tools/README.md)，不要求来源仓库存在。共享源码同步仍需逐文件比较，不能把来源库历史测试或内容一致性结果当作当前验证；Unity、资源构建、真机与发布分别验收。

## 版本记录

- 0.3.1：修复 ServiceScope 释放容错；模板目录与程序集入口收拢；Android 初始包名阻止构建且不覆盖身份/方向；接入文档本地化；新增本仓库静态验证工具。公共 namespace、签名、已有 GUID、资源地址保持兼容。
- 0.3.0：ApplicationRootBase、共享基础 prefab、Bootstrap Editor 迁移和模板应用模块接入，必需程序集增至八个。
- 0.2.0：输入契约、采集、手势、缓存与 SO 配置。
- 0.1.0：七个必需程序集和两个基础 YooAsset 适配程序集；UI key、业务档案边界、资源作用域和事务 Editor 基础设施。

程序集名、public namespace、契约、启动语义、UI key 序列化、资源所有权或必需依赖版本改变时，应更新版本与迁移说明。
