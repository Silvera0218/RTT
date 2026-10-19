# Rotation 登录接入

## 入口和页面

`Bootstrap → AppRoot/RotationApplicationRoot → RotationApplicationModule → SampleScene/RotationSceneInstaller → LoginFlowController`。
`Scenes/SampleScene` 保留原资源地址作为宿主，场景内已替换为 Rotation 安装器，不再创建 SampleContent。

所有页面由 `IUIViewLoader` 创建，UIConfig 是资源地址和层级的唯一映射：

| Key | 地址 | 层级 |
| --- | --- | --- |
| rotation.loading | UIPrefab/LoadingView | Top |
| rotation.login | UIPrefab/LoginView | Main |
| rotation.main | UIPrefab/MainView | Main |
| rotation.popup | UIPrefab/PopupView | Popup |

根页面组件使用序列化绑定，编辑器及构建检查严格检查引用。运行时图片、图集和非必需表现绑定失败记录明确Error并跳过失败项，不创建替代图片、不调用Find或AddComponent修补，不因此重走认证或终止主界面准备。Loading绑定`Panel/Slider`的实际Fill，不改写已有健康游戏文案；当前美术没有状态标签，状态文本字段允许为空。Loading页面或Slider缺失只报错，不终止启动。
Login 使用 `Panel/InputField` 和 `Panel/Btn`。Popup 绑定现有 Title、Text、Btn1、Btn2、CloseBtn。
Main 本轮仅展示，原有按钮尚未接入业务。

## 登录和错误恢复

- 编辑器、普通 WebGL、Standalone 等平台显示账号页，每次启动需要点击登录；默认填入上次成功账号。
- 输入去除首尾空白，空账号禁用按钮；明确输入作为 debug code，不附加设备号。成功后按服务端 account_id 隔离本地缓存。
- 微信使用 wx.login/wx.request；抖音使用独立 tt.login/tt.request 桥，参照已有项目以 code 或 anonymousCode 登录。普通 WebGL 使用 UnityWebRequest。
- `/v1/login` 的 game_id 为 1003。必须收到有效 account_id、game_id、tm、secret，才进入 Main。
- 本入口显式使用 HttpBackendClient，编辑器不自动走 Mock。Mock 和旧登录重载保留供模板使用。
- 请求期间禁用重复提交。取消启动、销毁页面和退出会取消等待；请求超时或取消后到达的结果不能建立会话。
- 登录失败先隐藏 Top 层 Loading，再显示 Popup。自动登录只能重试；手动登录还可返回修改账号。
- Main 加载失败只重试页面准备，不重新认证。Main 就绪后进度到 100%，由启动协调器关闭 Loading。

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

未知环境或平台 API 缺失直接报错，不退回 debug 登录或模拟成功。不要复制其他项目的 AppID 或密钥。

## 图集和打包

三个目录图集位于 `Assets/YooAssets/DefaultPackage/UI/Sprites`：Loading、MainUI、Popup。
使用 `DirectorySpriteAtlasService` 生成，地址为 `UI/Sprites/<名称>`；Login 使用 MainUI 内共享图片，不额外建图集。

图集关闭 Include In Build、Rotation、Tight Packing、MipMap 和 Read/Write，Padding 为 4、Bilinear、sRGB、WebGL 最大尺寸 2048。
通过 `IUISpriteAtlasService` 加载，由应用/页面资源句柄控制生命周期。UI 收集器仅将 `UI/Sprites/` 下的 `.spriteatlas` 作为可寻址主资源；Loading、MainUI、Popup、BattleUI、Setting 及后续新增目录中的原图均通过 Prefab 或图集依赖进入，保留原文件名、GUID 和九宫格，避免中文图片名触发地址 ASCII 校验。

运行时图集预加载失败返回到业务流程继续执行，失败地址和字段通过`[Rotation.Resource]`或`[UI.Resource]`输出Error，同一拥有者的同一项只记录一次，避免逐帧刷屏。取消仍传播为取消，迟到的资源句柄释放；成功句柄保持原页面/应用所有权。主界面数字缺图时跳过对应Image；战斗方块或轴心图片缺失时跳过绘制，不替换为纯色方块。必需页面根组件、输入组件、棋盘根节点、关卡规则和有效登录会话不伪造成功。

`MiniGameKit/Rotation/Audit Resources`只读检查业务Resources、YooAssets和场景的GUID引用、页面序列化绑定、图集归属与参数、UI地址层级及表现配置，一次汇总全部错误后返回，不修改或打包资源。YooAsset资源构建和标准Player构建调用同一检查，仍拒绝已知无效配置。远程资源域名等联调配置单独输出提示；本项目CDN仍需替换占位域名，静态检查不能证明CDN可用。
项目使用 Sprite Atlas V1 - Enabled For Builds（EditorSettings 的 Sprite Packer Mode），Play 阶段不打包图集。新增或修改图片后执行 `MiniGameKit/Rotation/Rebuild UI Atlases`。`MiniGameKit/Rotation/Prepare UI Atlases` 检查源图片归属、重名、参数和 MainUI 的 `num_0`～`num_9`，不调用原生打包器。编辑器的 YooAsset EditorSimulateMode 从已加载图集的显式 packables 取得数字 Sprite 克隆；非编辑器严格通过 `SpriteAtlas.GetSprite` 获取打包图片。资源构建交由 Unity/YooAsset 正常流水线完成，Include In Build 仍保持关闭。源配置检查不等于打包内容验收，需在实际资源构建和真机中验证图片。

当前 Unity 2022.3.62f3c1 曾在 `ExitingEditMode → SpriteAtlasUtility.PackAtlases → GenerateAtlasTextures → GetRowSize` 路径原生崩溃。业务代码不得在 Play 切换回调、重建菜单或构建前置步骤中手工调用该打包 API。

通过 `MiniGameKit/Rotation/Build Profile` 选择平台。配置保存在 Editor 目录，不进入 Player：

| Profile | WebGL 宏 | LoginView |
| --- | --- | --- |
| Manual（初始值） | 两个平台宏均关闭 | 包含 |
| WeChat | WEIXINMINIGAME | 排除 |
| Douyin | ROTATION_DOUYIN | 排除 |

平台宏互斥，Profile 必须与宏及目标平台一致。编辑器模拟不继承资源构建时的排除上下文，因此仍可测试手动登录。
YooAsset 构建输出在 `Builds/YooAssetCandidates/<Profile>` 下；不要将 Manual 资源清单或旧 StreamingAssets 资源混入小游戏发布。
构建会检查采集资产依赖及最终 JSON 清单；小游戏中不得包含 LoginView。Player 构建还会检查 Resources 和启动场景的间接引用。
内置资源复制完成后记录平台和文件列表；小游戏 Player 构建拒绝未标记、来自其他平台或残留额外 Bundle 的 StreamingAssets。请重新构建所选平台的内置资源，不要手工保留旧包。

## 验收边界

固定版本微信 SDK 会从转换面板的 OnGUI 内同步检查更新并弹出对话框，可能破坏 IMGUI 的 Layout/Repaint 配对。
`WechatEditorUpdateCompatibility` 在项目 Editor 层预留该 SDK 的一次性检查状态，等转换窗口打开且编辑器处于空闲编辑模式时，通过 delayCall 执行原始更新检查。
不修改 PackageCache、不自动升级 SDK、不屏蔽其他 GUI 异常；若后续升级 SDK 导致内部契约变化，兼容层会明确警告并停止应用该补丁。更新提示中的下载或升级仍由用户选择。

源码检查、非 Unity 编译、桥接模拟和 Prefab YAML 检查不等于 Unity 导入或真机验收。
需要在现有 Unity 编辑器中确认四页绑定、图集显示、安全区、输入和按钮；随后分别在微信、抖音真机检查成功登录、失败重试、切后台和取消。
真机联调依赖服务端登记 gameId 1003、当前项目自己的两平台 AppID、请求域名白名单及可用 CDN。当前工作不创建服务端账号配置，不替换资源设置中尚未配置的 CDN 地址。
