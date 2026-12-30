# Mxui.Headless

在没有显示器、没有桌面环境的机器上测试 Mxui 应用和控件。Windows、Linux（包括只跑后台服务的服务器）和 macOS 都能用，结果一致。时间由测试推进，动画、提示和长按都不用真的等待。

| 包 | 用途 |
| --- | --- |
| `Mxui.Headless` | 无头平台、场景宿主、输入模拟 |
| `Mxui.Headless.MSTest` | MSTest 的 `[HeadlessTestMethod]` |
| `Mxui.Headless.XUnit` | xUnit v3 的 `[HeadlessFact]` |

## 测试整个应用

在测试工程里指明应用类型。带特性的测试在应用的界面线程上运行，可以直接创建窗口和控件。

```csharp
using MicroSugar.Mxui;
using MicroSugar.Mxui.Headless;

[assembly: HeadlessTestApplication(typeof(App))]

[TestClass]
public class LoginTests
{
    [HeadlessTestMethod]
    public void NameIsEdited()
    {
        var name = new TextBox();
        var window = new Window { Content = name, Width = 300, Height = 100 };
        window.Show();
        HeadlessNative.SetText(name, "张三");
        Assert.AreEqual("张三", name.Text);
        window.Close();
    }
}
```

xUnit 把 `[HeadlessTestMethod]` 换成 `[HeadlessFact]`，类上不用特性。

自绘内容按无障碍名称查找和点击：

```csharp
window.Find("保存");
window.MouseDown(new Point(20, 20));
window.MouseUp(new Point(20, 20));
window.KeyTextInput("你好");
```

不用测试框架的特性时，用 `HeadlessSession.Start<App>()` 启动应用，用 `session.Dispatch(...)` 在界面线程上执行，用 `session.Advance(...)` 推进时间。

释放会话时会先正常退出应用。30 秒内没有退出就抛出 `TimeoutException`，内部异常是 `Dispatch` 里第一个抛出的异常。常见原因是在 `OnStopping` 里等待还要用界面线程的任务，真实应用里这样写也会卡住。

## 只测一个自绘界面

不需要应用。

```csharp
var box = new DrawingTextBox();
using var scene = new DrawingScene { Content = box };
using var host = new HeadlessSceneHost(scene, new Size(400, 300));

host.Click(box);
host.KeyTextInput("你好");
host.Advance(TimeSpan.FromMilliseconds(300));
Assert.IsFalse(host.HasPendingFrame);   // 界面已静止，没有多余的重绘
```

`LastDamage` 是上一帧重绘的区域，可以用来发现看不见的动画让整窗重绘的问题。

## 文字宽度和截图

默认按固定的字符宽高计算文字，不需要字体，各系统结果相同，但不能截图。

需要真实文字和截图时，加上扩展包 `Mxui.SkiaRender`，在启动时调用 `UseSkiaSnapshots()`，之后可以用 `window.CaptureFrame()`。

## 不能代替什么

原生控件的外观、系统输入法、显卡绘制和各平台的窗口行为仍要在真实系统上验证。
