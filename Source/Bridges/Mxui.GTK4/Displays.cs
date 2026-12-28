using System.Globalization;

namespace MicroSugar.Mxui.GTK4;

/// <summary>GTK4 显示器快照与 DIP 换算；不缓存配置、不启动原生监听。</summary>
internal static class Displays
{
    internal static Gdk.Monitor? GetMonitor(Gio.ListModel model, uint index)
    {
        var pointer = model.GetItem(index);
        // g_list_model_get_item 返回一个 owned reference，由此 wrapper 释放。
        return pointer == IntPtr.Zero ? null : Gdk.Monitor.NewFromPointer(pointer, ownsHandle: true);
    }

    internal static IReadOnlyList<Display> All()
    {
        var display = Gdk.Display.GetDefault();
        if (display is null) return Array.Empty<Display>();
        var model = display.GetMonitors();
        var result = new List<Display>();
        for (uint index = 0; index < model.GetNItems(); index++)
        {
            using var monitor = GetMonitor(model, index);
            if (monitor is not null && monitor.IsValid()) result.Add(FromMonitor(monitor));
        }
        return result;
    }

    internal static Display? FromPoint(double x, double y)
        => FindAtPoint(All(), x, y);

    internal static Display? FindAtPoint(IReadOnlyList<Display> displays, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) return null;
        foreach (var display in displays)
        {
            var b = display.Bounds;
            if (x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height) return display;
        }
        return null;
    }

    internal static Display? CurrentFor(Gtk.Widget? widget)
    {
        var display = Gdk.Display.GetDefault();
        if (display is null) return null;
        var surface = widget?.GetNative()?.GetSurface();
        if (surface is not null)
        {
            using var monitor = display.GetMonitorAtSurface(surface);
            if (monitor is not null) return FromMonitor(monitor);
        }
        var all = All();
        return all.FirstOrDefault(d => d.IsPrimary) ?? all.FirstOrDefault();
    }

    internal static string? CurrentIdentity(Gtk.Widget? widget)
    {
        var surface = widget?.GetNative()?.GetSurface();
        var display = Gdk.Display.GetDefault();
        if (surface is null || display is null) return null;
        using var monitor = display.GetMonitorAtSurface(surface);
        return monitor?.Handle.DangerousGetHandle().ToInt64().ToString("x", CultureInfo.InvariantCulture);
    }

    internal static Display FromMonitor(Gdk.Monitor monitor)
    {
        var geometry = monitor.Geometry;
        var scale = Gtk.Functions.CheckVersion(4, 14, 0) is null
            ? monitor.GetScale() : monitor.GetScaleFactor();
        if (!double.IsFinite(scale) || scale <= 0) scale = 1;
        var gtkBounds = new Rect(geometry.X, geometry.Y, geometry.Width, geometry.Height);
        var osScale = OperatingSystem.IsWindows() ? Dpi.OsScale : scale;
        var bounds = ProjectBounds(gtkBounds, scale, osScale);
        var native = OperatingSystem.IsWindows() ? Gtk4DisplayWindows.FromBounds(gtkBounds, scale) : null;
        var connector = monitor.GetConnector();
        // connector 优先；无 connector 时使用原生对象身份，避免热插拔后序号变化。
        var id = !string.IsNullOrWhiteSpace(connector) ? connector
            : "gdk:" + monitor.Handle.DangerousGetHandle().ToInt64().ToString("x", CultureInfo.InvariantCulture);
        var name = string.Join(" ", new[] { monitor.GetManufacturer(), monitor.GetModel() }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var refresh = monitor.GetRefreshRate();
        // GTK4 无跨后端 primary/workarea API；Windows 可补查询，其余如实 false/null。
        return new Display(id, native?.IsPrimary ?? false, bounds, native?.WorkArea,
            (float)osScale, name.Length == 0 ? null : name, refresh > 0 ? refresh / 1000d : null);
    }

    internal static Rect ProjectBounds(Rect gtkBounds, double gtkScale, double osScale)
    {
        if (!double.IsFinite(gtkScale) || gtkScale <= 0) gtkScale = 1;
        if (!double.IsFinite(osScale) || osScale <= 0) osScale = gtkScale;
        var factor = gtkScale / osScale;
        return new Rect(gtkBounds.X * factor, gtkBounds.Y * factor, gtkBounds.Width * factor, gtkBounds.Height * factor);
    }
}
