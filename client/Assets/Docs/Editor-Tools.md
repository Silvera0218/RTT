# MiniGameKit 模板 Editor 工具（0.3.1）

以下为当前模板实际注册的菜单。通用服务位于 Editor/MiniGameKit、Editor/UI、Editor/YooAsset；模板预设和旧入口适配集中到 Editor/Template。原公开类名、namespace 和已有 GUID 保留。

| 菜单 | 用途 |
| --- | --- |
| `Tools/MiniGameKit/Bootstrap/Preview Migration` | 预览模板入口迁移 |
| `Tools/MiniGameKit/Bootstrap/Apply Migration` | 生成/验证模板 AppRoot、场景和配置；已有模板通常无需执行 |
| `Tools/MiniGameKit/Bootstrap/Rollback Last Migration` | 校验后撤销该 Unity 菜单事务 |
| `MiniGameKit/Template/Configure Collectors` | 配置模板资源分组并验证四个必需地址 |
| `MiniGameKit/Template/Release Center` | 候选包、OBS 发布和微信构建 |
| `MiniGameKit/Wechat/Build Mini Game Package` | 通用微信构建入口 |
| `MiniGameKit/Build/Android Dev...` | 构建 Android 开发包 |
| `MiniGameKit/Build/Windows Dev...` | 构建 Windows 开发包 |
| `MiniGameKit/Fix Android Build Settings` | 仅开启 Android 网络权限 |
| `MiniGameKit/UI/Hierarchy Rename Mode` | Hierarchy 重命名 |
| `MiniGameKit/UI/PSD/Generate Prefab From JSON` | 嵌入 PSD 包工具 |

兼容入口仍可使用：`MiniGameKit/YooAsset/Configure DefaultPackage Collectors`、`Validate Remote Split`、`Build WebGL Remote Package`，均调用模板预设。

Project 右键 GrayUITool 的图片、Spine、去重工具和 Hierarchy 的 Copy Path / UI 位置尺寸命令仍保留。`微信小游戏/压缩首包资源(WebGL)` 为模板优化入口，WebGL 构建也有预处理优化；`微信小游戏/修复首包资源分包加载(本地调试)` 是手动兼容补丁，不自动监听导出。微信 SDK 自带菜单由 SDK 提供。

## Android 包名检查

设置位置：`Project Settings > Player > Android > Other Settings > Identification > Package Name`。

- `com.example.minigamekit` 或空值会阻止 Android 构建，提示修改包名。
- 开发窗口在切换平台、构建 YooAsset 和创建输出目录前检查。
- `TemplateAndroidBuildPreprocessor` 覆盖标准 Build Settings 及脚本 BuildPipeline 调用，callbackOrder 为 -20000。
- 交互模式弹提示；batchmode 仅抛出 BuildFailedException，供构建进程报告失败。
- 检查不自动改名，修复菜单只补网络权限，不覆盖屏幕方向；Windows/WebGL 不受 Android 包名限制。
- Output Package Name 是输出文件名；YooAsset PackageName 是资源包名，均不能代替 Android 应用标识。

## 模板和通用工具边界

TemplateYooAssetBuild 持有 SampleScene、LoadingView、示例表和 DefaultPackage 目录预设。新游戏替换它的必需资产与地址，不要从旧 PhotonDrift 文档复制不存在的菜单。模板资源规则保留序列化类名；收集器、字体、资源地址和 prefab GUID 在目录整理中没有改动。

Editor/Template/Sample 独立编译到 MiniGameKit.Template.Bootstrap.Editor，并引用 Sample 类型；删除 Sample 前必须一起处理。其余模板工具编入 MiniGameKit.Template.Editor，通用 Editor 模块不反向引用模板。

## 验证

本仓库命令和前置条件见 [验证工具](../../../tools/README.md)。工具菜单显示、窗口交互、资源导入、真实 Android/微信构建及 OBS 发布必须分别验收。历史来源项目的 PhotonDrift 菜单和 tests/ 命令不属于本模板。
