# 应用级主窗口交接与根内容导航

应用启动后，可以把当前主窗口换成另一个窗口，或者只更换主窗口的内容。典型用法是登录成功后
从 Login 切换到 Main。切换时不会重新运行 Application，不会重复初始化 Use 功能，应用寿命也
不再由首个窗口决定。

`OnCreating()` 是唯一的首次视图入口，可以返回 Login 窗口。
本功能只处理 UI 交接，不提供身份认证、登录态存储或权限校验。

MxuiApplication 实现可选接口 `IApplicationMainViewHost`。接口只引用 IWindow/IVirtualView，
不依赖 Controls 或任何平台程序集；不使用运行期反射、程序集扫描或动态代码生成。

## 使用方式

所有操作须在 UI 线程、OnRunning 之后执行（通常是登录按钮完成认证后的 UI 回调）。
后台认证完成时使用 Dispatcher.InvokeAsync，不假设 await 必然回到 UI 线程。
还必须有仍在登记册中的主窗口；已关闭的根不能用来挂载新内容，托盘流程应保留/隐藏根而非先关闭再交接。

所有平台都可以复用已有窗口，这是移动端与 Wasm 的降级方式：

```csharp
// MyApp : MxuiApplication 内，创建一个未挂到其他容器上的内容根。
ReplaceMainContent(CreateMainContent());
```

若桌面业务明确需要关闭 Login、创建另一个 Main 窗口，先查询能力，再创建窗口。
同一段代码可以放在共享 App 中，不需要平台入口传递不同页面：

```csharp
var content = CreateMainContent();
if (IsMainWindowReplacementSupported)
{
    var main = new Window { Title = "Main", Width = 1100, Height = 760, Content = content };
    if (!TryReplaceMainWindow(main))
        throw new InvalidOperationException("Main window handoff was rejected.");
}
else
{
    ReplaceMainContent(content);
}
```

移动端不会进入窗口构造分支；不创建第二个 Activity/UIWindow/DOM 顶层宿主。
也不能把 new Window 当作 content 塞进另一个窗口。第三方生命周期没有声明交接能力时，
也应使用 ReplaceMainContent，不要关闭它绑定的首个窗口。

## 契约与资源归属

- MainWindow/MainView 指向当前根，不一定是 OnCreating 最初返回的对象。运行期间直接
  给 MainView 赋不同对象会报错，须通过交接 API；停止阶段也不能绕过该规则。
- TryReplaceMainWindow 先重绑平台观察者、登记/显示新窗口，再关闭旧窗口。新窗口不能有
  Owner 或 Parent；关闭 Login 时只级联其原有附属窗口，不把新 Main 误判为孤儿。
- closePrevious 默认 true。旧窗口正常 Closing 取消仍受尊重：它留作普通窗口，新 Main
  身份不回退。传 false 可以主动保留旧窗口，但关闭旧窗口不会再按“主窗口关闭”退出。
- 平台拒绝或目标在 Show 中立即关闭时返回 false；显示异常继续抛出。交接失败恢复旧根与
  平台绑定，退出判定延后到回退完成；若旧/新根都已关闭，仍按当前 ExitMode 请求退出。
- 新窗口已成功接管后，关闭旧窗口若抛异常，不撤销已经显示的 Main；异常交由调用方处理。
  创建候选窗口的调用方保有其资源归属。失败候选按正常 Close 清理；若关闭也被取消，
  它保留在登记册为普通窗口，调用方应决定何时关闭/释放，不伪造“窗口已消失”。
- ReplaceMainContent 要求非 null、未挂载、未释放的普通内容根；相同内容为幂等 no-op。
  通过 Window.Content 的 ViewHandler 完成 native detach/attach 与布局；映射失败尽力
  恢复旧内容并保留原始异常。不重新映射 native 控件、不创建重复平台服务。
- 旧内容解除 Parent，但不自动 Dispose。应用可能复用登录页，或需要释放其自绘 Scene、
  订阅及业务服务；调用方按自己的内容租期处理。主窗口身份切换不重跑 OnRunning/OnCreating。
- 禁止交接重入和后台线程操作。迟到的旧窗口关闭/旧 Run 回调不清理新根的应用租期。
  应用停止后根导航立即失效，初始化资源和平台服务按应用运行租期释放。

## 平台接线

| 平台 | 独立主窗口交接 | 根内容降级 | 生命周期处理 |
|---|---|---|---|
| WinForms | 支持 | 支持 | 可更换 MainForm 的应用级 ApplicationContext；旧首窗不自动退出消息循环；重绑应用激活观察者 |
| GTK3 | 支持 | 支持 | 首个窗口销毁不会直接退出，由 Core 窗口策略请求退出 |
| GTK4 | 支持 | 支持 | 新窗口加入已有 GApplication；激活当前根；通过 Hold/Release 让 Core 决定应用寿命 |
| macOS | 支持 | 支持 | 首个窗口关闭不会直接终止应用；首次激活观察者只触发 OnRunning 一次 |
| WinUI | 支持 | 支持 | 重绑当前窗口及应用状态观察者；退出请求只清理一次，解除窗口/应用事件 |
| Android / iOS / Wasm / HarmonyOS | 不支持 | 支持 | 根窗口与 Activity/UIWindow/DOM 不变，仅使用 Content 映射 |

桌面生命周期通过可选 IApplicationMainWindowLifeCycle 声明能力。TrySetMainWindow 只校验
原生目标并重绑生命周期观察者，不负责 Show、关闭、业务导航或重新 Run；返回 false 不得
修改旧绑定。Core 统一应用的 MainView、登记册与退出模式，平台保留真正退出的职责。
WinForms 上覆盖 MainForm 关闭的自动退出行为依据见
[ApplicationContext 源码](https://github.com/dotnet/winforms/blob/v10.0.0/src/System.Windows.Forms/System/Windows/Forms/ApplicationContext.cs#L115-L132)。
