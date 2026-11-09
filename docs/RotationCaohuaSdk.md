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

## 运行和发布

1. 启动时通过 `CHGameManager.CommonFunctionSync` 初始化腾讯广告，再调用供应商 `Init`、`Login`，成功后调用 START_APP。`Login` 内部沿用供应商的 WASM token 设置及原生回调流程。真实参数、SDK token 和原始响应不输出到项目日志。
2. 游戏继续原有微信登录；SDK 不作为游戏登录的前置条件。游戏登录成功后用账号角色信息调用 EnterGame；后续归因事件串行等待角色关联。切号会丢弃旧账号排队事件。
3. 先上报 LOAD_FINISH，再上报新手引导开始；并上报引导完成、关卡进入/成功/失败/退出、广告入口展示/点击/完整观看。关卡时长复用当前前台在线计时（包括广告观看）；腾讯关卡事件的 ad_cnt 只累计该关完整观看的广告，跳过和失败不计数。业务广告结果事件仍保留全部结果。入口编号为复活 1001、同色 1002、炸弹 1003、补充 1004，并非微信 adunit 字符串。
4. SDK 每次调用最多等 15 秒。超时后停止该 SDK 会话，避免迟到响应和重试串线；不阻止游戏登录、保存和广告奖励。重新打开小游戏后重新初始化。
5. 先运行 `Validate SDK Settings`，再沿用项目微信发布流程完整构建。导出扩展会将 SDK 复制到微信包的 plugins，并在 weapp-adapter 后加载 rotation-caohua.js。不要只更新 YooAsset 资源包，也不要手工编辑导出目录来维护接入。
6. 按接入方提供的域名清单配置微信后台网络域名；上传体验版，验证 SDK Init/Login、EnterGame 和代表性事件，再让数据负责人检查对应后台入库。

`trackByTX` 没有入库回调，方法调用完成不代表后台已收到。参数静态校验、编译与模拟检查不能替代真机及后台验收。

微信业务埋点的 `player_id` 使用草花 Login 返回的 `ui`；网关外层 `pfuid` 仍为游戏账号，与屎壳郎保持一致。SDK 身份未返回时，当前账号的网关事件暂存在内存（最多 128 条，并保留事件发生时间），取得 `ui` 后再签名并进入持久化队列。SDK 失败或未开启时不回退成游戏账号上报；切号、退出会清理未绑定身份的暂存事件，避免串号。SDK 身份等待期间只保留最新会话快照。本地存档、创角版本和在线累计继续按原有游戏账号/角色键保存，不因上报身份变化迁移或清零。

## 服务端边界

微信菜单分享已接入：游戏账号绑定后监听好友分享与朋友圈分享，分别通过 SDK 上报 `SHARE`，参数 `target=APP_MESSAGE` / `TIME_LINE`，与屎壳郎一致。事件沿用 SDK 的角色绑定队列；退出账号、切号、销毁时移除旧监听，旧回调失效。SDK 关闭时不注册统计监听；不支持的分享 API 单独跳过，不影响登录和玩法。使用微信默认分享卡片，不附加账号查询参数，也不新增业务分享按钮。

这里统计发起分享，取消分享也可能已经产生事件；不代表分享成功、好友点击或拉新，不据此发奖励。完整微信构建后，在体验版分别从菜单发起好友/朋友圈分享，由数据后台核对 `SHARE` 和 `target`。仅模拟、编译通过不代表真机回调或后台入库已验收。

屎壳郎会把草花用户 ID 作为 `sdk_user_id` 传给游戏服务器。本次保留曲速星航原有登录协议，不传该字段；SDK 内部的用户及角色关联已经独立接入。若要求服务端也关联 SDK 用户，需要后端先确认接口支持，再补客户端传参。不要直接把草花用户 ID 替换为现有游戏账号 ID。

## SDK 来源

供应商源包为 `CHSDK_WX_202610301800.unitypackage`，草花 JavaScript 中的 `sdktime` 为 `202610301800`，随包腾讯 SDK 为 `1.5.11`。本次选取其运行时 C#、JavaScript 和原生桥文件；C# 层保留屎壳郎的回调槽先释放、日志脱敏改动，移除未使用的 UI 命名空间引用，原生桥保留 `UTF8ToString` 兼容改动。SDK 调用接口与屎壳郎使用版本一致。

没有覆盖项目已有微信转换插件，也没有导入供应商示例、好友排行/赠礼开放数据域、云函数或混淆工具。供应商编辑器菜单的启动注入由项目导出钩子完成。包是 SDK 安装包，不是完整接入文档；未取得新版完整接入文档。供应商默认易盾 productId 与新包导出工具及屎壳郎一致。域名、支付或风控参数如有额外要求，应由接入方确认；不复制屎壳郎游戏的密钥、渠道编号或 SDK 资产配置。

## 微信资料与构建注意事项

玩家点击大厅头像后才通过微信原生授权按钮获取昵称和头像；拒绝后可重试。资料按游戏账号保存在本地，授权成功后更新后续埋点的角色名称及草花角色信息，不重开登录会话，也不重置在线时长。界面不支持的字符按屎壳郎方式替换显示，保存和上报保留原始昵称。

头像授权不需要好友关系链或 Layout 插件。当前没有好友排行榜业务，保持 `MiniGameConfig.SDKOptions.UseFriendRelation` 关闭。以后确需开放数据域时，需同时实现业务并在该小游戏的微信后台添加所依赖的插件；不能只打开导出开关。

微信 WASM 输出目录由 `RotationWechatExportLifecycle.afterBuildTemplate` 在 SDK 清理、替换模板后补齐，避免 Brotli 写入不存在的 wasmcode 目录。自定义模板保留非空的分包入口，导出结束检查代码分包及数据分包。

资料功能增加了 MainView 的头像和昵称绑定，发布时必须配套构建并发布 YooAsset 资源，上传候选后还需确认上线切换版本指针；旧主界面资源不能配新版代码。C# 修改需要重新构建微信小游戏包，仅上传 OBS 资源不会更新程序代码。
