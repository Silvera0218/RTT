# 暂停键同款操作资源

参考项目中 BattleView.prefab 实际引用的 UI/BattleUI/暂停.png。

## 文件

- png/control_left.png、control_right.png、control_rotate.png、control_hard_drop.png：紫蓝图标完整按钮，与暂停键原配色一致。
- png/control_*_white.png：白色图标完整按钮，沿用前一轮的白色偏好。
- png/button_circle.png：无图标底板。
- png/icon_*.png：独立白色图标，支持 Unity Image.color 染色。
- svg/：所有资源的可编辑矢量源文件。
- preview.html：资源对照页（原始暂停键参考使用本机项目路径）。

## 规格与使用

所有 PNG 为 142 × 142 RGBA 透明图片，与原暂停键画布尺寸一致。保留透明边缘，导入为 Sprite (2D and UI)、Single、Bilinear、Clamp、无 Mipmap，中心 Pivot。附带 .png.meta 使用原暂停键导入配置，使用独立 GUID。

推荐直接使用完整按钮；若需要独立改变图标颜色，叠放 button_circle 与 icon，保持同尺寸及中心。左右键采用同一个居中父节点，对称排列；右侧旋转在一键下落上方。半透明底板会透出场景颜色；本套与原暂停键一样为静态贴图，不包含实时背景模糊。

本次仅交付资源，不修改场景、Prefab 或图集。
