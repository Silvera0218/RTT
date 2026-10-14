# MiniGameKit 0.3.0 后台验证记录

> 历史快照：本文的源仓库工具、机器路径、目录和计数属于 0.3.0 迁移时点。当前使用说明见 [README](../README.md)，后续整改见 [0.3.1 维护记录](framework-maintenance-verification.md)。历史结果不代表当前代码已重新执行相同验证。

日期：2026-09-15。源项目为 `G:/ai_proj/drift`，目标为 `G:/ai_proj/minigame_common_project`。以下记录框架回同步与随后入口资产迁移时获得的结果；不表示修正文档时重新执行了这些测试。

## 框架代码阶段

- 969 个共享文件的相对路径与内容一致，目标检查的 712 个 GUID 无重复。
- 迁移清单记录 35 个保留 GUID 的资产移动和 101 个目标专有代码、元数据文件；已移除旧脚本的 GUID 在目标序列化资产中无残留引用。
- 实际 asmdef、asmref 边界检查通过，未检测到程序集循环或共享框架对业务的反向引用。
- 两边 `git diff --check` 通过；Git 的换行转换提示不属于差异错误。
- 生命周期 6 项、输入 46 项、安全区 12 项、模板适配 18 项基础逻辑检查通过。
- 抽离清单、输入边界、安全区、资源作用域、编辑器事务共 25 项相关静态检查通过。

| 非 Unity 编译 | 从源码重编译的程序集 | 错误 | 警告 |
| --- | ---: | ---: | ---: |
| Drift Editor | 23 | 0 | 6 |
| Drift WebGL 条件源码 | 11 | 0 | 0 |
| 模板 Editor | 22 | 0 | 56 |
| 模板 WebGL 条件源码 | 10 | 0 | 47 |

警告主要来自序列化 DTO 字段、平台条件分支和既有 Spine Editor 代码，未通过关闭警告掩盖问题。

交叉复核修复了以下问题：模板收集器只定向保存自己的设置资产；回滚保护新增文件与目录 GUID，并过滤已删除的场景；远程特效标签匹配模板收集器；云存档失败时恢复同账号备份，恢复失败时禁止自动覆盖。广告和微信网络请求支持取消并清理迟到回调。

## 后续入口资产迁移

用户随后明确授权离线生成新 `.meta` GUID。共享 UIRoot、ApplicationRoot、两边 AppRoot 变体、目标 Bootstrap、LoadingView、SampleScene、资源设置、UIConfig 与收集器已直接写入，共 65 个资产或元数据文件。

- 982 个共享文件一致，目标检查的 751 个 GUID 无重复。
- YAML 解析、内部及外部 fileID 与 GUID、嵌套继承链、入口字段和六层 UI 静态检查通过。
- 还原 Drift 变体的全部原始序列化字段，与快照比较通过（忽略组件排列顺序）；相机、Canvas 和业务配置值保留。
- 目标的四个资源地址正确。LoadingView 引用模板自己的中文字体，字体源文件包含加载状态所需中文字形。
- 目标现有脚本均已具备 `.meta`；源项目其他并行工作的新脚本不属于本次补齐范围。
- 重复运行离线迁移不修改文件或重新分配 GUID。
- 5 项临时目录故障注入检查通过：中途写入恢复、旧备份兼容、部分完成状态、保护用户修改、回滚中断重试。

## 命令与证据位置

在 Drift 仓库根目录执行入口和共享文件检查：

```powershell
python -B -X utf8 tools/validate_minigame_entry_assets.py --target G:/ai_proj/minigame_common_project/client
python -B -X utf8 tools/validate_minigame_sync.py --target G:/ai_proj/minigame_common_project/client
```

入口校验器依赖 PyYAML；本次仅安装在源项目 `client/Temp/FrameworkSync/python-deps`，未增加游戏运行时依赖。

非 Unity 编译的 `build.log` 和 `report.json` 位于源项目 `client/Temp/FrameworkSync/{drift,minigame_common_project}-{editor,webgl}`，报告列出重新编译范围和缓存依赖。模板逻辑检查位于目标 `client/Temp/SampleMigrationTests`。

统一离线资产备份位于 `C:/Users/user/AppData/Local/Temp/minigame-entry-offline-tox0_ly2`，路径也记录在源项目 `client/Temp/FrameworkSync/entry-offline-checkpoint.txt`。支持资产检查细节位于目标 `client/Temp/TemplateEntryAssets-20260915-172539/validation.json`。回滚方法见 [迁移说明](../client/Assets/Docs/MiniGameKit-Template-Migration.md)。

## 尚未验证

入口文件与引用已完成后台迁移，未启动或控制 Unity。新增资产的实际导入、Prefab Variant 序列化与显示、Play Mode、微信真机和 OBS 发布仍待用户验收。当前不需要先执行 `Apply Migration`；直接正常导入并打开各自的 Bootstrap 验证。

部分未修改依赖引用缓存 DLL；微信包还有一条上游 asmdef GUID 引用在缓存元数据中无法解析，已记录在 `report.json`。WebGL 条件源码使用缓存的 Editor SDK 接口，不替代微信 SDK 的 Player 程序集编译。
