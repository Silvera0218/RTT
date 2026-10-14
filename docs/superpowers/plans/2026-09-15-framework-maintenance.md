# 通用模板审查问题处理计划

范围：执行用户批准的全部审查整改，以及 Android 初始包名构建拦截。

1. 修复 `ServiceScope.Dispose`：逆序尝试全部释放，清空持有引用，保留首个异常，重复释放安全。以真实源码故障注入验证。
2. 修改 Android 工具：仅补齐网络权限，保留包名、屏幕方向；开发构建在切平台和资源构建前校验，Unity 构建预处理覆盖标准窗口及脚本构建。默认包名或空包名停止构建并提示设置位置，batchmode 不弹窗。
3. 将模板 Sample、Backend、Ads、Camera、DataModel、UI 和 Runtime 辅助集中到 `Scripts/Template`；模板 asmdef 随之收拢。保留所有已有 `.meta`、程序集名、namespace、序列化类型与资源地址。模板 Editor 入口收拢到 `Editor/Template`；共享目录保持原路径。
4. 重写模块接入清单及模板工具说明，整理 Input/Spine/抽离文档、README 与迁移记录，区分公共 API、模板预设和历史源仓库记录。明确两份设置、替换 Sample 的顺序。
5. 提供本仓库的静态结构校验及非 Unity 编译工具。验证迁移 GUID、程序集归属/依赖、文档链接、行为回归与 Editor/WebGL 条件源码编译。

边界：不运行 Unity、构建、上传或发布；不自动提交；已有工作区改动保留。新增目录元数据由 Unity 正常导入生成，不伪造 GUID。行为测试放本机临时目录。

执行结果：上述五项代码、目录、文档及离线验证工作已完成，具体证据和待 Unity 验收内容见 [维护验证记录](../../framework-maintenance-verification.md)。
