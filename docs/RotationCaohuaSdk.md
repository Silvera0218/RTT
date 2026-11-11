# 曲速星航微信草花 SDK 接入

本项目沿用屎壳郎的草花微信接入方式：`RotationCaohuaSdk → CHGameManager / CHResult → CH-Call-JS.jslib → chSDK.js`。供应商 C#、原生桥及 JavaScript 文件位于 `Assets/CH_WX_SDK`，Newtonsoft JSON 使用与屎壳郎相同的 `com.unity.nuget.newtonsoft-json@3.2.1`。暂不接引力引擎。

`RotationCaohua.jslib` 仅提供微信 AppID、腾讯初始化状态检查及分享业务监听，不再承担 SDK Init/Login/EnterGame/Track 的自定义请求轮询。`rotation-caohua.js` 仅负责导出包启动时加载 SDK、关闭调试日志及初始化供应商共享依赖。发布流程仍使用曲速星航已有导出钩子，不需要手动执行屎壳郎的编辑器菜单。

## 参数填写

在 Unity 选择 `MiniGameKit > Rotation > Telemetry > Select SDK Settings`，或直接选择
`Assets/Resources/Config/RotationTelemetryGatewaySettings.asset`。

| Inspector 字段 | 参数来源 |
| --- | --- |
| Caohua App Id | 渠道包id |
| Caohua Wechat Id | 草花后台微信小游戏id，不是 wx 开头的 AppID |
| Caohua App Key | 草花后台appkey |
| Wechat Offer Id | 微信虚拟支付 offerID；默认 -1 表示未配置。无支付时，请先向草花确认可传 0，再填 0 |
| Sdk Role Level / Sdk Vip Level | SDK 和自定义网关共用的角色等级、VIP 等级，默认 1 / 0，按本游戏接入口径确认 |
| Tencent User Action Set Id | 腾讯广告id / 广点通后台数据源id |
| Tencent Secret Key | 腾讯广告key / 广点通后台密钥 |
| Server Id / Server Name | SDK 和网关共用的区服配置，默认 1 / default |
| Sdk Enabled | SDK 参数填齐后开启；独立于下面的网关 Is Enabled |

微信 AppID 沿用微信导出配置，并在真机通过 `wx.getAccountInfoSync` 获取；微信 AppSecret 只供游戏服务端登录使用。草花后台 appsecret 不用于本接入。激励广告位仍填写 `RewardedAdSettings.asset`；订阅消息 ID 不属于本次接入。

`offerID=0` 只按原值传给草花，不等于已开通支付，也不是免费支付。本项目没有连接 SDK 支付方法。

自定义埋点网关仍在同一资产中配置：中间件游戏id→Middleware App Id，平台渠道ID→Platform Channel Id，投放渠道id→Advertising Channel Id，投放子渠道ID→Advertising Sub Channel Id，渠道应用id→Channel App Id。Game Key 使用单独分配的 `game_key`，不能用 SDK appkey/appsecret 代替。Production Batch 和 Middleware Version 留空即可使用游戏版本号。未取得 game_key 时保持网关 Is Enabled 关闭，可以独立开启 Sdk Enabled。

## 角色身份约定

角色身份沿用屎壳郎 `CreateStableRoleId`：对 UTF-8 编码的 `http-json-role|` 加登录 `account_id` 计算 MD5，取前 6 字节按大端转为正整数（最小为 1），以十进制字符串作为 `role_cp_id`。自定义网关 `cpRoleId` 和草花 SDK `EnterGame/UpdateRole` 的 `cr` 使用同一结果。`player_id` 仍为草花 SDK 用户 ID；登录鉴权、存档账号和网关 `pfuid` 仍使用原始游戏账号，不要求登录接口新增字段。

游戏尚处于测试阶段，本次不迁移旧角色标识对应的埋点缓存、计数或看板历史记录，也不主动删除测试缓存。验收以更新客户端后新产生的事件为准；网关账号映射仍沿用屎壳郎协议。

## 运行和发布

1. 启动时通过 `CHGameManager.CommonFunctionSync` 初始化腾讯广告，再调用供应商 `Init`、`Login`，成功后调用 START_APP。`Login` 内部沿用供应商的 WASM token 设置及原生回调流程。真实参数、SDK token 和原始响应不输出到项目日志。
2. 游戏继续原有微信登录；SDK 不作为游戏登录的前置条件。游戏登录成功后用账号角色信息调用 EnterGame；后续归因事件串行等待角色关联。未调用成功的 SDK 行为按项目、账号和角色保存在本地；切号停止旧账号的调用，保留待处理数据，重新登录同一账号并完成角色关联后恢复。每个队列最多保留 2048 条，达到上限会告警，不覆盖已有事件。
3. 先上报 LOAD_FINISH，再上报新手引导开始；并上报引导完成、关卡进入/成功/失败/退出、广告入口展示/点击/完整观看。关卡时长复用当前前台在线计时（包括广告观看）；腾讯关卡事件的 ad_cnt 只累计该关完整观看的广告，跳过和失败不计数。业务广告结果事件仍保留全部结果。入口编号为复活 1001、同色 1002、炸弹 1003、补充 1004，并非微信 adunit 字符串。
4. SDK 每次调用最多等 15 秒。Init/Login/EnterGame/UpdateRole 明确收到失败回调后，按 30、60、120 秒间隔重试；超时后停止该 SDK 会话，避免迟到响应和重试串线，未调用的行为留到下次启动恢复。两种情况均不阻止游戏登录、保存和广告奖励。
5. 先运行 `Validate SDK Settings`，再沿用项目微信发布流程完整构建。导出扩展会将 SDK 复制到微信包的 plugins，并在 weapp-adapter 后加载 rotation-caohua.js。不要只更新 YooAsset 资源包，也不要手工编辑导出目录来维护接入。
6. 按接入方提供的域名清单配置微信后台网络域名；上传体验版，验证 SDK Init/Login、EnterGame 和代表性事件，再让数据负责人检查对应后台入库。

`trackByTX` 没有入库回调，方法调用完成不代表后台已收到。SDK 队列在调用返回后移除条目；若调用后本地写入失败，恢复时可能再次调用，供应商接口没有本项目可用的去重确认协议。该接口也没有历史事件时间参数，延迟调用不能保证还原原始归因时间。参数静态校验、编译与模拟检查不能替代真机及后台验收。

微信业务埋点的 `player_id` 使用草花 Login 返回的 `ui`；网关外层 `pfuid` 仍为游戏账号，与屎壳郎保持一致。SDK 身份未返回时，事件按网关配置和游戏账号持久保存（每账号最多 2048 条），保留事件发生时间、属性和 `log_id`。取得 `ui` 后再签名进入发送队列，交接写入成功后才移除暂存条目；SDK 失败、退出或切号不清除待发数据，也不回退成游戏账号上报。仅在同一账号再次登录时绑定它的 SDK 身份。SDK 身份等待期间持续更新最新会话快照，下一次启动可恢复登出。本地存档、创角版本和在线累计不因上报身份变化迁移或清零。

新创角先保存待发标记，事件可靠入队后再完成标记；失败后沿用原 `log_id` 重试。旧版本已经丢失且没有待发记录的历史事件无法凭空还原，不给所有老玩家补造一次创角。登录缺少服务器 IP 时仍发送 `role_login`，`ip_address` 为空并告警，需由接收方确认是否允许空值；客户端不伪造 IP。

网关只在 HTTP 成功且 JSON `code=200` 后删除事件。失败事件保留并轮转到队尾，按 15～120 秒间隔重试，避免单个拒收事件长期挡住其他事件。重试保持原 `log_id`，接收端仍需按该字段去重。登录前的启动步骤会等待当前启动获得游戏账号；在取得任何账号前就结束的匿名启动，无法按现有必填账号协议可靠归属，不能伪造账号或归到下次登录的其他玩家。

微信的项目存储统一经过 `PersistentPlayerPrefs → MiniGameKitStorage.jslib → wx.setStorageSync`，沿用原键和值类型，写入成功后才推进队列和存档状态。读写失败不会按空存档处理或自动清空旧数据；队列打开失败会在后续发送/刷新时重试。存储空间不足、持久数据损坏等情况下无法承诺新事件必定保存，应按诊断处理。在线计时保存失败不会中断前后台处理、队列刷新或清理；账号资料及上下文尚未准备完成时，登录重试不会跳过绑定。

打开 Debug Event Logging 后，`stage=identity` 输出游戏账号、项目、平台、渠道应用编号和 `log_id`；对应的 `stage=sending` 包含 SDK `player_id` 和原事件时间，`stage=accepted` 表示网关确认接收。出现“网关已接收、平台查不到”时，用同一 `log_id` 请接收方核查项目分流、账号关联和落库记录；不能把 `accepted` 等同于最终看板已经显示。此日志不输出签名、密钥或原始响应。

## 服务端边界

微信菜单分享已接入：游戏账号绑定后监听好友分享与朋友圈分享，分别通过 SDK 上报 `SHARE`，参数 `target=APP_MESSAGE` / `TIME_LINE`，与屎壳郎一致。事件沿用 SDK 的角色绑定队列；退出账号、切号、销毁时移除旧监听，旧回调失效。SDK 关闭时不注册统计监听；不支持的分享 API 单独跳过，不影响登录和玩法。使用微信默认分享卡片，不附加账号查询参数，也不新增业务分享按钮。

这里统计发起分享，取消分享也可能已经产生事件；不代表分享成功、好友点击或拉新，不据此发奖励。完整微信构建后，在体验版分别从菜单发起好友/朋友圈分享，由数据后台核对 `SHARE` 和 `target`。仅模拟、编译通过不代表真机回调或后台入库已验收。

屎壳郎会把草花用户 ID 作为 `sdk_user_id` 传给游戏服务器。本次保留曲速星航原有登录协议，不传该字段；SDK 内部的用户及角色关联已经独立接入。若要求服务端也关联 SDK 用户，需要后端先确认接口支持，再补客户端传参。不要直接把草花用户 ID 替换为现有游戏账号 ID。

屎壳郎的游戏服务器心跳和退出请求用于服务端会话、在线人数及超时离线判断，曲速星航尚无已确认的对应接口契约，未直接照搬 URL。草花内部心跳不等于游戏服务器心跳。游戏服务器暂未接这部分，不会阻断客户端直发自定义网关的登录、关卡、道具或广告事件；可靠的强杀离线/实时在线人数仍需要后端会话支持，并确认服务端登出与客户端 `role_logout` 的去重口径。

## SDK 来源

供应商源包为 `CHSDK_WX_202610301800.unitypackage`，草花 JavaScript 中的 `sdktime` 为 `202610301800`，随包腾讯 SDK 为 `1.5.11`。本次选取其运行时 C#、JavaScript 和原生桥文件；C# 层保留屎壳郎的回调槽先释放、日志脱敏改动，移除未使用的 UI 命名空间引用，原生桥保留 `UTF8ToString` 兼容改动。SDK 调用接口与屎壳郎使用版本一致。

没有覆盖项目已有微信转换插件，也没有导入供应商示例、好友排行/赠礼开放数据域、云函数或混淆工具。供应商编辑器菜单的启动注入由项目导出钩子完成。包是 SDK 安装包，不是完整接入文档；未取得新版完整接入文档。供应商默认易盾 productId 与新包导出工具及屎壳郎一致。域名、支付或风控参数如有额外要求，应由接入方确认；不复制屎壳郎游戏的密钥、渠道编号或 SDK 资产配置。

## 微信资料与构建注意事项

玩家点击大厅头像后才通过微信原生授权按钮获取昵称和头像；拒绝后可重试。资料按游戏账号保存在本地，授权成功后更新后续埋点的角色名称及草花角色信息，不重开登录会话，也不重置在线时长。界面不支持的字符按屎壳郎方式替换显示，保存和上报保留原始昵称。

授权弹窗导致暂停时只隐藏按钮，保留当前账号的授权结果；销毁或切号才释放。资料写入暂时失败时保留已同意的结果并重试保存，原生按钮暂时不可用时按间隔重试创建。微信授权、头像下载及后台入库仍需分别在体验版验收。

头像授权不需要好友关系链或 Layout 插件。当前没有好友排行榜业务，保持 `MiniGameConfig.SDKOptions.UseFriendRelation` 关闭。以后确需开放数据域时，需同时实现业务并在该小游戏的微信后台添加所依赖的插件；不能只打开导出开关。

微信 WASM 输出目录由 `RotationWechatExportLifecycle.afterBuildTemplate` 在 SDK 清理、替换模板后补齐，避免 Brotli 写入不存在的 wasmcode 目录。自定义模板保留非空的分包入口，导出结束检查代码分包及数据分包。

资料功能增加了 MainView 的头像和昵称绑定，发布时必须配套构建并发布 YooAsset 资源，上传候选后还需确认上线切换版本指针；旧主界面资源不能配新版代码。C# 修改需要重新构建微信小游戏包，仅上传 OBS 资源不会更新程序代码。
