# Rotation基础战斗

主界面没有可继续的存档时显示“开始游戏”；有进行中的存档时显示“重新开始”，点击后从第一关创建新一轮。“继续游戏”只在可继续时启用，恢复当前轮。资源准备完成后显示BattleView。道具、功能方块、背包、关间补给和广告复活已接入。道具库存为空时隐藏快捷栏及背包入口。

主界面读取同一账号的有效战斗存档：Playing和LevelComplete为进行中，Lost和Won为已结束。`Panel/Level`下的Tens/Ones是预绑定的Image，通过已持有的MainUI图集动态取得`num_0`至`num_9`；编辑器模拟模式使用该图集的显式源Sprite克隆，Play切换时不触发图集打包。无进度显示0，单数字不补零，数字图显示上限99。`LevelText`显示实际“第N关”，`ScoreText`显示当前轮“N分”，无进行中存档时隐藏两者。

`BrownText`显示历史最高总分，包含当前轮已结算总分。最高分与续局共用固定账号键，独立保存于`BestTotalScore`后缀，不随重新开始或配置摘要变化清零；首次读取旧版有效存档时补录其总分。主界面首次绑定和战斗返回时刷新。

## 代码与数据

| 位置 | 用途 |
| --- | --- |
| `client/Assets/Scripts/Template/Rotation/Battle/` | 纯C#模型、快照、存档、输入调度和UI表现 |
| `cehua_config/C_常量表.xlsx` | `rotation_battle_*`玩法常量来源 |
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

落点预览使用Block图集的`sq_trans`，通过表现配置`ghostSprite`显式绑定，保留图片自带透明度（`ghostAlpha`默认1）。轮廓通过`outlineSprite`绑定`sq_line`，线宽`outlineWidth`为8。相邻共线边合并后按统一节距平铺，每格包含整数个周期；`outlineDashPixels`记录贴图左侧实线像素长度（当前25），让各转角处于实线中心。`CellTemplate`使用`RotationCellImage`：普通格沿用Image绘制，`Image.Type.Tiled`轮廓采用带相位和斜接收口的网格，凹凸转角共用接缝，不叠加透明度。贴图Mesh Type使用Full Rect保留透明间隔。修改实线/留白比例时同步调整`outlineDashPixels`，修改素材或模板后重新构建YooAsset资源。池化复用为普通格时重置Simple模式、旋转及像素倍率。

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

Controller分别持有慢落、快降、结算队列和落地反馈状态，通过表现帧交给BattleView、BoardPresenter。快降或结算期间拒绝重复指令并清理输入，暂停冻结所有运动且不补算后台时间。重开、换关、复活和离场清除旧动作、压缩及震动状态。得分收敛和音效规则见下节；不接入设备振动、拖尾或残影。

## 音效与得分收敛

25个短音效位于`Assets/YooAssets/DefaultPackage/Audio`，使用简单英文名；YooAsset地址为`Audio/<文件名（不含扩展名）>`，Audio目录合并为一个包。`RotationAudioService`在资源初始化后、登录交互前加载音效，持有资源句柄直至退出，播放复用`RuntimeAudio`及现有音量设置；缺失音效按地址报错一次并跳过，不阻断登录或玩法。

| 资源名 | 用途 |
| --- | --- |
| move / rotate / down / drop | 成功横移、旋转、手动慢落、快降开始；自动慢落静音，无效操作不播 |
| land / gather / turn | 有效落定、聚拢结束、轴心旋转开始 |
| clear1 / clear2 / clear3 / clear4 | 按模型记录的连击档位播放，四档以上沿用clear4 |
| absorb / score / full | 光点收敛、分数条增长、首次涨满本关目标 |
| blast / heavy / color | 爆炸、超重、变色或钻石方块生效 |
| collect / item | 实际获得金币或道具、成功释放主动道具 |
| miss / phase / fail / win / revive | 落空扣血、新轮廓、失败、通关、成功复活 |
| click | 普通界面按钮；战斗五个操作、道具释放、开始/继续、下一关、重开、复活、领取和购买等自带反馈音效的动作不叠加点击声 |

战斗事件保留各批消除的连击、得分前后值、金币奖励和特殊效果来源；无动画事件也按原顺序消费，声音只由正式对局表现层播放，不写入存档。暂停页教学演示保持静音，按钮点击声照常播放。

`RotationScoreFeedback`在消除时从格子位置发出同色光点，短距离散开后沿弧线飞向分数条。池预热32个Image，每批最多16个；飞行0.45秒、错峰总计最多0.12秒，最后一个抵达时播放一次收敛音效，再用0.25秒更新分数条。模型得分和保存即时完成，分数条按消除批次显示，结算等待该批反馈结束。暂停冻结、恢复不追赶后台时间；重开、换关及离场清空旧批次，布局变化时更新飞行目标。

PSD重生成后执行`MiniGameKit/Rotation/Audio/Setup And Validate`补齐按钮组件、隐藏光点模板和序列化引用，再执行`Audio/Validate`或资源审计。战斗特效绑定工具也会补齐收敛引用；运行时不查找节点或补组件。音效按单声道、预加载及Decompress On Load导入。代码与资源基础检查不能替代Unity画面、实际听感和微信真机验收。

## 结算与广告复活

`rotation.settle`使用Popup层的`UIPrefab/SettleView`。普通通关显示成功面板，可下一关或返回大厅；第20关隐藏下一关。金币`+N`与模型一次发奖调用同一公式，展示不再发奖。失败面板读取本轮跨关总分、历史最佳较大值、当前关号及失败原因，重新开始保留历史最佳。失败面板`ReturnBtn`独立序列化绑定，点击保存后返回主页并释放战斗及结算资源；广告处理中与重开按钮一起禁用，避免重复操作。

PSD重生成结算页后执行`MiniGameKit/Rotation/Settlement/Rebind Prefab`，再执行`Validate Bindings`。工具只处理SettleView；背景拉伸全屏拦截输入，内容面板保留原有布局并绑定安全区。`SettleUI`图集与结算页共同加载、释放，缺少页面或关键交互引用会明确报错并回退通用结算弹窗。正式资源构建检查页面、图集地址及绑定。

复活不限次数：恢复3颗生命，增加`rotation_battle_revive_extraDrops`次预算（Excel默认10），按v5顺序与邻格颜色补满当前轮廓，必要时径向重排及入口让位，然后完整执行正常消除、收拢、轮廓推进与达标判断。保留原零次数保底标记，通关金币仍只发一次；复活直接达标会转入成功结算。

结算Prefab显式引用`Resources/Config/RewardedAdSettings.asset`，使用`Revive`广告位。微信接口可用且广告位非空时播放真实广告；当前未适配的平台、接口不可用或未配置广告位时等待2秒模拟完成。中途关闭、播放失败及超时不复活。广告期间禁用复活/重开，页面退出取消请求；回到前台且仍为原失败对局后才应用完成结果。取消后仍在播放的原生广告在关闭前不会被新请求复用，旧结果不发奖。

存档继续使用版本1及双槽，新增`extraDrops`和`failedPiece`。缺失时分别按0和空处理；全空Unity内联方块对象解码为null。额外预算随换关、重开归零；剩余投放为原预算加额外预算减已用次数。失败存档没有方块快照时从下一块继续。基础兼容摘要保持原17项，复活常量不废弃旧续局。

## 暂停页效果演示

PauseView的Item/SpecialBlock页签按当前关卡零基解锁值和功能开关筛选配置，按ID排序，不要求持有道具。ScrollView使用现有LoopScrollView单行横向复用隐藏Item模板；页签切换选中图片，条目使用PauseUI的Select/Unselect。每次打开默认道具第一页首项，本次打开期间分别记住两类选择。Name/DesText读取配置名称和说明，原静态棋盘占位图隐藏，演示绘制和数值提示裁剪在DesContent内。

教学场景使用独立模型、固定种子、当前规则与投放预算；教学轮廓与高目标分防止无关换关。首次选中按真实使用、落地和结算逻辑编译播放片段，金币/钻石包含后续消除，换块只展示获得道具。初始停留0.6秒、结果停留1.5秒并循环，再点同项重播。片段缓存仅存本次暂停会话，格子池按片段最大需求预热，循环复用对象和已准备的帧；静态停留不重复绘制。复用旋转、消除、收拢表现，不接UIEffect服务，不播放粒子、闪光、震屏、回弹或额外音效。后台冻结且恢复不补算时间，退出先停止演示、清理回调并释放棋盘池。演示不接正式对局、存档、广告或奖励服务。

PSD重生成后执行`MiniGameKit/Rotation/Pause/Rebind Prefab`及`Validate Bindings`；工具仅补齐暂停页组件、演示子节点与引用，保留手工布局。演示基础验证产物保存在忽略目录`.codex-tmp/client/pause-demo/`，Unity画面、真机触摸、后台恢复与Profiler分配仍需在现有编辑器中验收。

## 本地续局

键前缀在进入战斗时由`LocalAccountPrefs.AccountKey("Save")`固定，再附加`.Rotation.1003.Battle.v1.`和槽号0/1。进行中的会话不会因当前账号发生变化而写入另一账号。

两个槽各含递增代数、配置摘要、JSON快照和SHA-256校验。读取最新有效槽，损坏时尝试另一槽；保存只写较旧槽。关卡、规则摘要不匹配或双槽损坏时保留原数据，由玩家选择是否重新开始。

Unity的内联类序列化可能把结算快照的`current = null`写为全空方块对象。解码在校验原始JSON校验和之后，仅将非Playing状态下这种全空占位对象还原为null；有效方块残留、Playing状态缺失方块及其他无效数据仍拒绝保存或加载。此兼容处理保持原版本和已有存档键。

修改基础玩法算法时同步更新`RotationBattleRules.Revision`；基础常量或关卡数据改变时摘要会自动改变。`rotation_battle_revive_*`只影响后续复活，不加入原有17项基础规则摘要。生成摘要时仍使用原有`rotation.battle.*`逻辑名称，因此仅将表中点号改为下划线不会废弃旧续局。

常量表的`name`同时用于生成代码字段，必须使用合法标识符，例如`rotation_battle_minX`，不能包含点号。工作表使用`常量|ConstConfig`标记，生成的强类型类为`ConstConfigCfg`，避免覆盖运行时读取JSON列表的`ConstCfg`键值行类型。18项玩法参数均由`RotationBattleRules`读取：场地边界属于结构配置，生命、消除门槛、计分、掉落、旋转、金币和复活预算属于全局规则配置。当前校验要求场地跨越原点、`maxY >= 16`、生命数为3；保留在表中不代表可绕过这些算法约束。每关目标、预算及轮廓继续由关卡表负责，动画和输入表现参数由对应资产负责。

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

## 道具、功能方块与补给站

Rotation 启动专用的 `RotationItemConfigContainer` / `RotationSpecialBlockConfigContainer`，分别读取新导出的 `ItemCfgs`、`SpecialBlockCfgs`；不再把新表按模板示例的旧 `ItemCfg` 结构解析。`RotationItemCatalog` 保存本轮配置快照，ID 显式对应 5 种普通道具和 7 种功能方块。名称、描述参数、零基解锁关卡、功能块额外投放成本和 `retain_torque` 以导出表为准。配置中的 `func_*` 通过显式映射关联现有 `square_*` 图片。

库存按首次获得顺序排列，同种叠加，前三种进入快捷栏；数量归零后移除并自动补位，再次获得排到末尾。战斗右侧点击使用，快降、结算动画、暂停、弹窗和非 Playing 状态禁用。背包 `rotation.battleBag` 使用 Popup 层，只查看；点击外部背景或关闭按钮关闭。快捷栏标题显示 `N/3`，暂存区显示 `N种`，每件道具显示实际叠加数量。暂存区必须使用预制体中的 LoopScrollView，通过 SetItemCount 绑定隐藏条目模板并复用可见单元；Content 不挂 LayoutGroup 或 ContentSizeFitter。打开时暂停战斗，关闭后恢复。

调色瓶使用全场最多的颜色，同数量按颜色 ID 排序；空场或已为该颜色不可用。生命之心按参数恢复，上限同时受基础生命上限约束。补给箱增加 `3 + round(基础投放预算 × 10%)` 次本关投放。换块从已解锁功能方块中随机获得一件道具。蔓延沿已有结构八邻域向外扩圈（空场以转轴为中心），沿用 v5 重心方向与角度排序，最多新增 32 格，主色概率 60%，随后执行正常轮廓消除及收拢。

功能方块道具改造当前下落块，不更改其形状和颜色；使用前须有 `1 + cost` 次剩余预算。投放时按该成本结算；超重落空沿用 v5 的不扣生命规则。变色染所在列；金币格在被消除时按“本批消除格数 × 本批金币格数”加金币；收缩消耗自身并径向重排；超重各格沿所在列落下，消除自身及下方格后收拢；玻璃按落块所处一侧镜像到另一侧的空位，镜像格保留独立标记；钻石仅标记落地瞬间已有的同色格，按配置倍率增加这些格的基础格分；爆炸消除非镜像的同色格，并按配置百分比对效果前本关分数连乘，最后一次取整。落地效果只触发一次，金币、钻石与镜像标记随格子旋转、收拢及存档保留。实际可用的前三种解围道具及当前已改造的解围功能块参与死局检查。

第三关通关后，点击成功结算的下一关先进入 `rotation.supply`（Popup 层），之后每次换关同样经过补给站；最后一关不进入。池子按刚通关关卡的零基索引筛选，三个选项不重复，包含可选的普通道具和功能块，并优先展示当关新解锁项。点击选项只选中，确认才免费领取 1 件；领取后停止刷新并显示“前往下一关”。启用商店时，右上角显示本轮金币并开放商店入口。本轮不接入结构旋转随机掉落。

每次补给可免费刷新一次，之后最多广告刷新三次。广告使用现有服务的 `ExtraChance` 广告位，沿用微信实际广告/不支持平台或不可用时等待两秒模拟的策略；只有 Completed 且恢复前台、仍为原对局及原页面时刷新并消耗次数。跳过、失败、超时、页面取消不发奖。领取后不可刷新。可在常量表以后添加 `rotation_supply_unlockLevel`、`rotation_supply_freeRefreshes`、`rotation_supply_adRefreshes`，缺省值分别为 3、1、3；这些键不进入普通战斗原兼容摘要。

库存、独立道具随机状态、当前块效果、棋盘持久标记、补给选项、选择、领取状态和刷新次数进入原版本 1 双槽存档。缺少新字段的旧普通存档归一化为空库存；补给中的续局直接回到原选项和剩余次数，已领取则回到前往下一关状态。使用、刷新、选中、领取及换关保存；重开清空本轮库存。普通七袋随机流不因道具抽取推进。

动态图片统一使用 `RotationAtlasSprites`：主界面数字、道具图标和功能块纹理共享读取规则；编辑器模拟从显式 packables 克隆源 Sprite，正式包通过 SpriteAtlas.GetSprite。会话持有 `Item` 图集和 Sprite 缓存；背包及补给页分别持有 `BattleBagUI`、`SupplyUI`，关闭或离场释放对应句柄。新增三个图集均由统一图集工具生成、检查和收集，单张 PNG 不新增独立地址。

PSD 重生成后执行 `MiniGameKit/Rotation/Items/Rebind Prefabs`，再执行 `Items/Validate Bindings` 和 `Audit Resources`；这套编辑器工具补齐交互组件、三个快捷槽、滚动列表与页面引用。随后重建 UI 图集及 YooAsset 资源。运行时不查找节点、不补组件。源码检查不替代 Unity 导入、图集打包、Play Mode 或设备验收。局部验证与临时证据仅保存在忽略目录 `.codex-tmp/client/items-supply/`。

## 商店、购买弹窗与金币开关

在 `MiniGameKit/Rotation/商店与金币设置` 选择 `Resources/Config/RotationFeatureSettings.asset`，通过 Inspector 的“启用商店”切换商店及金币功能。默认勾选；启动注册服务时读取为本次会话快照，修改后重新启动游戏会话生效。该资产位于 Resources 并随 Player 构建发布，编辑器和发布包读取相同开关；不使用 EditorPrefs、Editor-only 分支或基础存档摘要控制玩法。

补给领取前后均可打开 `rotation.store`，广告处理中禁用入口。商店 `StoreView` 继续使用原有 LoopScrollView 三列网格及原有尺寸、间距设置，数据按普通道具、功能块及 ID 排序，显示刚通关关卡已解锁的全部商品。固定的 ItemTitle/BlockTitle 隐藏，购买、出售页签通过 CommonUI 图集的 tab_selected/tab_unselected 切换背景；出售页仅清空列表。返回按钮只回到原补给站，不重抽、不扣刷新次数、不推进关卡。

点击商品打开 `rotation.storePopup`，显示名称、描述、图标、拥有数量和单件价格，金币不足或价格溢出时禁用购买。每次购买一件，成功后关闭弹窗并刷新商店数据；关闭按钮不交易，背景遮罩拦截底层输入。两个页面均使用 Popup 层，保留底层页面状态，用序列化 CanvasGroup 临时阻止交互；不关闭底层补给页面，因此不会触发其 ClosedToken。

两张导出表的 base_price 由目录快照提供。售价沿用 v5 的累计购买倍率：1、2、3、5，后续为前一项加上 round(前两项中较早一项 × 0.6)，即 7、10、14、20……。只统计同种商品在本轮成功购买的次数，免费补给、换块或其他发放不涨价。次数跨关保留，重新开始归零。模型在更新前检查商店开关、补给阶段、解锁、余额及整数范围，再同时更新金币、库存和购买计数；保存失败时恢复购买前模型。旧存档缺少 shopPurchases 时按空列表读取，账号键、双槽版本和原摘要不变。

关闭“启用商店”后，隐藏商店入口、战斗 HUD、补给站、结算和通用结算提示中的金币内容，购买接口拒绝交易，通关和金币格均不产生金币。金币方块从补给、换块、快捷栏及背包的可见池中排除；可见道具前三种组成快捷栏，隐藏的金币道具不占槽。已有金币格只显示普通颜色，当前/失败块上的金币效果取消。旧存档的金币余额、金币道具数量、棋盘持久标记和购买计数仍保留；重新开启后恢复可见库存，不补发关闭期间的金币。未领取补给中失效的金币选项用其他已解锁选项补齐，不消耗随机流或刷新次数；已领取状态保持，金币选项卡隐藏，仍可前往下一关。

所有物品图标（战斗快捷栏、背包、补给、商店、购买弹窗）在预制体中默认禁用并清空 Sprite。绑定、复用和回收时先隐藏/清空，再从页面或会话持有的图集取得正确 Sprite 后显示；缺图保持隐藏并报告。Item 图集由战斗会话复用，StoreUI 图集由商店页面持有，购买弹窗复用物品缓存；退出取消页面请求并释放拥有的资源。图集加载在页面绑定前完成，读取 Sprite 本身同步执行，不创建逐条目的未跟踪异步请求。

PSD 重生成后执行 `MiniGameKit/Rotation/Store/Rebind Prefabs` 和 `Store/Validate Bindings`，再执行 `Audit Resources`。工具绑定既有 LoopScrollView，不替换组件或改变三列配置。背包空态文字为可选装饰，缺失时保持现有结构，不重新创建节点。新增 StoreUI 图集继续由统一图集生成与构建审计维护。验证产物仅保存在忽略目录 `.codex-tmp/client/store/`；源码检查不替代 Unity 导入、Play Mode、图集打包和设备验收。


## 通用 UI 资源与去重

`UI/CommonUI` 统一保存长条按钮、关闭按钮、共享面板、金币及广告图标、页签背景。文件使用语义化英文下划线命名；纯色矩形统一引用 `Common_mask`（不透明白色），通过 Image.color 保留原颜色与透明度。圆角、渐变、棋盘轮廓和带纹理图片保留其原有形状。普通道具的重复裁剪图片复用 Item 图集，透明留边差异在 prefab 与 PSD bounds 中补偿。

登录流程持有 CommonUI 图集，战斗入场也明确持有其句柄；商店页签使用页面持有的 CommonUI Sprite 缓存。原 Popup 图集的资源已并入 CommonUI，图集 GUID 保留。PauseUI、Setting 纳入统一生成与校验；当前全部 12 个 UI 图集均使用显式且唯一的源 Sprite 归属，源图片不压缩，最终图集压缩由平台设置管理。

PSD 导入配置同步更新 exportPath/exportName，保留源图层标识；新增可选 imageTint（缺失时为白色），与 opacity 相乘，使共用遮罩在重新生成 prefab 后继续保留颜色。更改共享资源后执行 `MiniGameKit/Rotation/Rebuild UI Atlases` 与 `Audit Resources`。审计检查图集清单、命名、归属、纯色背景，并按裁去透明留边后的 RGBA 内容检查重复，忽略全透明像素的 RGB。

图集缓存已失效清理，需由当前 Unity 编辑器重新导入并在资源构建时打包。静态引用、源码编译不代表实际打包内容或设备显示已经验收；本地验证证据保存在忽略目录 `.codex-tmp/client/common-ui/`。
