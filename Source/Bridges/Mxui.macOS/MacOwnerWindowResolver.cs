using AppKit;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 macOS 的 <c>NSWindow</c>。
///
/// <para>
/// <b>三步，按精度从高到低</b>：
/// </para>
/// <list type="number">
/// <item><b>owner 的平台对象本身就是 <c>NSWindow</c></b> —— 直接命中（<c>IWindow</c> 的常态）。</item>
/// <item><b>owner 是窗口里的某个视图</b> —— 取它的 <c>Window</c>（Cocoa 里"这个视图属于哪个窗口"
/// 就这一个答案）。</item>
/// <item><b>退到当前的键窗口 / 主窗口</b>：前者是用户此刻在看的那个，更贴近"这次操作属于谁"。</item>
/// </list>
///
/// <para>
/// <b>★ 它由 <c>FileDialogHandler</c> 搬出来</b>（2026-09-21，写消息框桥时）：
/// 文件对话框与消息框要的是<b>同一条</b>判据，留在两处将来就要改两处、
/// 且很可能只改一处。这是<b>纯搬迁</b>，行为一字未改
/// （与 GTK4 抽出 <c>GtkDialogError</c>、iOS 抽出 <c>IOSPresenterResolver</c> 同一处置）。
/// </para>
///
/// <para>
/// ⚠️ <b>刻意不做成跨桥共用</b>：iOS 那边要的是 <c>UIViewController</c>，
/// 判据形状完全不同（四步、含 responder 链），不存在一份能同时服务两边的实现。
/// 这与 <c>GtkDialogError</c> 只能留在 GTK 那一族是同一个道理。
/// </para>
///
/// <para>
/// <b>拿不到时的含义，两桥不同</b>（这一条要写在调用点上，别以为"都是 null 就是同一件事"）：
/// </para>
/// <list type="bullet">
/// <item><b>文件对话框</b>：不是"起不来" —— 它会退回无宿主的 <c>Begin</c>（应用模态）。</item>
/// <item><b>消息框</b>：也不是"起不来" —— 它会退回 <c>NSAlert.RunModal()</c>（应用模态）。
/// 但那条路是<b>阻塞</b>的，与文件对话框"绝不 <c>RunModal</c>"的既有规则不同，
/// 理由见 <c>MessageBoxHandler</c> 的类型注释。</item>
/// </list>
/// </summary>
internal static class MacOwnerWindowResolver
{
    /// <summary>
    /// 解析宿主窗口；<b>解析不到返回 <c>null</c></b>（那是正常结果，不是错误 —— 见类型注释）。
    /// </summary>
    internal static NSWindow? Resolve(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is NSWindow window) return window;
        if (platformView is NSView view && view.Window is { } ownerWindow) return ownerWindow;

        var application = NSApplication.SharedApplication;
        return application?.KeyWindow ?? application?.MainWindow;
    }
}
