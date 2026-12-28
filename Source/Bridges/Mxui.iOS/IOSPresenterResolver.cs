using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 iOS 的 <c>UIViewController</c>。
///
/// <para>
/// ★ <b>它是从 <c>FileDialogHandler</c> 里搬出来的</b>（2026-09-21，写消息框桥时）。
/// 两座桥要的是<b>同一条</b>判据：iOS 上"从一个虚拟视图找到能 <c>PresentViewController</c> 的控制器"
/// 这件事与"要呈现的是文件选择器还是消息框"毫无关系。
/// 与 GTK4 桥把 <c>GtkDialogError.IsDismissed</c> 从 <c>FileDialogHandler</c> 里抽出来共用
/// 是同一个手法 —— <b>纯搬迁，行为一字未改</b>。
/// </para>
///
/// <para>
/// ⚠️ <b>不能跨桥共用</b>：macOS 桥要的是 <c>NSWindow</c>（sheet 的父窗口），
/// 判据完全不同（那边连 <c>UIViewController</c> 都没有）。所以本类型只服务本工程。
/// </para>
///
/// <para>
/// <b>四步，按精度从高到低</b>：
/// </para>
/// <list type="number">
/// <item><b>owner 的平台对象本身就是 <c>UIViewController</c></b> —— 直接命中。</item>
/// <item><b>owner 是 <c>UIWindow</c></b> —— 取它的 <c>RootViewController</c>。</item>
/// <item><b>owner 是窗口里的某个视图</b>：顺着 <c>NextResponder</c> 往上传，
/// 找到第一个 <c>UIViewController</c>（UIKit 的响应者链就是这么走的，
/// 这也是"视图属于哪个控制器"唯一可靠的说法）。</item>
/// <item><b>退到主窗口的根控制器</b>（<c>IOSContext.MainWindow</c>，由
/// <c>ApplicationLifeCycle.StartApplication</c> 设置）。</item>
/// </list>
///
/// <para>都拿不到就返回 <c>null</c>，由调用方按"这次呈现起不来"收场（<b>绝不抛</b>）。</para>
/// </summary>
internal static class IOSPresenterResolver
{
    /// <summary>
    /// 解析出用于呈现的控制器。<paramref name="owner"/> 可以是 <c>null</c>
    /// （契约允许"不指定宿主"），那时直接走第 4 步的主窗口兜底。
    /// </summary>
    internal static UIViewController? Resolve(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is UIViewController controller) return controller;
        if (platformView is UIWindow window) return window.RootViewController;
        if (platformView is UIView view) return FindViewController(view);

        return IOSContext.MainWindow?.RootViewController;
    }

    /// <summary>
    /// 顺响应者链找到承载这个视图的控制器。找不到交 <c>null</c>。
    ///
    /// <para>
    /// ⚠️ <c>NextResponder</c> 在链尾是 <c>null</c>（也可能回到 <c>UIApplication</c>），
    /// 所以循环以"走到 <c>null</c>"收场，不会打转。
    /// </para>
    /// </summary>
    private static UIViewController? FindViewController(UIView view)
    {
        var responder = view.NextResponder;

        while (responder is not null)
        {
            if (responder is UIViewController controller) return controller;
            responder = responder.NextResponder;
        }

        return null;
    }
}
