namespace MicroSugar.Mxui;

/// <summary>
/// 查询"<b>本窗口</b>所在的那块屏"的请求。
///
/// <para>
/// <b>这是显示相关能力里唯一跟窗口有关的一个</b>（"这台机器有几块屏"与"某个点在哪块屏上"
/// 都是操作系统级能力，走 <see cref="Display"/> 的静态面，不经过这条通道）。
/// 所以它仍然走 <see cref="IViewHandler.Invoke"/> 通道：各平台都有原生"按窗口找屏"的入口
/// （WinForms <c>Screen.FromControl</c> / WinUI <c>DisplayArea.GetFromWindowId</c> /
/// GTK <c>GetMonitorAtWindow</c> · <c>GetMonitorAtSurface</c> / macOS <c>NSWindow.Screen</c> /
/// iOS <c>UIWindow.Screen</c>），
/// 比"枚举全部再自己用矩形求交"准 —— 窗口跨屏时后者没有确定答案。
/// </para>
///
/// <para>
/// 写不出结果时按"平台没有这个概念"处理 —— Core 侧返回 <c>null</c>，不抛。
/// </para>
/// </summary>
public class CurrentDisplayRequest : RetrievePlatformValueRequest<Display?>
{
}
