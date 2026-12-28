using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// GDI region 互操作 —— WinUI 侧窗口形状（Region 档位）的几何引擎。
/// WinUI 项目不引 System.Drawing（那是 WinForms 桥的做法），这里用纯 GDI：
/// 每个基本形状建一个 region，<c>CombineRgn(RGN_OR)</c> 并成最终轮廓。
///
/// <para>
/// <b>句柄生命周期</b>：与 WinForms 侧 WinRegionInterop 的 remarks 同一条规则 ——
/// <see cref="SetWindowRgn"/> 成功后 region 句柄归系统，绝不能 DeleteObject；
/// 失败分支才回收。CombineRgn 的目标句柄会被原地改写，中间结果用完即删。
/// </para>
/// </summary>
internal static class GdiRegionInterop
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

    public const int RGN_OR = 2;            // CombineRgn 的并集模式
    public const int ALTERNATE = 1;         // CreatePolygonRgn 的 even-odd 填充

    /// <summary>与 Core 的 WindowShapePolygon 无关绕向：even-odd 规则下方向无意义。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;

        public POINT(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern nint CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern nint CreateEllipticRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern nint CreatePolygonRgn(POINT[] lppt, int cPoints, int fnPolyFillMode);

    /// <summary>dst = src1 ∪ src2（RGN_OR）。返回 0 = 失败，1 = 矩形，2 = 复杂区域。</summary>
    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern int CombineRgn(nint hrgnDst, nint hrgnSrc1, nint hrgnSrc2, int fnCombineMode);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowRgn(nint hWnd, nint hRgn, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteObject(nint hObject);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    /// <summary>把客户区坐标转屏幕坐标（传 (0,0) 即客户区原点的屏幕位置）。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ClientToScreen(nint hWnd, ref POINT lpPoint);
}
