# MiniGameKit 0.3.1 维护验证记录

日期：2026-09-15。范围为当前模板仓库，不修改来源项目。此次代码、目录与文档整改完成；实际 Unity 导入/运行与平台构建另行验收。

## 实现

- ServiceScope 在单个服务释放失败后继续逆序清理全部服务，清空持有引用，再重抛首个异常；重复释放安全。
- Android 修复工具仅补网络权限，保留包名和屏幕方向。初始包名 com.example.minigamekit 或空值阻止 Android 构建，交互模式提示修改位置，batchmode 不弹窗。
- 开发构建在切平台、资源构建、输出目录操作前检查；标准 Unity Build Settings 和脚本 BuildPipeline 通过 IPreprocessBuildWithReport 检查。
- 模板运行时集中到 Scripts/Template，模板 Editor 入口集中到 Editor/Template。公共目录保持位置；原有 namespace、运行时程序集名和 GUID 保留，旧根目录 Editor 工具纳入模板 Editor 程序集。
- 更新 README、接入清单、Editor/Input/Spine/抽离/迁移说明及配置工具中的目录注释。两份 Settings 保留兼容，文档明确其职责、类型与资产路径。
- 新增本仓库结构检查与非 Unity 源码编译工具；历史源仓库记录单独标记。

## 静态与行为证据

按本次执行前文件哈希和明确的路径映射比较：90 个已有文件迁移后无缺失，所有原有 .meta、prefab、场景、配置资产内容保持不变。检查时新增 Template/Runtime.meta 和 Template/UI.meta 已存在，本次脚本没有手工生成 GUID；这不代替完整 Unity 导入验收。

Assets 内 21 个程序集未发现内部依赖环或公共层反向引用模板。Scripts/Editor 源码全部具备显式程序集归属，743 个资产 GUID 无重复，脚本 .meta 齐全。外部 SDK 引用不包含在此结构结论内。

- 10 项行为回归通过：多释放异常下的逆序清理、首个异常保留、幂等、父子作用域/别名所有权、Android 身份与方向保留、交互与 batchmode 默认/空包名拦截、自定义包名、非 Android 平台、大小写/空白、开发入口校验。
- 变更前先复现了清理中断、包名覆盖和缺少构建校验。最终回归链接当前真实 ServiceScope/Android 工具源码，Unity Editor 设置和弹窗使用最小替身；真实原生弹窗与构建调度未执行。
- 8 份接入与输入文档 C# 片段通过非 Unity 编译，零错误、零警告；示例业务 Bullet/MyView 及外层参数由检查程序提供，不代表示例资源已创建或运行。
- 结构校验器通过 6 项临时目录验证：正常边界、依赖环、公共层引用模板、重复 GUID、无程序集源码和失效文档链接。

## 非 Unity 编译

使用本项目 PackageCache/ScriptAssemblies 及 Unity 2022.3.62f3c1 的 Managed DLL，运行本仓库 tools/check_minigame_framework.py：

| 模式 | 从源码重编译程序集 | 错误 | 警告 |
| --- | ---: | ---: | ---: |
| Editor | 22 | 0 | 56 |
| WebGL 条件源码 | 11 | 0 | 47 |

警告来自既有序列化 DTO/条件编译分支及 Spine Editor，未关闭警告。编译日志与依赖报告位于本地 `client/Temp/FrameworkMaintenance/{editor-final,webgl-final}`。Temp 为可清理输出，复现命令见 [验证工具](../tools/README.md)。本次行为测试与文档编译工件位于本机独立临时目录，不作为游戏资产或测试包分发。

微信缓存包 WxWasmSDKRuntime.asmdef 有一条未解析的上游 GUID 引用 `39e0a8d734341a748a11d45f50641371`，报告单列此限制。WebGL 消费者源码使用缓存 Editor 构建的 Wx.dll/wx-runtime-editor.dll 接口；没有验证微信 Player SDK 从源码编译。

## 待 Unity 与平台验收

未主动启动、控制 Unity，未运行构建、导出、上传或发布。

1. 正常导入后检查迁移目录、脚本引用、AppRoot 变体、Bootstrap 和 Loading/Sample 场景。
2. 验证单入口、示例交互、存档、取消、退出释放、字体和安全区。
3. 用初始包名分别尝试模板 Android 开发窗口和标准 Build Settings，确认提示与停止；改成自定义包名后验证构建及方向保持。batchmode 单独验证非交互失败。
4. 验证真实微信 SDK 解析、构建、真机触摸/加载/广告/后端，以及需要时的 OBS 发布。

本次未提交 Git；原有工作区改动保留。
