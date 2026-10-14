# Spine 3.8 框架集成补丁

- 上游版本见 `version.txt`（spine-unity 3.8 / 2021-11-10）。
- `Runtime/spine-unity.asmdef` 增加 `UnityEngine.UI` 引用，因为同程序集的 `SkeletonGraphic` 使用 UGUI 的 `MaskableGraphic`、`CanvasUpdate` 和 `RawImage`。
- `Editor/spine-unity-editor.asmdef` 同样声明 `UnityEngine.UI`，使检查器能够解析继承自 UGUI 的 SkeletonGraphic 类型。
- 不修改上游动画运行时代码或数据格式。升级 SDK 时核对新版 asmdef 是否已声明 UGUI 引用，再决定是否重放此补丁。
- 按真实程序集边界的非 Unity 编译用于核对引用；Unity 导入、Spine 资源导入/播放及目标平台仍需单独验收。
