# Rotation基础战斗

主界面没有可继续的存档时显示“开始游戏”；有进行中的存档时显示“重新开始”，点击后从第一关创建新一轮。“继续游戏”只在可继续时启用，恢复当前轮。资源准备完成后显示BattleView。道具、特殊方块、背包、补给和广告复活尚未开放，对应占位默认隐藏。

主界面读取同一账号的有效战斗存档：Playing和LevelComplete为进行中，Lost和Won为已结束。`Panel/Level`下的Tens/Ones是预绑定的Image，通过已持有的MainUI图集动态取得`num_0`至`num_9`；编辑器模拟模式使用该图集的显式源Sprite克隆，Play切换时不触发图集打包。无进度显示0，单数字不补零，数字图显示上限99。`LevelText`显示实际“第N关”，`ScoreText`显示当前轮“N分”，无进行中存档时隐藏两者。

`BrownText`显示历史最高总分，包含当前轮已结算总分。最高分与续局共用固定账号键，独立保存于`BestTotalScore`后缀，不随重新开始或配置摘要变化清零；首次读取旧版有效存档时补录其总分。主界面首次绑定和战斗返回时刷新。

## 代码与数据

| 位置 | 用途 |
| --- | --- |
| `client/Assets/Scripts/Template/Rotation/Battle/` | 纯C#模型、快照、存档、输入调度和UI表现 |
| `cehua_config/C_常量表.xlsx` | `rotation.battle.*`玩法常量来源 |
| `client/Assets/YooAssets/DefaultPackage/Config/Json/ConstCfgs.json` | 通过原配置模板生成的常量，运行时由DataManager加载 |
| `client/Assets/YooAssets/DefaultPackage/Config/Json/RotationLevelCfgs.json` | 唯一关卡配置，20关、110阶段 |
| `client/Assets/YooAssets/DefaultPackage/Input/RotationBattlePresentation.asset` | Sprite/颜色ID映射、总分颜色顺序、显示与长按参数 |
| `client/Assets/YooAssets/DefaultPackage/Input/RotationBattleGestures.asset` | 共享输入框架的手势阈值与设备开关 |
| `client/Assets/YooAssets/DefaultPackage/UI/Sprites/Block.spriteatlas`、`BattleUI.spriteatlas` | 战斗图集 |
| `client/Assets/YooAssets/Fonts/MiniGameKitUIFont_BattleScore.mat` | 独立白色描边材质 |

`RotationBattleSimulation.Execute`同步完成一次命令引发的全部结算，返回落地、旋转、消除、收拢和轮廓切换事件。快降期间通过`TryMoveActiveDown`逐格检查碰撞，到达落点后才调用锁定及结算。坐标、分数和随机数均由模型决定，动画不反写模型。事件保存前后棋盘、当时轮廓及收拢有序移动步骤；暂停或后台冻结当前动作，继续游戏后从原进度播放。

普通方块保持v5的七袋顺序、LCG随机数、初始L/L、横向旋转修正、四邻接判定、平均X转矩、同色扩展、收拢、连消计分和死局搜索。头部出生高度采用独立于视口的分支。同关轮廓推进保留预算和棋盘，分数达标优先；零次数只允许一次填充保底。最后一关达标进入本轮完成状态，等待玩家选择。

O形2×2方块按当前玩法约定忽略旋转指令，位置、格子与落点预览保持不变；其余六种方块保留旋转及横向修正。

总分是当前轮累计分，关卡分在换关时归零。生命跨关保留，金币根据v5关号及超额分公式一次结算。重新开始创建全新模型，清零总分和金币、恢复3颗生命。

## Prefab与资源维护

页面key为`rotation.battle`，地址为`UIPrefab/BattleView`。BattleView严格使用序列化引用，运行时不搜索节点或补组件。中央`Panel/BoardRoot`使用UI格子池，`CellTemplate`是关闭射线的隐藏Image模板。

运行时表现资源失败以Error报告并跳过失败项：缺失的图集不会阻止战斗页面准备；方块/轴心缺图不绘制替代方块；分数样式无效跳过对应分数显示；其他HUD或预览引用缺失不影响可用操作。棋盘根、格子模板、表现配置根和输入配置属于执行战斗所必需的组件，仍由明确校验保护。编辑器/正式构建继续严格检查完整引用；`MiniGameKit/Rotation/Audit Resources`可一次汇总所有资源问题。

PSD重生成后执行：

1. `MiniGameKit/Rotation/Battle/Rebind Prefabs`，恢复BattleView、主界面两个按钮、文案及关卡数字的组件与引用；节点路径改变会明确报错。
2. `MiniGameKit/Rotation/Battle/Validate Bindings`，检查引用、预算常量、按钮目标图形、预览尺寸及占位显隐。
3. 素材变化时执行`MiniGameKit/Rotation/Rebuild UI Atlases`。
4. 按当前Rotation构建配置重新生成YooAsset资源；旧包不包含新增页面和图集地址。

资源构建会拦截无效关卡、无效玩法常量和绑定缺失。Block/BattleUI在入场前加载，离场释放；共享图集服务复用页面拥有的预加载句柄响应Unity绑定请求，避免额外产生长期自动缓存。

落点预览使用Block图集的`sq_trans`，通过表现配置`ghostSprite`显式绑定，保留图片自带透明度（`ghostAlpha`默认1）。轮廓边线通过`outlineSprite`绑定`sq_line`，使用`Image.Type.Tiled`；横边沿X平铺，竖边旋转90°，按`outlineWidth`等比设置瓦片厚度。池化Image复用为普通格时重置Simple模式、旋转及像素倍率。新增素材后需更新Block图集并重新构建资源包。

## 操作与流程

- 左右、下降按下立即执行，0.25秒后重复，间隔分别为0.10/0.08秒；旋转和快降每次按下一次。
- 中央操作区左右滑一格、上滑旋转、双击快降，下滑无动作，单击无动作。
- 首个触点统一拥有按钮和棋盘操作，第二个触点不接管尚未释放的触摸；HUD和弹窗射线阻止棋盘手势。
- 编辑器方向键的左右、下降使用相同长按节奏；上键旋转、空格快降只响应按下边沿。
- 暂停、失焦、后台、落地和页面切换清理长按、点击组合及已持有的输入。恢复不补算后台时间。
- 通关手动进入下一关或返回大厅；第20关完成只显示返回大厅。失败可重新开始本轮或看广告复活。

## v5局内动作

`RotationBattlePresentation.motion`统一配置运动参数，随现有`Validate Bindings`检查。快降时长为`min(0.32, 0.14 + 格数 × 0.012)`秒，曲线为`p × (0.25 + 0.75p)`；每帧只提交实际经过的整数格，落点之前不扣次数、不生成下一块、不打开结算页。慢落每格0.085秒，连续下降累积剩余视觉偏移；左右或旋转取消该插值。自然下落仍每0.85秒一次。

接入已有结构后播放0.17秒棋盘轻震与本次落地格子的压缩回弹，落空不播放。震幅随快降距离增加；震动只偏移格子、轴心和轮廓的绘制位置，不改变BoardRoot、HUD、按钮或触摸区域，也不单独锁住操作。缺图仍报告Error并跳过该绘制项，动作继续推进，不创建替代图。

棋盘旋转使用阻尼比0.82、频率参数15.5的弹簧积分，收敛后结束、最长2秒；消除缩放0.34秒。收拢记录真实逐格路径，按起点/终点占位依赖调度，同方向队列可跟随让出的格子；每步0.22秒、总时长至少0.44秒，使用v5贝塞尔缓动。当前投放及结算动作期间固定投影基准，下一块展示等待动作结束。

Controller分别持有慢落、快降、结算队列和落地反馈状态，通过表现帧交给BattleView、BoardPresenter。快降或结算期间拒绝重复指令并清理输入，暂停冻结所有运动且不补算后台时间。重开、换关、复活和离场清除旧动作、压缩及震动状态。本轮不加入设备振动、音效、粒子、拖尾、残影或数值UI动效。

## 结算与广告复活

`rotation.settle`使用Popup层的`UIPrefab/SettleView`。普通通关显示成功面板，可下一关或返回大厅；第20关隐藏下一关。金币`+N`与模型一次发奖调用同一公式，展示不再发奖。失败面板读取本轮跨关总分、历史最佳较大值、当前关号及失败原因，重新开始保留历史最佳。失败面板`ReturnBtn`独立序列化绑定，点击保存后返回主页并释放战斗及结算资源；广告处理中与重开按钮一起禁用，避免重复操作。

PSD重生成结算页后执行`MiniGameKit/Rotation/Settlement/Rebind Prefab`，再执行`Validate Bindings`。工具只处理SettleView；背景拉伸全屏拦截输入，内容面板保留原有布局并绑定安全区。`SettleUI`图集与结算页共同加载、释放，缺少页面或关键交互引用会明确报错并回退通用结算弹窗。正式资源构建检查页面、图集地址及绑定。

复活不限次数：恢复3颗生命，增加`rotation.battle.revive.extraDrops`次预算（Excel默认10），按v5顺序与邻格颜色补满当前轮廓，必要时径向重排及入口让位，然后完整执行正常消除、收拢、轮廓推进与达标判断。保留原零次数保底标记，通关金币仍只发一次；复活直接达标会转入成功结算。

结算Prefab显式引用`Resources/Config/RewardedAdSettings.asset`，使用`Revive`广告位。微信接口可用且广告位非空时播放真实广告；当前未适配的平台、接口不可用或未配置广告位时等待2秒模拟完成。中途关闭、播放失败及超时不复活。广告期间禁用复活/重开，页面退出取消请求；回到前台且仍为原失败对局后才应用完成结果。取消后仍在播放的原生广告在关闭前不会被新请求复用，旧结果不发奖。

存档继续使用版本1及双槽，新增`extraDrops`和`failedPiece`。缺失时分别按0和空处理；全空Unity内联方块对象解码为null。额外预算随换关、重开归零；剩余投放为原预算加额外预算减已用次数。失败存档没有方块快照时从下一块继续。基础兼容摘要保持原17项，复活常量不废弃旧续局。

## 本地续局

键前缀在进入战斗时由`LocalAccountPrefs.AccountKey("Save")`固定，再附加`.Rotation.1003.Battle.v1.`和槽号0/1。进行中的会话不会因当前账号发生变化而写入另一账号。

两个槽各含递增代数、配置摘要、JSON快照和SHA-256校验。读取最新有效槽，损坏时尝试另一槽；保存只写较旧槽。关卡、规则摘要不匹配或双槽损坏时保留原数据，由玩家选择是否重新开始。

Unity的内联类序列化可能把结算快照的`current = null`写为全空方块对象。解码在校验原始JSON校验和之后，仅将非Playing状态下这种全空占位对象还原为null；有效方块残留、Playing状态缺失方块及其他无效数据仍拒绝保存或加载。此兼容处理保持原版本和已有存档键。

修改基础玩法算法时同步更新`RotationBattleRules.Revision`；基础常量或关卡数据改变时摘要会自动改变。`rotation.battle.revive.*`只影响后续复活，不加入原有17项基础规则摘要。

快照包含棋盘格ID、当前/下一块、失败时方块、袋与随机状态、关卡/阶段稳定ID、分数、生命、金币、已用及额外次数、连击及保底/奖励标记。完整落地结算、换关、暂停、后台、退出及复活都会保存；恢复结算状态直接显示结算，不再次发金币。未接入云存档和排行榜。

快降中保存已移动到的整数格位置，离场再进入后从该位置正常下落，不重放快降或落地反馈。结算动画期间保存最终模型；重新进入按最终快照恢复。运动状态不进入存档，版本1、账号键及基础玩法兼容摘要不变。

## 验收边界

无Unity进程的源码检查可使用仓库`tools/check_minigame_framework.py`的`editor`和`webgl`模式，以及`tools/validate_framework_structure.py`。它们验证源码和结构，不替代Unity导入、IL2CPP导出或真机测试。

在仓库根目录执行，Unity安装位置不同则调整`--unity-managed`：

```powershell
python -B -X utf8 tools/check_minigame_framework.py --unity-managed "C:/Program Files/Unity/Hub/Editor/2022.3.62f3c1/Editor/Data/Managed" --mode editor --output-dir .codex-tmp/client/battle/compile-editor
python -B -X utf8 tools/check_minigame_framework.py --unity-managed "C:/Program Files/Unity/Hub/Editor/2022.3.62f3c1/Editor/Data/Managed" --mode webgl --output-dir .codex-tmp/client/battle/compile-webgl
python -B -X utf8 tools/validate_framework_structure.py
```

在现有Unity中刷新后，重点验收：主界面入场、5个按钮按下与松开、手势隔离、各形状预览、七色总分、旋转/消除/收拢显示、窗口适配、暂停退出再进入、通关下一关、失败重开和最后一关完成。再分别验证微信、抖音实际触摸、后台恢复、资源包地址与本地持久化。

基础玩法测试、参考v5快照和验证产物保存在忽略目录`.codex-tmp/client/battle/`，结算/复活的对应产物保存在`.codex-tmp/client/settle/`，不属于交付源码或待提交内容。

局内动作的逐帧等价、收拢路径、暂停续局及输入时序验证产物位于忽略目录`.codex-tmp/client/battle-motion/`。当前编辑器和微信、抖音真机仍需并排对照v5验收实际手感与画面。
