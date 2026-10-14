# 本仓库验证工具

以下命令均从本仓库根目录运行，不启动 Unity。

## 结构检查

需要 Python 3（仅标准库）：

```powershell
python -B -X utf8 tools/validate_framework_structure.py
```

检查 Assets 内程序集/asmref、依赖环、公共层反向引用模板、Scripts/Editor 源码归属、重复 GUID、脚本元数据、当前文档链接。缺少的新目录 .meta 单独报告，留待 Unity 正常导入；不伪造 GUID。外部 SDK 引用和序列化 fileID 不由此检查证明。

## 按实际程序集编译源码

需要 .NET SDK 8、对应版本 Unity 的 Editor/Data/Managed，以及正常导入后本项目 Library/PackageCache 和 Library/ScriptAssemblies。没有依赖缓存时先正常打开项目导入，不能把缺 DLL 当成源码错误。

```powershell
python -B -X utf8 tools/check_minigame_framework.py --unity-managed "C:/Program Files/Unity/Hub/Editor/2022.3.62f3c1/Editor/Data/Managed" --mode editor
python -B -X utf8 tools/check_minigame_framework.py --unity-managed "C:/Program Files/Unity/Hub/Editor/2022.3.62f3c1/Editor/Data/Managed" --mode webgl
```

按本机安装位置修改 --unity-managed。默认 client 为本仓库 client，输出 client/Temp/FrameworkCheck/{editor,webgl} 的 build.log、report.json 与临时 csproj。可用 --client、--output-dir 指定路径；--generate-only 仅生成编译工程。

默认使用目标项目自己的依赖缓存；只有显式传 --reference-client 才从另一项目补齐缓存。工具源于原框架检查器，本地版本按当前模块边界独立维护，不要求存在 Drift 仓库。

report.json 列出实际从源码重编译的程序集、复用的缓存 DLL、未解析的上游包元数据及待导入元数据。WebGL 模式只检查条件源码，微信接口可能来自 Editor 缓存，不能替代微信 Player SDK 编译。

## Unity 与设备验收

- 正常导入迁移目录，检查 Missing Script、程序集引用及 prefab。
- Bootstrap 启动、示例按钮、存档、取消、退出清理、UI 安全区及字体。
- Android：初始包名构建应提示并停止；自定义包名构建保留包名/方向。分别验证模板开发窗口和标准 Build Settings；无交互构建应失败且不等待弹窗。
- 实际微信 SDK 解析、构建、真机加载、触摸、切后台、广告与后端联调。

来源仓库 tests/ 下的历史测试未随本模板分发，不能从本仓库直接运行。局部回归结果和执行边界见维护记录；完整 Unity/设备结果需单独记录。
