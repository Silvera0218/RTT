# 圆点操作按钮

游戏内使用的正式资源源稿，采用已选定的 03「外环留隙」版：半透明偏白浅蓝内圆、透明留隙、独立细白外圈和白色圆点。原有右下月牙已移除。底板和外圈使用真实 Alpha，留隙直接透出场景背景。

## 资源对应

| SVG 源稿 | 运行时 PNG（`client/Assets/YooAssets/DefaultPackage/UI/BattleUI/`） |
| --- | --- |
| `svg/control_left.svg` | `control_left.png` |
| `svg/control_right.svg` | `control_right.png` |
| `svg/control_pause.svg` | `暂停.png` |
| `svg/control_hard_drop.svg` | `control_hard_drop.png` |
| `svg/control_rotate.svg` | `control_rotate.png` |

所有 PNG 为 256 × 256 RGBA，透明画布，中心 Pivot。使用项目原有 Sprite 导入配置和 GUID，BattleView 与 BattleUI 图集继续引用原资源。左右按钮的 RectTransform 尺寸为 252 × 188.1，显示大小比原先放大 10%，中心位置不变，通过现有 Preserve Aspect 显示圆形。

快速下落由两个加厚圆点箭头构成，无底部横线。旋转使用顺时针的双排圆点路径，末端箭头指向左侧。左右箭头严格镜像，暂停使用两组双列圆点。

## 编辑与导出

SVG 的 `base`、`outline` 和 `icon` 分组分别对应内圆、外圈与图标。各组均以 (128, 128) 为中心：内圆半径 112，颜色 #dceaf4、Alpha 0.48；外圈半径 124、线宽 3，白色、Alpha 0.94；图标沿用原有圆点位置与大小。所有尺寸以 256 × 256 源稿为准。

编辑源稿后以透明背景导出同尺寸 PNG，覆盖表中对应资源，保留其 `.meta` 文件。现有预制体与图集继续引用原资源。

## 侧边道具栏

三个道具的圆底共用 `item_ring_background.png`，对应 SVG 源稿同名，使用操作按钮相同的偏白浅蓝底色、透明留隙和细白边框。底部文字框保留原资源及原透明度；道具图标、文字、广告与免费标识沿用原样。
