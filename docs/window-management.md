# 窗口管理

Mxui 自动登记应用里打开的窗口，并据此做两件事：

- 主人窗口关闭时，把属于它的窗口一起关闭。
- 按应用声明的策略，决定窗口关闭后要不要退出进程。

## 声明窗口的归属

```csharp
var child = new SomeWindow { Owner = mainWindow };   // 一句话，不用挂钩子
child.Show();
```

`mainWindow` 关闭时，`child` 会先走完自己的 `Closing`（有取消的机会），再关闭。

不要再手写下面的代码。漏写一次，就会留下一个没有任务栏入口、也没有人引用的窗口，用户只能用任务管理器结束进程：

```csharp
// 手写 cascade 的典型写法
var child = new SomeWindow();
mainWindow.Closed += (_, _) => child.Close();     // ← 每开一个附属窗口就要记得补一次
child.Show();
```

### `Owner` 包含什么

| 行为 | 状态 | 说明 |
|---|---|---|
| 一起关闭 | 已实现 | 由 Core 完成，所有平台都支持 |
| 浮在所有者之上 | WinForms、WinUI、GTK、macOS 已实现 | 用系统自己的窗口归属；其他平台只有一个窗口 |

`Owner` 不是全局置顶。要压在其他应用的窗口上，用 `IWindow.TopMost`。处理器的 `INativeWindowOwner` 可以查询系统的归属是否已经建立。

### 注意

- **不要把 `Owner` 指向从未 `Show()` 过的窗口**。判断依据是“所有者不在登记册里”，这样的子窗口会在任何一个窗口关闭后被一起关掉。
- 在 `Closing` 里拒绝关闭的窗口会留下来，不影响其他窗口继续关闭。所有者链最多处理 64 层。

## 设置退出策略

```csharp
protected override Task<bool> OnStarting()
{
    ExitMode = AppExitMode.OnLastWindowClosed;   // 最后一个窗口关了才退
    return base.OnStarting();
}
```

| `AppExitMode` | 什么时候退出 | 主视图不是窗口时 |
|---|---|---|
| `OnMainWindowClosed`（默认） | 主窗口显示过，并且已经关闭 | 没有窗口时退出 |
| `OnLastWindowClosed` | 没有窗口时 | 相同 |
| `Never` | 关闭窗口不会导致退出 | 相同 |

- 主窗口还没显示时，先关闭其他窗口不会退出应用。
- `Never` 适合关掉所有窗口后仍靠托盘图标运行的应用，在托盘菜单的“退出”命令中调用 `Shutdown()`。运行时改为 `OnLastWindowClosed` 会立即检查窗口数量，已经没有窗口就请求退出。
- 退出只请求一次。

`Owner` 决定谁带谁一起关闭，退出策略决定窗口关闭后进程要不要结束，两者互不影响。只设退出策略而不设 `Owner` 时，子窗口随进程一起消失，不会走自己的 `Closing`。

### 主动退出

退出应用请调用 `Shutdown()`。不要在 `Closing` 中直接调用平台的终止函数（如 macOS 的 `NSApplication.Terminate`），递归终止可能跳过托管收尾。使用 `TryShutdown()` 或 `CloseAll(false)` 时，子窗口拒绝关闭会保留其所有者，同一批次不会再询问该子窗口。

在 macOS 上使用框架默认应用委托时，按 ⌘Q、从应用菜单或 Dock 退出，以及系统注销或关机时收到的可取消终止请求，都会经过窗口的 `Closing`，可用 `e.Cancel = true` 取消退出。

在应用的托盘菜单里可以这样写（沿用 SampleCore 的命令类型）：

```csharp
tray.Menu.Items.Add(new TrayMenuItem("退出", new Command(() => Shutdown())));
```

- `Shutdown()` 可从任意线程调用，后台线程提交请求后立即返回，界面线程调用时当场关闭窗口。它关闭全部窗口，忽略 `Closing` 的取消。如果需要向用户确认保存，请先在界面线程调用 `TryShutdown()`。有窗口拒绝关闭时返回 `false`，已关闭的窗口不会重新打开。后台线程直接调用 `TryShutdown()` 会抛出 `InvalidOperationException`。
- 两种方式都适用于所有退出模式，包括没有窗口的托盘应用。请从 `OnRunning` 开始使用，就绪之前 `Shutdown()` 无操作，`TryShutdown()` 返回 `false`。应用只请求一次退出，先结束模态等待，再由宿主处理退出。浏览器和移动系统管理进程寿命。
- 自建的 `new Thread(...)` 默认是前台线程，通常会让 .NET 在消息循环返回后继续等待。线程池和 `Task.Run` 不会。可设 `IsBackground = true`，需要完成的工作请在 `OnStopping` 通知停止并等待。macOS 的 AppKit 可能直接终止进程，不保证等前台线程结束。

## 观察和关闭窗口

通过 `IMxuiApplication.Windows` 访问：

| 成员 | 说明 |
|---|---|
| `All` | 当前登记的窗口，只读快照 |
| `Active` | 当前激活的窗口，一定在 `All` 里，或者是 `null` |
| `IsMultiWindowSupported` | 平台是否支持多个窗口 |
| `Changed` | 窗口有变化，请重新读取 |
| `CloseAll(bool force = false)` | 关闭全部窗口，先关子窗口，再关所有者 |

```csharp
Windows.Changed += (_, e) =>
{
    // e.Kind ∈ { Opened, Closed, Activated, Unknown }；e.Window 是涉及的窗口
    // 本事件是"有变化，请重新拉取"，不是增量明细 —— 重新读 Windows.All 即可
};
```

- `Closed` 事件里的 `e.Window` 已经关闭，不要再操作它。
- 窗口在 `Show()` 时自动登记，关闭完成后自动移除，应用不用调用登记方法。关闭被取消时仍留在登记册里。
- `CloseAll(force: true)` 只是把拒绝关闭的窗口移出登记册，不能强制关闭原生窗口。
- 登记册不加锁，请只在 UI 线程上使用。
- `Register`、`Unregister`、`SetActive`、`ClearActive` 供框架内部使用，应用不要调用。

## 平台差异

| 平台 | 多窗口 | 随所有者关闭 | 浮在所有者之上 | 退出进程的方式 |
|---|---|---|---|---|
| WinForms | 支持 | 支持 | 支持 | `Application.Exit()` |
| WinUI 3 | 支持 | 支持 | 支持 | `Application.Current?.Exit()` |
| GTK3 | 支持 | 支持 | 支持 | `gtk_main_quit()` |
| GTK4 | 支持 | 支持 | 支持 | `_application?.Quit()` |
| macOS | 支持 | 支持 | 支持 | `NSApplication.SharedApplication.Terminate(null)` |
| Wasm | 不支持 | 支持 | 不适用 | 不做任何事，页面由浏览器结束 |
| Android | 不支持 | 支持 | 不适用 | 不做任何事，Activity 由系统管理 |
| iOS | 不支持 | 支持 | 不适用 | 不做任何事，iOS 禁止应用自己退出 |

- 单窗口平台只登记最新的一个窗口。被取代的窗口不再跟踪，它关闭时不会触发退出判断。
- 桌面平台会报告窗口激活，`Active` 随之更新。
- `Loaded` 和 `Shown` 每个窗口各触发一次。

## 给平台桥的开发者

登记册是纯 Core 逻辑，平台桥不用为它写代码，只实现 `IApplicationLifeCycle.RequestShutdown()`。

新增平台桥时检查：

- 实现 `IApplicationLifeCycle.RequestShutdown()`，并保证重复调用无害。平台没有对应操作时留空并写注释说明原因，不要抛异常。
- 单窗口平台在启动代码中调用 `.UseSingleWindow()`，多窗口平台可以用 `.UseMultiWindow()` 明确声明。不要在桌面平台上声明单窗口。

  ```csharp
  // 移动端 / Wasm 的启动代码
  .UseMxuiApp<SampleApp>()
  .UseSingleWindow()          // 或 .UseMultiWindow() 显式声明
  .Use(new XXXLifeCycle())
  .Build();
  ```

- 把原生激活事件转发到 `Window.OnActivated` 和 `OnDeactivated`，否则 `Windows.Active` 一直是 `null`。
- 原生窗口真正关闭后调用 `Window.OnClosed`，否则窗口不会移出登记册，应用也不会退出。
- “首次激活已报告”这类标记必须是实例字段。写成静态字段时，第二个窗口收不到 `Loaded`。
- 平台支持窗口归属时，把 `Owner` 映射过去，并实现 `INativeWindowOwner`。

修改登记册（`Source/Core/Core/Contexts/WindowManager.cs`）时要保持这些规则：

- **重复 `Show()` 只登记一次**，否则窗口数偏大，“最后一个窗口关闭”永远等不到。
- **用弱引用登记**。登记册只观察窗口，不拥有窗口；读取 `All` 时清理已经回收的项。
- **只在 `OnClosed` 里移除**，不在 `Close()` 里移除，因为平台可能取消关闭。
- **忽略不在登记册里的窗口的激活事件**，不要顺手登记，否则已关闭的窗口会重新参与退出判断。
- **批量关闭期间不逐个判断退出**，全部处理完后统一判断一次。

写测试时注意：

- 在 `GC.Collect()` 之前读取 `All`，临时列表会在 Debug 下保留窗口，使弱引用测试失败。请用 `Changed` 的次数确认已登记。
- 验证非法激活被忽略时，要断言没有触发 `Activated` 通知。`Active` 在读取时还会再检查一次，只看它的值发现不了写入侧的错误。
