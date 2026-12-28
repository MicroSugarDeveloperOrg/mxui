namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// User32 的窗口样式互操作 —— WinUI 这一侧只为了一件事：点击穿透。
/// </summary>
///
/// <remarks>
/// <b>为什么 WinUI 需要回退到 Win32</b>：WinUI 3 的窗口 API
/// （<c>AppWindow</c> / <c>AppWindowPresenter</c>）管的是"窗口长什么样、在哪一层"，
/// 但<b>没有</b>提供"这个窗口要不要接收输入"的开关 —— 表达能力止步于
/// <c>InputNonClientPointerSource</c>（那是给自绘标题栏用的，不是整窗穿透）。
/// 于是这里通过 <c>WindowNative.GetWindowHandle</c> 拿到底层 HWND，
/// 直接用扩展样式位 <c>WS_EX_TRANSPARENT</c>，与 WinForms 那条路完全同构。
///
/// <para>
/// 这是"平台没有托管 API 时用互操作补齐"，不是绕开框架 ——
/// 落点仍是唯一的原生真相源（HWND 的扩展样式），没有引入第二套语义。
/// </para>
/// </remarks>
internal static class User32Interop
{
    public const int GWL_EXSTYLE = -20;

    /// <summary>
    /// 让窗口在命中测试中被跳过，鼠标键盘落到下方的窗口。
    /// 只影响命中测试，不影响外观，也不需要任何 alpha 来源
    /// （区别于 <c>WS_EX_LAYERED</c>——后者缺 alpha 源会整窗全透）。
    /// </summary>
    public const int WS_EX_TRANSPARENT = 0x00000020;

    const int SWP_NOSIZE = 0x0001;
    const int SWP_NOMOVE = 0x0002;
    const int SWP_NOZORDER = 0x0004;
    const int SWP_NOACTIVATE = 0x0010;
    const int SWP_FRAMECHANGED = 0x0020;

    /// <summary>读取窗口扩展样式。</summary>
    public static nint GetWindowLongPtr(nint hWnd, int nIndex) =>
        nint.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong32(hWnd, nIndex);

    /// <summary>写入窗口扩展样式，返回改之前的值。</summary>
    public static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong) =>
        nint.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong32(hWnd, nIndex, dwNewLong);

    /// <summary>
    /// 改完扩展样式必须刷一次框架：否则窗口缓存的命中区域还是旧的，
    /// 表现为"设了穿透却依然能点到"。
    /// </summary>
    public static void RefreshFrame(nint hWnd) =>
        SetWindowPos(hWnd, 0, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

    /// <summary>
    /// 把屏幕坐标换算成窗口<b>客户区</b>坐标。<b>进出都是物理像素。</b>
    /// 拿不到返回 <c>false</c>（出参为 0）。
    ///
    /// <para>
    /// 走 <c>ScreenToClient</c> —— Win32 里"屏幕 → 客户区"的唯一正解，
    /// 也是 WinForms 桥 <c>Control.PointToClient</c> 底下调用的同一个函数。
    /// 两条 Windows 桥因此同源，不会各算各的。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不用 <c>AppWindow.Position</c> 减出来</b>：那是<b>窗口外框</b>原点
    /// （与 <c>IWindow.X/Y</c> 同口径），与客户区差一条标题栏加边框，
    /// 而且那个差值随主题、DPI、以及是否 <c>ExtendsContentIntoTitleBar</c> 而变 ——
    /// 正是 <see cref="IScreenCoordinateMapper"/> 注释里点名的那种"稳定偏一条标题栏"的错。
    /// 本函数直接给正确答案，不需要知道这些。
    /// </para>
    ///
    /// <para>
    /// <b>单位是物理像素</b>：与 <c>PointerMonitorProvider.Poll</c> 的
    /// <c>GetCursorPos</c> 同口径，所以<b>入参直接就是 <c>Poll()</c> 的读数</b>，
    /// 不需要预先换算。调用方负责把出参按 DPI 换回 DIP。
    /// </para>
    /// </summary>
    public static bool TryScreenToClient(nint hWnd, int screenX, int screenY, out int clientX, out int clientY)
    {
        clientX = 0;
        clientY = 0;
        if (hWnd == 0) return false;

        var pt = new POINT(screenX, screenY);
        if (!ScreenToClientInternal(hWnd, ref pt)) return false;

        clientX = pt.X;
        clientY = pt.Y;
        return true;
    }

    /// <summary>点不在任何显示器矩形内时返回距离最近的那一块。</summary>
    const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    /// <summary>
    /// 点落在哪块显示器上，返回 <c>HMONITOR</c> —— 用途只有一个：换一个能问 DPI 的句柄
    /// （<see cref="ShcoreInterop.GetDpi"/>，因为 <c>DisplayArea</c> 不暴露 DPI）。
    ///
    /// <para>
    /// 坐标必须是<b>物理像素</b>（<c>DisplayArea.OuterBounds</c> 就是那个口径）。
    /// </para>
    ///
    /// <para>
    /// <b>句柄不要缓存</b>：只在显示器存在期间有效，拔插后会失效并可能被复用。
    /// </para>
    /// </summary>
    public static nint MonitorFromPoint(int physicalX, int physicalY) =>
        MonitorFromPointInternal(new POINT(physicalX, physicalY), MONITOR_DEFAULTTONEAREST);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct POINT
    {
        public POINT(int x, int y) { X = x; Y = y; }
        public int X;
        public int Y;
    }

    // ⚠️ EntryPoint 不能省：托管名与导出名不一致时（这里为了避开同名公开包装而加了 Internal
    // 后缀），DllImport 默认拿**托管名**去找导出 —— 找不到会在运行时抛
    // EntryPointNotFoundException，编译期完全看不出来。WinForms 侧本轮实测踩到过一次。
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MonitorFromPoint")]
    static extern nint MonitorFromPointInternal(POINT pt, uint dwFlags);

    // ScreenToClient 的托管名与导出名一致，但这里仍显式写 EntryPoint ——
    // 与本文件既有做法一致，也免得日后有人改了托管名却忘了它是对外契约。
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "ScreenToClient", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool ScreenToClientInternal(nint hWnd, ref POINT pt);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
    static extern nint GetWindowLong32(nint hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    static extern nint SetWindowLong32(nint hWnd, int nIndex, nint dwNewLong);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool SetWindowPos(nint hWnd, int hWndInsertAfter, int x, int y, int cx, int cy, int uFlags);
}
