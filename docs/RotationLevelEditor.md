# Rotation v5 关卡编辑器与数据

## 使用

在 Unity 中打开 `MiniGameKit/Rotation/Level Editor`。编辑器的工作副本支持撤销/重做；只有“保存 JSON”才修改正式文件。拖拽列表排序，或选中关卡/阶段后按 `Alt+↑/↓` 微调。改顺序不改变 ID。

正式配置为 `client/Assets/YooAssets/DefaultPackage/Config/Json/RotationLevelCfgs.json`，是唯一编辑来源。首次迁移完整保留 v5 的 20 关、110 个阶段，未重新生成、未调参。版本基准为 `Rotatev3-editor-runtime-sync-v5 - 副本` 的 `lite-levels.js`、`contour-generator.js` 和 `level-editor.html`，不是旧版 README 的 9 关备用路线。

“导入 JSON / JS”支持纯 JSON 和 `globalThis.ROTATION_LITE_LEVEL_DATA = {...};` 固定包装，不执行 JS。导入只修改工作副本。保存时若磁盘文件已被他人修改，则拒绝覆盖，先重新载入或自行保留编辑内容再合并。无效数据不会覆盖上一次有效文件。

## 轮廓与生成

- 网格为 13×13，整数坐标 -6～6，X 向右、Y 向上，中心 `(0,0)` 为轴心，不可占用；关卡可在属性栏选择异形转轴，或在画布上用“编辑转轴”绘制自定义转轴，其四个方向占用的格子同样不可作为轮廓（见 [异形转轴](RotationAxisShapes.md)）。轮廓网格不是完整游戏棋盘的边界。
- 支持单格切换、1/3/5 格画笔、擦除、清空和 7×7 外框。七色格与轴心直接读取已有 Sprite，保持图片比例。
- 同关所有阶段共享目标分与投放预算。字段仍同步写入每个阶段的 `goal/drops`，兼容 v5；不会把它们改为独立阶段目标。
- 保留 26 个母版、特征外扩、按终态切分阶段、平均曼哈顿半径与批量生成 1～20 关。自动阶段数为 1～5 关 3 阶、6～10 关 5 阶、11 关起 7 阶；手绘可增删阶段。
- 单关生成可选当前阶段、最后阶段、指定母版或按关号自动来源。自动来源依照 v5：最终阶段已有至少 20 格时优先保留，否则取母版。
- “特征外扩一步”使用当前格数 +6 的目标与默认边界 5；可能因对称组一次加入而略超目标。手绘边界仍为 6。
- 生成操作先显示预览，确认应用才更新工作副本，保存后才更新正式 JSON。批量生成沿用 v5 保留现有关最终轮廓/数值的条件；不是把当前数据按母版重新初始化。

## 图片与截图

支持 PNG/JPG 文件选择、拖拽，以及 Windows Unity Editor 中的“粘贴截图”/`Ctrl+V`。文本输入框保留普通文字粘贴行为。SVG/WebP 首版需先转为 PNG。

保留自动/指定背景、背景容差、填充阈值、实心/边缘、适配跨度、偏移、去噪、反相与左右对称。支持应用当前阶段、追加阶段和生成整关阶段预览。原图最大边先等比缩至 420 像素，再运行识别；同一规范化 RGBA 输入的格子算法与 v5 对照。大图使用固定的预乘 Alpha 双线性缩放，浏览器 Canvas 的重采样实现可能在阈值附近产生差异，应查看网格预览微调。

图片仅在编辑器中临时解码，不改现有 TextureImporter 的 Read/Write。截图通过 Editor 专用 Win32 桥接优先读取 PNG，其次 DIBV5/DIB；支持常见 24/32 位 RGB/位掩码截图、正负高度与行填充。剪贴板忙或格式不支持时可改用文件导入。读取后立即复制并解锁/关闭剪贴板，不释放系统拥有的句柄，不添加 Player 原生插件。

## 运行时与构建

`RotationApplicationModule` 将 `RotationLevelConfigContainer` 注册到现有 DataManager。配置经现有资源提供器异步加载，地址 `Config/RotationLevelCfgs`。调用 `GetByIndex`、`GetById`、`GetPhase` 获取副本，或 `CreateSnapshot()` 获取整份对局快照。编辑器保存后不修改已加载容器；下次配置加载生效。

公共解析器保留严格整数检查，避免 JsonUtility 将小数坐标隐式转成整数。保存、YooAsset 地址预检、标准 Player 构建和运行时加载共用校验。空数据、非法坐标、轴心、转轴占用格、未知转轴形状、重复格子/ID、非法风格、非正预算和同关预算不一致会拒绝；不回退到原型内置关卡。非递增子集/半径及非标准阶段数仅提示，不自动修形。

母版 JSON、生成算法、编辑窗口与剪贴板桥接均在 `MiniGameKit.Template.Rotation.LevelEditor` 中，只有 Editor 平台可用。玩家包只有配置 DTO、解析/校验和配置容器。现有 Excel 生成链、BattleView、局内玩法、天空盒与云编辑器未纳入本任务。

## 资源映射与后续规范

当前编辑器无需新增美术。正式局内尚需补齐 Block/Item 图集与加载绑定：现有 UI 收集规则只开放 `UI/Sprites` 中的图集地址，单独导入 PNG 不等于已具备运行时地址。本次不改变登录图集或 BattleView。

| v5 效果 ID | 已有图片名 |
| --- | --- |
| column | square_bianse |
| pack | square_shousuo |
| heavy | square_chaozhong |
| glass | square_mirror |
| diamond | square_zuanshi |
| blast | square_baozha |

普通道具为 dye / repair / supply / swap / shovel，分别对应 prop_bianse / prop_shengming / prop_buchong / prop_huankuai / prop_manyan。额外 prop_chanzi 保留但不启用。v5 已无旧修枝效果，不要求修枝素材。

后续局内表现须显式配置 ID 与资源的映射，不根据文件名猜规则；明确 128×128 特殊块图用于图标还是棋盘贴图，并统一逻辑格距、视觉大小、轮廓线宽、落点预览和旋转中心。当前基础格约 51×53、轴心约 51×52，不能用图片尺寸直接定义碰撞格。

## 验收边界

基础检查覆盖数据往返、v5 算法对照、错误输入、文件保存、配置快照与资源释放。Unity 中仍需检查窗口布局、列表拖拽、连续画笔撤销、关窗保存、域重载、截图粘贴和真实 YooAsset 资源加载。源码检查不替代上述交互、资源构建或微信/抖音真机验收。测试与临时证据保留在忽略目录，不提交。
