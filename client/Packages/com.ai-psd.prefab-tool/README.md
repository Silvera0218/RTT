# Unity PSD Prefab Tool

这个目录用于承载 Unity Editor 插件代码。插件目标是读取 `ui_psd_tool` 生成的 PSD JSON 和已导出的 PNG，在 Unity 编辑器内生成 UGUI + TextMeshPro 预制体。

## 目标

- 从 PSD 资源 JSON 生成 Unity Prefab。
- 保留 PSD 中的可见图层、组结构、层级关系、位置和尺寸信息。
- 根据 JSON 中的结构化字段自动创建 UGUI 组件，例如容器、图片、图标、按钮和文本。
- 让 tag 只表达 JSON 已有字段无法确定的生成策略或项目语义。

## 输入产物

插件主要读取两类产物：

- `*.json`：PSD 资源描述文件，包含画布尺寸、资源列表、图层路径、坐标、尺寸、类型、锚点、tag 和导出路径。
- `*.png`：由 PSD 工具导出的图片资源，路径由 JSON 中每个资源的 `exportPath` 和资源名共同决定。

Unity 插件会读取以下 JSON 字段：

| 字段 | 用途 |
| --- | --- |
| `psd` | 作为默认 Prefab 名称来源 |
| `canvas.width` / `canvas.height` | PSD 坐标转换和顶层内容布局的参考尺寸 |
| `assets[].id` / `name` | 节点识别和 GameObject 命名 |
| `assets[].type` / `isContainer` | 决定基础组件类型 |
| `assets[].layerPath` | 决定父子层级路径 |
| `assets[].anchor` | 决定 RectTransform anchor 和 pivot，默认 `mm` |
| `assets[].bounds` | 决定 RectTransform 位置和尺寸 |
| `assets[].exportPath` | 与 `name + .png` 共同定位 Sprite |
| `assets[].tags` | 只表达额外生成策略或业务语义 |
| `assets[].sliceBorder` | 九宫格 Sprite Border，顺序为 left/right/top/bottom |
| `assets[].text` | 生成 TMP 文本内容、字号、颜色、对齐和字体映射 |
| `assets[].textEdited` / `exportable` | 作为来源状态读取，不直接改变视觉生成 |

## 目标 UI 技术栈

默认生成 Unity UGUI 体系下的预制体：

- `Canvas`
- `RectTransform`
- `UnityEngine.UI.Image`
- `UnityEngine.UI.Button`
- `TextMeshProUGUI`
- `TMP_InputField`
- `ScrollRect`
- `RectMask2D`

## TMP 字体映射

字体映射只读取 `assets[].text.fontFamily`，不新增 JSON schema，也不使用 tag 表达字体。所有字体家族统一使用项目字体 `Assets/YooAssets/DefaultPackage/Fonts/AlimamaUIFont SDF.asset`，不再保留对旧思源或方正字体路径的引用。

项目字体缺失时生成立即失败并报告所需路径，不会静默保留 TMP 默认字体。当前不处理 Outline、Shadow、Brown 等材质或字重。

`TMP_InputField` 内部的 `Text` 和 `Placeholder` 使用同一套映射；如果没有原始字体名，则使用默认字体。

## 组件映射规则

组件生成优先使用 JSON 中的结构化字段，tag 只表达 JSON 无法确定的生成策略或项目语义。

| JSON 字段 | Unity 组件意图 |
| --- | --- |
| `type=group` / `isContainer=true` | 普通容器节点，只生成 `RectTransform` |
| `type=canvas` | 需要额外挂载 `Canvas` 的 UI 节点 |
| `type=image` | 图片节点；`exportable=true` 时绑定 Sprite，运行时动态图片用 `dynamic` / `runtime` / `runtime_sprite` tag 保持为空 |
| `type=icon` | 静态图标节点，生成 `Image` 并绑定 Sprite |
| `type=text` | 文本节点，生成 `TextMeshProUGUI` |
| `type=button` | 按钮节点，生成 `Button`，并根据图片资源设置 target graphic |

位置、尺寸、层级路径、锚点、文本内容、图片路径、按钮、文本、图片、容器等基础类型都不需要 tag。PSD 工具会把这些信息写入 JSON，Unity 插件直接读取这些字段。`layerPath` 推荐保持唯一；重复的叶子视觉节点会生成并给出 warning，重复容器或有子节点的路径会阻止生成。

`anchor` 来自 PSD 图层名称中第一个下划线后的片段，例如 `btn_rt_close` 读取为 `rt`。支持 `rt/rm/rd/mt/mm/md/lt/lm/ld/st/sm/sd/ls/ms/rs/ss`，其中 `s` 表示拉伸，Unity 生成时会同步设置 anchor、pivot 和拉伸偏移。

## Tag 边界

tag 只用于表达额外意图：

| tag | 含义 |
| --- | --- |
| `inactive` | 生成后默认隐藏节点 |
| `ignore` / `skip` | 跳过生成该节点 |
| `template` | 列表模板项，生成后默认隐藏 |
| `slice` / `sliced` | 图片使用 `Image.Type.Sliced`；可通过 JSON `sliceBorder` 设置 Sprite Border 并反向压缩导出图 |
| `raycast` / `no_raycast` | 覆盖默认射线检测策略 |
| `input` | 补齐 TMP_InputField 结构 |
| `scroll` | 补齐 ScrollRect / Viewport / Content 结构 |
| `loop_scroll` | 在 ScrollRect 基础上尝试挂载项目 `UI.LoopScrollView` |
| `mask` | 挂载 `RectMask2D` |
| `tab_group` | 预留给后续页签分组配置 |
| `dynamic` / `runtime` / `runtime_sprite` | `type=image` 保持为空，留给运行时绑定 Sprite |
| `anchor_*` / `pivot_*` | 旧锚点 tag 兼容；当 JSON `anchor` 存在时优先使用 `anchor` |
| `bind:*` / `field:*` | 预留给后续 View 代码生成或字段绑定校验 |

`button`、`text`、`image`、`icon`、`group`、`canvas` 这类重复表达已有 `type` 的 tag 会被忽略并产生 warning。

## 推荐目录结构

```text
Packages/com.ai-psd.prefab-tool/
  README.md
  package.json
  Editor/
    PsdPrefabGenerator.cs
    PsdJsonImporter.cs
    PsdPrefabGenerationWindow.cs
  Runtime/
    PsdUiDocument.cs
  Samples/
    SamplePsdDocument.json
  Documentation~/
    usage.md
```

在多人协作项目中推荐作为 embedded package 放在 `Packages/com.ai-psd.prefab-tool`，并在项目 `Packages/manifest.json` 中使用 `file:com.ai-psd.prefab-tool` 引入。

## 当前实现状态

- 已提供 Unity Package 配置。
- 已提供 JSON 数据结构。
- 已提供 Editor 窗口入口：`Tools > UI PSD > Generate Prefab From JSON`。
- 已提供 Prefab 增量更新生成器，支持容器、图片、图标、按钮、TMP 文本、InputField、ScrollRect 和 Canvas 节点。
- 已提供最简 TMP 字体映射规则。
- 已提供 tag 白名单校验，未知 tag 和重复类型 tag 会给出 warning。
- 已提供示例 JSON 和基础使用文档。

## 2026-05 project defaults

- `Sprite Root`, `Prefab Output`, and `Unknown As Container` are remembered with `EditorPrefs` per Unity project. The retired `Add Canvas To Root` preference is no longer read.
- `Prefab Name` is an optional one-shot override and is not remembered. Leave it empty to use the PSD/JSON file name; fill it to write `{Prefab Output}/{Prefab Name}.prefab` and rename the prefab root.
- Remembered folders are stored as Unity asset-relative paths such as `Assets/GameRes/UI/PsdTest`, not machine-specific absolute paths.
- The default prefab output folder is `Assets/Asset/View`.
- Generation runs a preflight pass before updating or creating the prefab. It fails on invalid JSON, unsafe duplicate structural `layerPath`, or missing exported sprites, and warns about duplicate leaf `layerPath` and zero-size button layers.
- The generator writes to `{Prefab Output}/{Prefab Name}.prefab` when `Prefab Name` is set, otherwise `{Prefab Output}/{PSD name}.prefab`. If that prefab already exists, it is updated in place instead of creating a numbered duplicate.
- JSON `schemaVersion: 0.2.0` hierarchy fields (`parentId`, `order`, `sourceLayerPath`, `hierarchyKind`) are supported. Older JSON that only provides `layerPath` remains compatible.
- Generated nodes receive a hidden `PsdGeneratedMarker` so later runs can match, move, update, or delete PSD-owned nodes while preserving custom scripts, serialized fields, and unmarked manual children.
- Stale PSD-owned nodes are deleted only when they already have a generated marker. During the first migration of an old unmarked prefab, unmatched old nodes are preserved because the tool cannot safely tell whether they are manual edits.
- Exportable `type=image` layers now bind their exported sprite by default. Use the existing `tags` field with `dynamic`, `runtime`, or `runtime_sprite` when an image slot should remain empty for runtime binding.
- Before preflight, exportable sprite assets with duplicate file names in the same JSON export folder are renamed by updating `assets[].exportName` and writing the JSON back. The original `name`, `sourceName`, `id`, and layer fields are preserved.
- Non-interactive generated `Image` components default to `raycastTarget=false`; buttons, inputs, scroll backgrounds, and explicit `raycast` tags remain interactive.
- A prefab that does not yet exist is created as a runtime panel root: full-screen `RectTransform`, `UI` layer, and no root `Canvas`, `CanvasScaler`, or `GraphicRaycaster`. `UIService` supplies the runtime canvas stack after instantiation.
- Incremental generation of an existing prefab preserves its root components and root layout. The generator only updates PSD-owned content nodes, so manually corrected legacy roots are not reverted.
- New prefab roots are validated before saving and reloaded for a second validation after saving. A new asset that fails the saved contract is removed instead of leaving an invalid prefab behind.

## UI Atlas Workflow

The PSD prefab tool no longer creates or updates standalone SpriteAtlas assets. It only applies sprite import settings and generates or updates UGUI prefabs from the selected PSD JSON.

Sprite binding resolves source sprites from the JSON `exportPath` plus `Sprite Root` path. Shared UI atlas organization is handled by the dynamic atlas editor tool instead.

Per-sprite importer settings still come from the JSON asset records. This includes `sliceBorder`, sprite type, transparency, mipmap, wrap mode, filter mode, compression, and sRGB settings.

## 后续扩展步骤

1. 为 `ui_psd_tool` 继续对齐 JSON schema，补充稳定的父子关系、层级排序和资源路径字段。
2. 如后续需要更多字体族或材质，再把当前统一字体路径升级为配置资产。
3. 增加九宫格、按钮状态、多语言绑定等 tag 规则。
4. 增加生成前预览和差异确认。
5. 准备真实 PSD 导出的测试样例，覆盖 group、image、icon、text、button、canvas 和常见 tags。
