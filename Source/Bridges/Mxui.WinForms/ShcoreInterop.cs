using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// shcore 的显示器 DPI 互操作。
///
/// <para>
/// <b>为什么非要用它</b>：<see cref="System.Windows.Forms.Screen"/> 提供了显示器枚举与矩形，
/// 但<b>不提供任何 DPI 信息</b> —— 而 <see cref="Display"/> 的几何必须换算成逻辑像素，
/// 那就必须知道"这块屏的缩放是多少"。窗口侧可以问 <see cref="System.Windows.Forms.Control.DeviceDpi"/>，
/// 显示器侧没有窗口可问，只能走 <c>GetDpiForMonitor</c>。
/// </para>
///
/// <para>
/// 这是本桥第二处系统 API 子集（第一处是 <see cref="User32Interop"/>）——
/// 同样保持"只放最小必要声明"。
/// </para>
/// </summary>
internal static class ShcoreInterop
{
    /// <summary><c>MDT_EFFECTIVE_DPI</c> —— 有效 DPI（应用实际应该使用的那个，已考虑用户的自定义缩放）。</summary>
    const int MDT_EFFECTIVE_DPI = 0;

    /// <summary>
    /// 取某块显示器的有效 DPI；失败时返回 <paramref name="fallbackDpi"/>。
    ///
    /// <para>
    /// <b>失败不是理论情况</b>：<c>GetDpiForMonitor</c> 是 Windows 8.1 起才有的导出，
    /// 而且它在某些远程桌面 / 虚拟显示驱动下会返回失败。返回 0 会让"物理 ÷ 0"变成
    /// 无限大或 NaN，所以这里必须给调用方一个可用的兜底值 —— 而不是让它带着 0 往下走。
    /// </para>
    /// </summary>
    public static int GetDpi(nint hMonitor, int fallbackDpi = 96)
    {
        if (hMonitor == 0) return fallbackDpi;

        // HRESULT 语义：>= 0 表示成功（S_OK == 0，其它 S_ 前缀也是成功）。
        // 不能用 == 0 判，那会把 S_FALSE 当失败。
        if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out _) < 0) return fallbackDpi;
        return dpiX == 0 ? fallbackDpi : (int)dpiX;
    }

    [DllImport("shcore.dll", SetLastError = false)]
    static extern int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
