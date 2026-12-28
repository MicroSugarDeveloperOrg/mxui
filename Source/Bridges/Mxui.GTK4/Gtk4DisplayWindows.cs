using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4;

/// <summary>补充 GDK4 没有的 Windows 主屏与工作区信息；不改变窗口 DPI 模式。</summary>
internal static class Gtk4DisplayWindows
{
    internal sealed record Snapshot(bool IsPrimary, Rect WorkArea);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public uint Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    internal static Snapshot? FromBounds(Rect gtkBounds, double gtkScale)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var rect = new NativeRect
        {
            Left = (int)Math.Round(gtkBounds.X * gtkScale), Top = (int)Math.Round(gtkBounds.Y * gtkScale),
            Right = (int)Math.Round((gtkBounds.X + gtkBounds.Width) * gtkScale),
            Bottom = (int)Math.Round((gtkBounds.Y + gtkBounds.Height) * gtkScale)
        };
        var monitor = MonitorFromRect(ref rect, 0); // 不匹配时不冒充最近的屏幕。
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return null;
        // 与现有 GTK4 SystemAware DPI 换算一致；不在此引入 PerMonitor 窗口策略。
        var scale = Dpi.OsScale;
        return new Snapshot((info.Flags & 1) != 0, new Rect(info.Work.Left / scale, info.Work.Top / scale,
            (info.Work.Right - info.Work.Left) / scale, (info.Work.Bottom - info.Work.Top) / scale));
    }
}
