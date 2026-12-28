using System.Runtime.InteropServices;
using Gtk;

namespace MicroSugar.Mxui.GTK4;

/// <summary>Core DIP 与 GTK4 widget 单位之间的换算边界。</summary>
/// <remarks>
/// Windows SystemAware 下的实测值（144 DPI）：Core 请求 1200、GTK allocation 1200、
/// GDK surface scale 1、窗口物理宽度约 1200。GTK 没有把 1 DIP 换成 1.5 设备像素，
/// 因此 GTK widget 尺寸须乘以 Windows 系统缩放与 GDK surface 缩放的比值。
/// 非 Windows 暂沿用原来的 1:1 行为；跨屏 PerMonitorV2 留待单独实现。
/// </remarks>
internal static class Dpi
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    internal static double OsScale
        => OperatingSystem.IsWindows() ? GetDpiForSystem() / 96d : 1d;

    internal static double FactorOf(Widget widget)
    {
        if (!OperatingSystem.IsWindows()) return 1d;
        return OsScale / GtkScaleOf(widget);
    }

    // The native surface also covers DrawingAreas hosted in popovers; walking only to
    // Gtk.Window misses those surfaces. Widget.GetScaleFactor rounds fractional scales up.
    // Gdk.Surface.GetScale was introduced in GTK 4.12; older runtimes retain the integer fallback.
    internal static double GtkScaleOf(Widget widget)
    {
        var surface = widget.GetNative()?.GetSurface();
        var scale = surface is not null && Gtk.Functions.CheckVersion(4, 12, 0) is null
            ? surface.GetScale() : widget.GetScaleFactor();
        return double.IsFinite(scale) && scale > 0 ? scale : Math.Max(1, widget.GetScaleFactor());
    }

    internal static double ToGtk(double dip, Widget widget) => dip * FactorOf(widget);

    internal static int ToGtkSize(double dip, Widget widget, int minimum = 1)
    {
        var value = ToGtk(dip, widget);
        if (double.IsNaN(value) || value <= minimum) return minimum;
        return value >= int.MaxValue ? int.MaxValue : (int)Math.Ceiling(value);
    }

    internal static int ToGtkOffset(double dip, Widget widget)
    {
        var value = ToGtk(dip, widget);
        if (double.IsNaN(value)) return 0;
        return (int)Math.Clamp(Math.Round(value), int.MinValue, int.MaxValue);
    }

    internal static double ToDip(double gtkValue, Widget widget) => gtkValue / FactorOf(widget);
}
