# MiniGameKit 输入框架

## 公共契约

MiniGameKit.Core.Input 提供设备采集、主触点所有权、点击/四向滑动识别和同帧缓存。UguiPointerBlocker 通过注入 EventSystem 判断 UGUI 命中；框架不包含游戏动作、Excel 表或资源地址。

组合根或业务模块负责创建 IInputService 并注册到合适的作用域。以下变量由项目提供：settingsAsset 为已加载的 GestureSettingsAsset，registeredKeys 为 KeyCode 数组，eventSystem 为现有 EventSystem，scope 为 IServiceScope。

```csharp
using MiniGameKit.Core;
using MiniGameKit.Core.Input;
using MiniGameKit.UI;
```

```csharp
GestureSettings options = settingsAsset.CreateSettings();
var source = new UnityInputSource(registeredKeys, settingsAsset.EnableTouch, settingsAsset.EnableMouse);
IInputService input = new InputService(source, new UguiPointerBlocker(eventSystem), options);
scope.Register<IInputService>(input);
InputFrame frame = input.Capture(gesturesEnabled: true);
```

主线程调用；同帧重复 Capture 共享采样与结果。关闭手势不会关闭快捷键采集。快照借用按键缓冲，只在当前帧有效，不得跨帧或跨 Reset 保存。

暂停、失焦、禁用和流程切换时由消费者调用 Reset，恢复后重新按下；公共 Application 不会自动替业务创建或重置输入服务。Reset/Dispose 可重复调用。

## 配置和识别

通过 `Create > MiniGameKit > Input > Gesture Settings` 创建 SO，由目标游戏决定序列化绑定或资源服务加载。模板没有预置 BattleGestureSettings、InputSettings 分组或自动输入启动步骤；Sample 使用 UGUI 按钮。

默认值：点击移动 12 像素、点击 0.3 秒、滑动 54 像素、滑动 0.58 秒、方向半角 30°。距离为屏幕像素、时间为 unscaled seconds，Touch/Mouse 开关来自 SO。校验拒绝非法范围、NaN、Infinity，以及点击距离不小于滑动距离；缺少 SO 不能用运行时默认实例兜底。

一次按下最多产生一次点击或滑动。滑动触发后不再点击；点击按整个手势最大离开距离判断。UI 起始触摸不参与，已跟踪手势进入 UI 后取消；丢失、取消、Reset 后只接受新的 Began。点击/方向到游戏动作的映射由业务消费 InputFrame 完成。

## 接入示例的范围

来源项目 PhotonDrift 曾将点击映射为换道、上滑映射为冲刺，使用其 BattleGestureSettings 和业务菜单；这些是外部项目示例，不是本模板提供的设置资产、菜单或默认动作。新游戏自行选择配置路径和收集规则，不应复制 Drift 的玩法表和控制器。

## 验证

本仓库可运行结构检查和 Editor/WebGL 条件源码编译，见 [验证工具](../../../tools/README.md)。来源项目的 InputFramework.Runner 与 Verify-Integration.ps1 不在本仓库。

Unity 手动验收应覆盖 UI 起始触摸、多指、拖入 UI、单次手势单次动作、暂停/失焦后重新按下、SO 校验和实际设备分辨率。无分配与耗时需 Profiler 验证；离线编译不证明微信触摸结果。
