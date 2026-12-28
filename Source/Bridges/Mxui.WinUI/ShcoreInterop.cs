using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// shcore 的显示器 DPI 互操作。
///
/// <para>
/// <b>为什么 WinUI 也需要回退到 Win32</b>：<c>Microsoft.UI.Windowing.DisplayArea</c>
/// 给了枚举、矩形、主屏标记与工作区，但<b>没有提供这块屏的 DPI</b> ——
/// 而 <see cref="Display"/> 的几何必须换算成逻辑像素，那就必须知道缩放。
/// 窗口侧可以问 <c>Window.Dpi</c>（<c>GetDpiForWindow</c>），显示器侧没有窗口可问。
/// </para>
///
/// <para>
/// 与 <see cref="User32Interop"/> 是同一件事的两个半边：那个补"窗口级"的缺失，
/// 这个补"显示器级"的缺失。同样只放最小必要声明。
/// </para>
/// </summary>
internal static class ShcoreInterop
{
    /// <summary><c>MDT_EFFECTIVE_DPI</c> —— 应用实际应该使用的那个 DPI（已考虑用户自定义缩放）。</summary>
    const int MDT_EFFECTIVE_DPI = 0;

    /// <summary>
    /// 取某块显示器的有效 DPI；失败时返回 <paramref name="fallbackDpi"/>。
    ///
    /// <para>
    /// 失败不是理论情况（远程桌面 / 虚拟显示驱动上会失败），而返回 0 会让后续
    /// "物理 ÷ 0" 变成 inf/NaN —— 所以必须给一个可用的兜底值，绝不让 0 往下走。
    /// </para>
    /// </summary>
    public static int GetDpi(nint hMonitor, int fallbackDpi = 96)
    {
        if (hMonitor == 0) return fallbackDpi;

        // HRESULT：>= 0 是成功（S_OK == 0，S_FALSE 也是成功），不能用 == 0 判。
        if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out _) < 0) return fallbackDpi;
        return dpiX == 0 ? fallbackDpi : (int)dpiX;
    }

    [DllImport("shcore.dll", SetLastError = false)]
    static extern int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
