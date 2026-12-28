using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 3 平台专用窗口扩展方法。
/// 这些方法在 WinForms 端没有等价实现，因此不进入 Core 层接口。
/// 使用前请引入命名空间 MicroSugar.Mxui.WinUI。
/// </summary>
public static class WindowExtensions
{
    /// <summary>
    /// 设置 WinUI 3 标题栏颜色（前景、背景、按钮背景、按钮悬浮背景、
    /// 按钮按下背景、按钮前景）。任一参数传 null 表示保留当前值不改动。
    /// </summary>
    public static void SetTitleBarColors(
        this IWindow window,
        Color? backgroundColor = null,
        Color? foregroundColor = null,
        Color? buttonBackgroundColor = null,
        Color? buttonHoverBackgroundColor = null,
        Color? buttonPressedBackgroundColor = null,
        Color? buttonForegroundColor = null)
    {
        var w = GetWindowOrThrow(window, nameof(SetTitleBarColors));
        var titleBar = w.AppWindow?.TitleBar;
        if (titleBar is null) return;

        if (backgroundColor.HasValue)              titleBar.BackgroundColor = backgroundColor.Value;
        if (foregroundColor.HasValue)              titleBar.ForegroundColor = foregroundColor.Value;
        if (buttonBackgroundColor.HasValue)        titleBar.ButtonBackgroundColor = buttonBackgroundColor.Value;
        if (buttonHoverBackgroundColor.HasValue)   titleBar.ButtonHoverBackgroundColor = buttonHoverBackgroundColor.Value;
        if (buttonPressedBackgroundColor.HasValue) titleBar.ButtonPressedBackgroundColor = buttonPressedBackgroundColor.Value;
        if (buttonForegroundColor.HasValue)        titleBar.ButtonForegroundColor = buttonForegroundColor.Value;
    }

    /// <summary>
    /// 设置窗口是否把内容扩展到标题栏区域（自定义标题栏的前提）。
    /// extend 为 true 时，可指定 customTitleBarElement 作为自定义拖动区元素；
    /// 若 extend 为 false，则恢复系统默认标题栏。
    /// </summary>
    public static void SetExtendsContentIntoTitleBar(
        this IWindow window,
        bool extend,
        UIElement? customTitleBarElement = null)
    {
        var w = GetWindowOrThrow(window, nameof(SetExtendsContentIntoTitleBar));
        w.ExtendsContentIntoTitleBar = extend;
        if (extend && customTitleBarElement is not null)
            w.SetTitleBar(customTitleBarElement);
    }

    /// <summary>
    /// 设置窗口系统背景，例如 MicaBackdrop 或 DesktopAcrylicBackdrop。
    /// 传 null 表示清除背景。
    /// </summary>
    public static void SetSystemBackdrop(this IWindow window, SystemBackdrop? backdrop)
    {
        var w = GetWindowOrThrow(window, nameof(SetSystemBackdrop));
        w.SystemBackdrop = backdrop;
    }

    /// <summary>
    /// 软设置窗口的最小/最大尺寸。
    /// WinUI 3 AppWindow 当前没有公开的 ResizeBounds 可写 API，
    /// 本方法通过监听 Window.SizeChanged 事件，在超出约束时强制 Resize，
    /// 实现"近似约束"的效果。任一方向传 0 表示不约束。
    /// </summary>
    public static void SoftSetMinMaxSize(
        this IWindow window,
        double minWidth = 0, double minHeight = 0,
        double maxWidth = 0, double maxHeight = 0)
    {
        var w = GetWindowOrThrow(window, nameof(SoftSetMinMaxSize));
        if (w.AppWindow is null) return;

        void Handler(object s, WindowSizeChangedEventArgs e)
        {
            var size = w.AppWindow.Size;
            int w0 = size.Width, h0 = size.Height;
            if (minWidth > 0 && w0 < minWidth) w0 = (int)minWidth;
            if (minHeight > 0 && h0 < minHeight) h0 = (int)minHeight;
            if (maxWidth > 0 && w0 > maxWidth) w0 = (int)maxWidth;
            if (maxHeight > 0 && h0 > maxHeight) h0 = (int)maxHeight;
            if (w0 != size.Width || h0 != size.Height)
                w.AppWindow.Resize(new Windows.Graphics.SizeInt32(w0, h0));
        }

        w.SizeChanged -= Handler;
        w.SizeChanged += Handler;
    }

    /// <summary>
    /// 预留 API：设置任务栏进度条。
    /// WinUI 3 AppWindow 目前无公开进度条属性，若后续版本提供可在此处落地。
    /// 当前版本调用不会产生任何效果，调用安全，不抛异常。
    /// </summary>
    public static void SetTaskbarProgress(this IWindow window, ulong progressValue, ulong progressTotal)
    {
        // 预留：AppSDK 提供官方接口时在此补全
    }

    /// <summary>
    /// 获取底层 Microsoft.UI.Xaml.Window 实例。
    /// 用于 WinUI 端高级自定义（如设置 AppWindow.Presenter 等）。
    /// 返回 null 表示当前窗口不是由 WinUI 3 桥接层承载。
    /// </summary>
    public static Window? GetPlatformWindow(this IWindow window)
    {
        if (window?.Handler?.PlatformView?.View is Window w) return w;
        return null;
    }

    private static Window GetWindowOrThrow(IWindow window, string operation)
    {
        if (window is null)
            throw new ArgumentNullException(nameof(window));
        var w = window.Handler?.PlatformView?.View as Window;
        if (w is null)
        {
            var actual = window.Handler?.PlatformView?.View?.GetType().FullName ?? "(no platform view)";
            throw new InvalidOperationException(
                operation + " is only valid on windows backed by a WinUI 3 Window. Actual: " + actual);
        }
        return w;
    }
}