using MicroSugar.Mxui;
using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// NativeViewHost（① 同进程原生视图托管）的实机验证载体。
///
/// <para>
/// <b>它验的是什么</b>：应用子类（覆写 <see cref="NativeViewHost.CreateNativeViewCore"/>
/// 工厂钩子，标准 NativeControlHost 用法）提供的平台原生视图，
/// 能不能被 mxui 布局树正常驱动 —— 内嵌视图随 SetFrame 摆位与填槽；
/// 拖动窗口大小观察跟随；airspace：内嵌区域上方画不了 mxui 自绘内容（设计如此）。
/// </para>
///
/// <para>
/// <b>平台子类怎么来</b>：平台知识归应用侧 —— 各平台宿主工程定义各自的
/// <c>NativeViewHost</c> 子类（覆写工厂钩子），并在入口里把
/// <see cref="ViewHostFactory"/> 指到它（静态注入，PopupWindow.PlatformPopupTweaks 先例）。
/// 未注入时显示说明文字（handler 通道八桥都在工作，"没准备演示"与"通道失效"是两回事）。
/// </para>
/// </summary>
public class NativeViewHostWindow : Window
{
    /// <summary>
    /// 平台注入点：由各平台宿主工程在入口处设置，返回平台特定的
    /// <see cref="NativeViewHost"/> 子类实例。null = 本平台未准备演示。
    /// </summary>
    public static Func<NativeViewHost>? ViewHostFactory { get; set; }

    public NativeViewHostWindow()
    {
        Title = "NativeViewHost 验证";
        Width = 720;
        Height = 520;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Colors.White);

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 12,
            Padding = new Thickness(20),
        };

        if (ViewHostFactory is null)
        {
            // 平台没注入工厂：说明文字即全部内容 —— handler 通道八桥都在，
            // "没准备演示"不是"通道失效"。
            stack.Children.Add(new TextBlock
            {
                Text = "本平台未注入 ViewHostFactory。\n" +
                       "请在宿主工程入口设置 NativeViewHostWindow.ViewHostFactory = () => new 你的宿主子类();\n" +
                       "（handler 与布局通道本身八桥都已实现。）",
                Foreground = Colors.Gray,
            });
            Content = stack;
            return;
        }

        // 显式尺寸格：300×160 的宿主，内嵌原生视图填满布局槽；
        // 拖动窗口大小不影响它（显式尺寸优先）。
        stack.Children.Add(new TextBlock
        {
            Text = "宿主 300×160（内嵌原生视图填满布局槽；拖动窗口大小它不变）：",
            Foreground = Colors.Black,
        });
        var host = ViewHostFactory();
        host.Width = 300;
        host.Height = 160;
        stack.Children.Add(host);

        // airspace 说明：不做"盖上去"的反向演示 —— 那是明确不支持的用法。
        stack.Children.Add(new TextBlock
        {
            Text = "内嵌区域由系统合成，自绘内容无法覆盖。" +
                   "见 window-hosting-design.md §4。",
            Foreground = Colors.Gray,
        });

        Content = stack;
    }
}
