# Rotation 登录接入

## 入口和页面

`Bootstrap → AppRoot/RotationApplicationRoot → RotationApplicationModule → SampleScene/RotationSceneInstaller → LoginFlowController`。
`Scenes/SampleScene` 保留原资源地址作为宿主，场景内已替换为 Rotation 安装器，不再创建 SampleContent。

业务页面由 `IUIViewLoader` 创建，UIConfig 是页面身份和层级的唯一映射。Loading 标记为 `isBuiltIn`，由 Bootstrap 的 AppRoot 预置，远程加载器禁止再次创建它：

| Key | 地址 | 层级 |
| --- | --- | --- |
| rotation.loading | UIPrefab/LoadingView（内置页面身份，不是远程地址） | Top |
| rotation.login | UIPrefab/LoginView | Main |
| rotation.main | UIPrefab/MainView | Main |
| rotation.popup | UIPrefab/PopupView | Popup |

根页面组件使用序列化绑定，编辑器及构建检查严格检查引用。运行时图片、图集和非必需表现绑定失败记录明确Error并跳过失败项，不创建替代图片、不调用Find或AddComponent修补，不因此重走认证或终止主界面准备。Loading绑定`SafeContent/Slider`的实际Fill，不改写已有健康游戏文案；状态文本字段允许为空。内置 Loading 的页面、Slider、本地错误面板及重试按钮是启动必需绑定，缺失时明确失败。

12 个配置页面的根节点均绑定 `UISafeAreaAdapter`。内容区域按系统安全区内缩，并避开胶囊底部，胶囊额外间距为 12 个 Canvas 单位；原有控件边距继续保留。固定尺寸的背包弹窗仅移动到安全区中心，不拉伸美术。背景与输入遮罩保持全屏。Loading 的 `Panel` 继续负责全屏美术与比例适配，功能节点位于独立 `SafeContent`，错误遮罩内另有 `FailurePanel/SafeContent`，避免同一目标被两个布局组件驱动。

微信和抖音分别提供平台安全区数据源，按同一组逻辑像素归一化。同帧读取合并，常规刷新间隔为 1 秒，页面开启或恢复前台时主动刷新；同尺寸下短暂读取失败保留有效缓存，首次失败或尺寸变化后无有效数据时回退 Unity 安全区并重试。`Audit Resources` 同时检查安全区目标、影响锚点、胶囊开关和布局驱动冲突。源码/静态检查不替代短屏与真机显示验收。
Login 使用 `Panel/InputField` 和 `Panel/Btn`。Popup 绑定现有 Title、Text、Btn1、Btn2、CloseBtn。
Main 绑定继续游戏和重新开始入口，展示当前关卡、分数与历史最高分；战斗、结算、补给、背包和商店页面由 RotationBattleFlow 持有并释放。

启动顺序为 `Unity Logo → 本地 Loading → Main`，手动登录平台在 Main 前显示 Login。`Assets/Resources/Prefabs/LoadingView.prefab` 以保留 GUID 的方式迁入本地，并作为 AppRoot/Top 下默认激活的唯一实例。背景和输入遮挡全屏覆盖，不缩到安全区；原美术和健康游戏文案保留，失败面板默认隐藏。相机使用与遮挡底色一致的 Solid Color。

Loading 服务接管该实例，Show/Hide 只切换显隐，退出应用时随 AppRoot 销毁。资源初始化、配置、登录、场景准备和战斗切换复用它。首次进入 Main 或手动 Login 时，保持 Loading 到目标页面经过一帧渲染后才隐藏，不用固定秒数代替页面就绪。

## 登录和错误恢复

- 编辑器、普通 WebGL、Standalone 等平台显示账号页，每次启动需要点击登录；默认填入上次成功账号。
- 输入去除首尾空白，空账号禁用按钮；明确输入作为 debug code，不附加设备号。成功后按服务端 account_id 隔离本地缓存。
- 微信使用 wx.login/wx.request；抖音使用独立 tt.login/tt.request 桥，参照已有项目以 code 或 anonymousCode 登录。普通 WebGL 使用 UnityWebRequest。
- `/v1/login` 的 game_id 为 1003。必须收到有效 account_id、game_id、tm、secret，才进入 Main。
- 本入口显式使用 HttpBackendClient，编辑器不自动走 Mock。Mock 和旧登录重载保留供模板使用。
- 请求期间禁用重复提交。取消启动、销毁页面和退出会取消等待；请求超时或取消后到达的结果不能建立会话。
- 登录或 Main 准备失败保留 Loading，通过其本地 FailurePanel 显示错误，无需下载 Popup，也不会被 Top 层遮挡。自动登录只能重试；手动登录还可返回修改账号。
- Main 加载失败只重试页面准备，不重新认证。Main 就绪后进度到 100%，由启动协调器等待一帧呈现后关闭 Loading。
- 资源初始化、配置或首场景准备失败时，先在 Loading 覆盖下回滚失败服务，再用同一本地面板等待重试。重试创建新的服务上下文和资产服务，不复用已经失败或被释放的初始化 Task；应用销毁取消等待并解除按钮监听。

## 后端环境

开发和测试域名为 `https://api-test-dung-beetle.lxguoyuan.com`，正式域名为 `https://api-dung-beetle.lxguoyuan.com`。
运行时克隆后端设置，不改写磁盘资产。

| 平台环境 | API 环境 |
| --- | --- |
| 编辑器、普通平台 | 测试 |
| 微信 develop、trial | 测试 |
| 微信 release | 正式 |
| 抖音 preview、development | 测试 |
| 抖音 gray、production | 正式 |

未知环境或平台 API 缺失直接报错，不退回 debug 登录或模拟成功。微信测试目前按项目要求复用曲速星航 AppID `wx8393dc8392fc06cc`；测试服务器需为 gameId `1003` 配置匹配的微信凭据，密钥不写入客户端。

## 图集和打包

远程目录图集位于 `Assets/YooAssets/DefaultPackage/UI/Sprites`：MainUI、CommonUI、PauseUI、Setting、Block、BattleUI、SettleUI、Item、BattleBagUI、SupplyUI、StoreUI。Loading 图片位于 `Assets/Resources/UI/Loading`，图集为 `Assets/Resources/UI/Loading.spriteatlas`，开启 Include In Build，随 Player 内置，不再远程预载。`RotationAtlasSetup` 同时维护本地图集和远程图集；远程必需页面从 UIConfig 排除 `isBuiltIn` 项，必需远程图集地址从远程清单派生。
使用 `DirectorySpriteAtlasService` 生成，地址为 `UI/Sprites/<名称>`；Login 使用 MainUI 内共享图片，不额外建图集。

远程图集关闭 Include In Build；本地 Loading 图集开启。两类图集均关闭 Rotation、Tight Packing、MipMap 和 Read/Write，Padding 为 4、Bilinear、sRGB、WebGL 最大尺寸 2048。
通过 `IUISpriteAtlasService` 加载，由应用/页面资源句柄控制生命周期。UI 收集器仅将 `UI/Sprites/` 下的 `.spriteatlas` 作为可寻址主资源；各 UI 目录中的原图均通过 Prefab 或图集依赖进入，保留文件 GUID 和九宫格，避免中文图片名触发地址 ASCII 校验。加载取消后取得的句柄立即释放；页面关闭时释放页面和所属资源句柄，配置表解析完成后释放 TextAsset 句柄。

运行时图集预加载失败返回到业务流程继续执行，失败地址和字段通过`[Rotation.Resource]`或`[UI.Resource]`输出Error，同一拥有者的同一项只记录一次，避免逐帧刷屏。取消仍传播为取消，迟到的资源句柄释放；成功句柄保持原页面/应用所有权。主界面数字缺图时跳过对应Image；战斗方块或轴心图片缺失时跳过绘制，不替换为纯色方块。必需页面根组件、输入组件、棋盘根节点、关卡规则和有效登录会话不伪造成功。

`MiniGameKit/Rotation/Audit Resources`只读检查业务Resources、YooAssets和场景的GUID引用、页面序列化绑定、图集归属与参数、UI地址层级及表现配置，一次汇总全部错误后返回，不修改或打包资源。YooAsset资源构建和标准Player构建调用同一检查，拒绝已知无效配置。微信 Profile 还检查资源路由、OBS 配置、SDK 导出参数及实际使用的广告位；静态检查不能证明 CDN 可用。
项目使用 Sprite Atlas V1 - Enabled For Builds（EditorSettings 的 Sprite Packer Mode），Play 阶段不打包图集。新增或修改图片后执行 `MiniGameKit/Rotation/Rebuild UI Atlases`。`MiniGameKit/Rotation/Prepare UI Atlases` 检查源图片归属、重名、参数和 MainUI 的 `num_0`～`num_9`，不调用原生打包器。编辑器的 YooAsset EditorSimulateMode 从已加载图集的显式 packables 取得数字 Sprite 克隆；非编辑器严格通过 `SpriteAtlas.GetSprite` 获取打包图片。资源构建交由 Unity/YooAsset 正常流水线完成。构建检查要求 AppRoot 预置唯一 Loading、本地图集随 Player 内置，禁止远程资源重新引用本地 Loading 图片或页面；远程清单中出现旧 Loading 地址时拒绝导出。迁移后必须重新构建并发布资源，再导出小游戏，不能复用旧清单。源配置检查不等于打包内容验收，需在实际资源构建和真机中验证图片。

当前 Unity 2022.3.62f3c1 曾在 `ExitingEditMode → SpriteAtlasUtility.PackAtlases → GenerateAtlasTextures → GetRowSize` 路径原生崩溃。业务代码不得在 Play 切换回调、重建菜单或构建前置步骤中手工调用该打包 API。

通过 `MiniGameKit/Rotation/Build Profile` 选择平台。配置保存在 Editor 目录，不进入 Player：

| Profile | WebGL 宏 | LoginView |
| --- | --- | --- |
| Manual | 两个平台宏均关闭 | 包含 |
| WeChat | ROTATION_WECHAT | 排除 |
| Douyin | ROTATION_DOUYIN | 排除 |

Unity WebGL 使用业务宏 `ROTATION_WECHAT`。不要手工添加 `WEIXINMINIGAME`：微信 SDK 会据此读取 `Library/Bee/artifacts/WeixinMiniGame`，与当前 Unity 的 `WebGL` 构建目录不符，导致 `preprocessSymbols failed`。平台选择菜单会移除该旧宏；导出与资源构建检查也会拒绝它。

当前默认配置为 WeChat；编辑器登录仍使用手动账号，不受微信宏影响。

平台宏互斥，Profile 必须与宏及目标平台一致。编辑器模拟不继承资源构建时的排除上下文，因此仍可测试手动登录。
YooAsset 构建输出在 `Builds/YooAssetCandidates/<Profile>` 下；不要将 Manual 资源清单或旧 StreamingAssets 资源混入小游戏发布。
构建会检查采集资产依赖及最终 JSON 清单；小游戏中不得包含 LoginView。Player 构建还会检查 Resources 和启动场景的间接引用。
清单读取当前 YooAsset 实际输出的 `DefaultPackage_<资源版本>.json`，检查包名、版本、构建流水线、全部必需地址及 LoginView 排除，拒绝模拟清单。候选目录校验使用包含 Profile 的输出根目录，构建失败时停止收集候选。
内置资源复制完成后记录平台和文件列表；小游戏 Player 构建拒绝未标记、来自其他平台或残留额外 Bundle 的 StreamingAssets。请重新构建所选平台的内置资源，不要手工保留旧包。

## 微信测试包流程

资源 CDN 为 `https://ai-minigame.lxguoyuan.com/game_res/1003/yoo/WebGL/DefaultPackage`，OBS 桶为 `ai-minigame`，对象前缀为 `game_res/1003/yoo/WebGL/DefaultPackage`。运行时、SDK 的 CDN/StreamCDN 和发布配置必须一致；OBS 凭据通过 `MINIGAMEKIT_OBS_ACCESS_KEY`、`MINIGAMEKIT_OBS_SECRET_KEY` 环境变量提供。

1. 保存场景和采集配置，切换 WebGL 目标，选择 `MiniGameKit/Rotation/Build Profile/WeChat`。
2. 执行 `MiniGameKit/Rotation/Validate WeChat Release`，检查资源、平台宏、微信和上传配置。新增图片后先重建 UI 图集；不手工调用 `SpriteAtlasUtility.PackAtlases`。
3. 打开 `MiniGameKit/Rotation/OBS Publish Center`（原 `MiniGameKit/Template/Release Center` 入口保留），依次构建资源候选、上传并校验、确认切换资源版本。上传前的静态检查不代表远端发布完成。
4. 执行 `MiniGameKit/Wechat/Build Mini Game Package`。导出前读取远端指针和清单，验证当前资源版本及微信资源契约。
5. 从 `client/Builds/WechatMiniGame/minigame` 导入微信开发者工具。自动检查导出 AppID、竖屏、CDN、data-package 文件及实际分包开关；SDK 如果因首包过大退回 CDN 加载，停止交付并调整资源拆分。

首包使用 SDK 的 data-package 分包，远程 `.bundle` 和 StreamingAssets 按剥离规则处理。不要手工修补旧的 `Builds/DiMiniGame` 作为发布结果。开发者工具仍需确认主包/分包大小、Unity 插件权限和域名，随后真机验证冷启动、重试和切后台。

复活与补给刷新使用配置资产中的激励视频广告位；微信广告返回不可用、失败或未看完时均不发放奖励。编辑器和现有非微信预览保留两秒模拟流程，该流程不代表真实广告验证。

## OBS 发布工具

当前客户端版本沿用 Player Settings 的 `1.0`，资源设置资产的 `clientVersion` 必须与之相同。发布工具、微信导出检查及 WebGL 运行时统一使用 `DefaultPackage.1.0.version`；不覆盖旧的 `DefaultPackage.version`，不同客户端继续共用哈希 Bundle 目录。升级客户端时同时维护 Player Settings 和资源设置版本，重新打开发布中心后再构建候选。

发布中心沿用屎壳郎项目的“构建与发布”“版本历史”“设置与诊断”三个页签、按钮排布及操作文案，提供以下操作：

- **快速增量构建**：沿用当前资源导入结果，构建并执行资源/清单检查，不上传。
- **完整准备并构建**：先执行现有 WebGL 图片、字体优化和 UI 图集重建，再构建资源，不手工调用原生图集打包器。
- **一键构建并上传**：读取当前客户端线上指针，将远端清单缓存为本地基线，构建候选并上传、校验。完成后弹出“确认上线”；选择“暂不上线”后，也可通过页面上的“确认上线”按钮再次确认。
- **仅分析上传差异（Dry Run）**：对比 OBS 对象，展示待上传、跳过数量和字节数，不上传或切换指针。
- **全量更新**：仅用于明确需要清理当前资源版本的维护操作。必须存在独立客户端指针、不同的新候选及完整旧版本；先回滚到旧版本，再删除当前版本独占对象，最后上传新候选，仍需确认发布。其他客户端引用、共享 Bundle、版本指针及 `releases/` 记录受到保护；再次执行前会重新核对远端状态。首次发布没有旧版本，使用普通“一键构建并上传”。
- **历史回滚**：展示当前客户端最近五次成功记录及 Git/基线信息。回滚前校验清单、发布记录、对象大小和 MD5；已被全量更新清理的版本不能回滚。

候选资源版本默认生成可按字典序排序的 UTC 时间戳；全量更新的旧版本选择沿用此顺序。首次发布基线留空。自动线上基线保存在 `client/Library/MiniGameKit/YooAssetPublish/Baselines/`，本机记录位于同级目录的 `ReleaseHistory.json`；发布记录也上传到当前 OBS 前缀下的 `releases/`。

每次构建生成 `.diff.json`，列出新增/变化/删除的 Bundle 及变化字节数。构建接口支持通过请求参数限制预期变更范围；差异报告不上传。发布中心显示资源准备、构建校验和差异分析的本次/上次耗时，上次耗时取本窗口会话中的前次构建。默认单 Bundle 预算为 6 MiB、配置 Bundle 为 256 KiB，在 `client/ProjectSettings/MiniGameKitYooAssetPublishSettings.asset` 中配置；超预算构建停止，不自动扩大限制。

操作执行期间禁用配置编辑并提供取消入口。OBS 目标桶与前缀在创建客户端时固定，发布计划记录客户端和目标配置；配置漂移或跨客户端计划会被拒绝。取消或校验失败时保留未发布候选对象，发布阶段已修改的指针尝试恢复至原版本。

## 验收边界

固定版本微信 SDK 会从转换面板的 OnGUI 内同步检查更新并弹出对话框，可能破坏 IMGUI 的 Layout/Repaint 配对。
`WechatEditorUpdateCompatibility` 在项目 Editor 层预留该 SDK 的一次性检查状态，等转换窗口打开且编辑器处于空闲编辑模式时，通过 delayCall 执行原始更新检查。
不修改 PackageCache、不自动升级 SDK、不屏蔽其他 GUI 异常；若后续升级 SDK 导致内部契约变化，兼容层会明确警告并停止应用该补丁。更新提示中的下载或升级仍由用户选择。

源码检查、非 Unity 编译、桥接模拟和 Prefab YAML 检查不等于 Unity 导入或真机验收。
需要在现有 Unity 编辑器中确认各页面绑定、图集显示、安全区、输入和按钮；随后分别在微信、抖音真机检查成功登录、失败重试、切后台和取消。
固定微信 SDK 的 `WxWasmSDKRuntime.asmdef` 引用了本地未解析的程序集 GUID `39e0a8d734341a748a11d45f50641371`；非 Unity 源码检查使用已有 SDK DLL，不能证明该 SDK 的完整 Player 编译。需在现有编辑器完成导入与构建确认，不修改 PackageCache 或自动升级 SDK。
真机联调依赖服务端登记 gameId 1003、匹配的两平台凭据、请求域名白名单及已发布的资源版本。配置已落盘不代表微信后台权限、服务端凭据、CDN 内容或真机行为已验证。
