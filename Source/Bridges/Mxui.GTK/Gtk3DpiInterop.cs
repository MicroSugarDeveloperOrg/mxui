using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// 进程 DPI 感知档位的原生互操作 —— 只做一件事：把进程声明为 per-monitor DPI 感知。
/// </summary>
/// <remarks>
/// <b>为什么框架必须自己动手</b>：GTK 的 win32 后端在初始化时（<c>gdk/win32/gdkdisplay-win32.c</c>
/// 的 <c>_gdk_win32_enable_hidpi</c>）给自己挑的默认档位是 <c>DPI_AWARENESS_CONTEXT_SYSTEM_AWARE</c>：
/// <code>
/// if (g_getenv ("GDK_WIN32_PER_MONITOR_HIDPI") != NULL)
///     hidpi_mode_ctx = DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2;
/// else
///     hidpi_mode_ctx = DPI_AWARENESS_CONTEXT_SYSTEM_AWARE;   /* ← 默认 */
/// </code>
/// <b>SystemAware 的表现</b>：只按<b>主屏</b> DPI 渲染，窗口被拖到别的缩放比例的屏上时由 Windows
/// 把整幅位图拉伸过去 —— 不重排、不只糊：窗口自己的 <c>GetDpiForWindow</c> 会一直停在主屏的 DPI。
/// 实测（144dpi 主屏 → 216dpi 副屏）窗口从 1022x956 被拉到 1542x1394，而 <c>GetDpiForWindow</c> 恒为 144。
/// <para>
/// <b>⚠️ <c>GDK_WIN32_PER_MONITOR_HIDPI</c> 那条路对 GTK3 无效，别照抄 GTK4 的写法</b>：
/// 它是 GTK 3.24.<b>3x</b> 之后才加的，而 旧版 GtkSharp 3.24.24.95 自带的运行时代码是 <b>3.24.24</b> ——
/// 查 DLL 可直接证伪（3.24.24 里只有 <c>GDK_WIN32_DISABLE_HIDPI</c>）：
/// <code>
/// tr -d '\000' &lt; libgdk-3-0.dll | grep -o 'GDK_WIN32_[A-Z_]*' | sort -u
/// </code>
/// 所以 GTK3 只能走 Win32 API。GTK4 桥那边（运行时 4.24）反而是环境变量更合适，
/// 见 <c>Mxui.GTK4.ApplicationLifeCycle</c>。
/// </para>
/// <para>
/// <b>同源的时序铁律</b>：本方法必须在 <c>Gtk.Application.Init()</c> <b>之前</b>调用 ——
/// Win32 规定进程内一旦创建窗口，DPI 感知模式即被锁定，此后任何设置调用都失败。
/// 这与 WinForms 桥的 <c>Application.SetHighDpiMode</c> 是同一个约束（见
/// <c>Mxui.WinForms.ApplicationLifeCycle.OnStarting</c> 的长注释）。
/// </para>
/// </remarks>
internal static class Gtk3DpiInterop
{
    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 是"伪句柄" -4（Win10 1703+）。
    // 它是 DPI_AWARENESS_CONTEXT 类型的值、不是真实内存句柄，不能解引用，也不能拿它跟别的
    // 上下文做 == 比较 —— 判"当前是否已是该档位"必须用 AreDpiAwarenessContextsEqual()。
    static readonly IntPtr PerMonitorAwareV2 = new IntPtr(-4);

    // PROCESS_PER_MONITOR_DPI_AWARE = 2（Win8.1 的 shcore 档位，即 PMv1）
    const int ProcessPerMonitorDpiAware = 2;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetProcessDpiAwarenessContext(IntPtr dpiAwarenessContext);

    [DllImport("shcore.dll", SetLastError = true)]
    static extern int SetProcessDpiAwareness(int dpiAwareness);

    /// <summary>
    /// 尽力把进程声明为 per-monitor DPI 感知。
    /// </summary>
    /// <remarks>
    /// 失败是预期内的结果之一：应用清单 / 兼容性设置优先于任何 API 调用，
    /// 进程已被更早的时机锁定时这里会拿到 <c>ERROR_ACCESS_DENIED</c>。
    /// 那种情况下 GTK 自己也会做同样的回读判断（拿不到就按线程上下文的既定档位办事），
    /// 所以这里<b>静默返回、不抛也不要报错</b> —— 与框架"能力不具备就静默降级"的一贯姿态一致。
    /// </remarks>
    public static void TryEnablePerMonitorAwareness()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;

        try
        {
            if (SetProcessDpiAwarenessContext(PerMonitorAwareV2)) return;
        }
        catch (EntryPointNotFoundException) { /* Win10 1703 以下没有这个导出 */ }
        catch (DllNotFoundException) { /* 理论上不会：user32 必在 */ }

        try
        {
            // PMv1（Win8.1）：同样能让窗口跟随所在屏的 DPI，只是少了非客户区的额外缩放
            // 与 WM_DPICHANGED 的建议矩形 —— 够用。
            if (SetProcessDpiAwareness(ProcessPerMonitorDpiAware) == 0) return;   // S_OK
        }
        catch (EntryPointNotFoundException) { }
        catch (DllNotFoundException) { }

        // 两条路都不通（Win8.1 以前）就什么都不做：此时 GTK 默认的 SYSTEM_AWARE 就是该系统上
        // 能拿到的最好结果，硬撑没有意义。
    }
}
