# WinUI 合成对象的释放

写 WinUI 的合成动画，或排查 WinUI 进程突然退出时，先看这里。

## 规则

**不要主动释放 `AnimationController`**（`TryGetAnimationController` 得到的对象，不调用 `Dispose`，也不放进 `using`）。停止动画、解除绑定，然后把引用置空即可，它由所属的动画持有。

原因：停止动画后，系统还会把控制器留在“下一次提交时要重建”的列表里。这时主动释放，对象立即销毁，下一次 XAML 提交画面就会访问它，进程直接终止。

```csharp
clock.StopAnimation("Progress");
_controller = null;          // 正确：动画持有它
// _controller.Dispose();    // 错误：下一次提交时进程可能终止
```

其他合成对象（动画、属性集、表面、画刷、批次）在停止和解除引用之后释放，没有发现问题。新增会被系统排队处理的对象时，按下面的办法先验证，再决定能不能主动释放。

## 怎么认出这类问题

| 特征 | 说明 |
|---|---|
| 进程直接消失，没有托管异常 | 应用的异常处理收不到任何东西 |
| 退出代码 `0xC0000409` 或 `0xC0000005` | 前者是系统发现调用了已销毁对象后主动终止（事件日志里模块是 `ucrtbase.dll`，参数 7），后者是访问违规，模块是 `dcompi.dll` |
| 调用栈在 XAML 提交画面里 | `Microsoft_UI_Xaml` 的 `CommitMainDevice` → `dcompi` 的 `CDevice::Commit` → `CRebuildableObjectList::Rebuild` |
| 时有时无，与操作次数有关 | 反复开始和结束动画时更容易出现 |

另一个 WinUI 项目也用转储查到同一原因：停止并关闭控制器会崩溃，只停止不关闭不会，见 [openclaw-windows-node #2425](https://github.com/openclaw/openclaw-windows-node/pull/2425)。上面的函数名来自那里。

## 怎么排查

1. **让问题稳定出现**：后台线程不断 `GC.Collect()` 加 `GC.WaitForPendingFinalizers()`，同时反复开始和结束动画。
2. **找所有主动释放**：列全崩溃前释放的合成对象类型，**逐类**去掉释放再试，一次只改一类。漏掉一类就可能误以为与释放无关。
3. **取转储**：`0xC0000409` 会绕过 .NET 自己的转储功能（`DOTNET_DbgEnableMiniDump` 不生成文件）。用 Windows 错误报告的 `LocalDumps`，或用调试器启动。再用微软公开符号看 `dcompi` 最上面几层函数名。
4. **搜公开案例**：用函数名和模块名搜，不要只搜现象描述。
5. **在有真实显示器的设备上确认**。虚拟显示器的合成次数少，时间数据不能直接用，要按合成次数看。

## 代码和测试

- 框架里的释放代码在 `Source/Bridges/Mxui.WinUI.Render/WinUIRenderSurfaceHost.IndependentComposition.cs` 的 `NativeGroup.Release()`。
- 回归测试是 `Source/Tests/WindowActivation.WinUI.Tests`，参数 `animations`。**改动 WinUI 的独立动画时要跑一次**，失败的表现是进程退出，不是断言失败。
- 这段代码只在应用把动画方式设为 `Auto` 或 `IndependentRequired` 时使用。`1.0.0-rc.1` 之前的版本会主动释放控制器，可能因此退出，请升级。
