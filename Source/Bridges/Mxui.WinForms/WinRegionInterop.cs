using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// Win32 <c>SetWindowRgn</c> 的极简封装 —— 窗口形状（Region 档位）的最后一跳。
/// 轮廓的构建（并集、相对坐标投影）在 WindowHandler 里用 System.Drawing 完成，
/// 这里只负责把 GDI region 句柄挂到窗口上。
/// </summary>
///
/// <remarks>
/// <b>句柄生命周期（容易踩的坑）</b>：<see cref="SetWindowRgn"/> 一旦成功，
/// region 句柄归<b>系统</b>所有 —— 再 DeleteObject 它是未定义行为（窗口销毁时系统
/// 自己收）。所以调用方在失败分支才需要回收句柄（用 <see cref="DeleteObject"/>），
/// 成功分支绝不能碰。这与 DwmApiInterop 的"能力查询 + 设不进去返回 false"契约
/// 是同一精神：失败可预期、可回收、不抛异常。
/// </remarks>
internal static class WinRegionInterop
{
    internal static void BeginMove(nint window)
    {
        var position = GetMessagePos();
        ReleaseCapture();
        SendMessage(window, 0x00A1, (nint)2, (nint)unchecked((int)position)); // WM_NCLBUTTONDOWN / HTCAPTION
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetMessagePos();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    /// <summary>
    /// 把窗口裁剪成给定轮廓。轮廓坐标相对<b>窗口</b>原点（含非客户区），不是客户区
    /// 原点 —— 调用方负责换算边框偏移（无边框窗口两者重合）。
    /// <paramref name="hRgn"/> 传 0 表示撤下轮廓、恢复矩形。
    /// 返回 false 表示没设进去（句柄仍归调用方，需 DeleteObject）。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowRgn(nint hWnd, nint hRgn, bool redraw);

    /// <summary>失败分支回收 GDI region 句柄。成功分支禁用（句柄已归系统）。</summary>
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteObject(nint hObject);
}
