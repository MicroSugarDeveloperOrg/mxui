using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 窗口形状的原生互操作 —— 只为一件事：<c>gtk_widget_shape_combine_region</c>
/// （视觉形状）。输入形状那边 旧版 GtkSharp 曾封装 <c>Widget.InputShapeCombineRegion</c>，
/// 但<b>视觉</b>形状没有托管封装（绑定里只查得到 input 一个），只能自己引。
///
/// <para>
/// <b>为什么不用 DllImport 一个固定名</b>：GTK 原生库的文件名因平台而异
/// （Windows 是 libgtk-3-0.dll，Linux 是 libgtk-3.so.0，macOS 是 libgtk-3.0.dylib），
/// 它内部靠自己的 GLibrary 解析器跨平台定位。本类按平台挑选对应的
/// DllImport 声明 —— 只调用匹配当前平台的那一个，其余声明永远不会被 JIT 触发，
/// 也就不会在别的平台上尝试加载不存在的库。
/// </para>
///
/// <para>
/// <b>能力边界与 <see cref="WindowHandler.MapInputTransparent"/> 相同</b>：
/// 形状依赖 X11 Shape Extension，<b>Wayland 下静默失效</b>（不报错、无效果）。
/// WindowHandler 通过 Gdk.Display.SupportsShapes 与 SupportsInputShapes 查询当前
/// 显示服务器的能力；不能仅凭平台名称假设支持。
/// </para>
/// </summary>
internal static class Gtk3RegionInterop
{
    // ExactSpelling 必须开：不带扩展名的名字在 Windows 上会被 .NET 运行时
    // 自动尝试补 ".dll"/".exe" 后缀（DefaultDllImportSearchPaths 行为），
    // 这里名字本身就带 .dll，不需要再猜。
    [DllImport("libgtk-3-0.dll", EntryPoint = "gtk_widget_shape_combine_region", ExactSpelling = true)]
    private static extern void ShapeCombineRegionWindows(nint widget, nint region);

    [DllImport("libgtk-3.so.0", EntryPoint = "gtk_widget_shape_combine_region", ExactSpelling = true)]
    private static extern void ShapeCombineRegionLinux(nint widget, nint region);

    [DllImport("libgtk-3.0.dylib", EntryPoint = "gtk_widget_shape_combine_region", ExactSpelling = true)]
    private static extern void ShapeCombineRegionMacOS(nint widget, nint region);

    /// <summary>
    /// 设置窗口的视觉形状。<paramref name="region"/> 传 0（null）表示撤下自定义形状、
    /// 恢复默认的矩形 —— 与 <c>InputShapeCombineRegion(null)</c> 的语义对齐。
    /// region 由调用方创建与释放（GDK 内部会拷贝，见 Cairo.Region 的 using 用法）。
    /// </summary>
    public static void ShapeCombineRegion(nint widget, nint region)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            ShapeCombineRegionWindows(widget, region);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            ShapeCombineRegionMacOS(widget, region);
        else
            ShapeCombineRegionLinux(widget, region);
    }
}
