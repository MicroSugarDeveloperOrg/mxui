using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// User32 的窗口样式互操作。这里只放"改窗口扩展样式"这一类最小必要声明，
/// 不做成通用 Win32 封装 —— 每多一个声明就多一处需要实测的边界。
/// </summary>
///
/// <remarks>
/// <b>为什么必须自己写 <c>Get/SetWindowLongPtr</c> 而不能直接用现成封装</b>：
/// 本框架要改的是 <c>WS_EX_TRANSPARENT</c>（输入命中），它与
/// <see cref="DwmApiInterop"/> 管的 <c>DWMWA_*</c>（视觉材质）
/// 是两套完全不同的机制，混在一个类里会让人误以为"改样式就能改材质"。
/// </remarks>
internal static class User32Interop
{
    /// <summary>窗口扩展样式的索引（<c>GetWindowLongPtr</c> / <c>SetWindowLongPtr</c> 用）。</summary>
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;

    /// <summary>
    /// 让窗口在命中测试中被跳过 —— 鼠标键盘事件落到它下方的窗口上（点击穿透）。
    ///
    /// <para>
    /// 注意它与 <c>WS_EX_LAYERED</c>（<c>Form.AllowTransparency</c> 打开的那个）
    /// <b>毫无关系</b>：后者要求窗口必须有一个 alpha 来源（<c>LWA_ALPHA</c> 或色键），
    /// 否则会出现"分层但无 alpha 源 → 整窗包括内容全部透明"那个事故。
    /// <c>WS_EX_TRANSPARENT</c> 不需要任何 alpha 来源，只影响命中测试，
    /// 因此是安全的（实测：加上它后窗口外观完全不变，只是点不到）。
    /// </para>
    /// </summary>
    public const int WS_EX_TRANSPARENT = 0x00000020;

    /// <summary>缩放边框 —— 窗口四边/四角的拖拽缩放手柄。</summary>
    public const int WS_THICKFRAME = 0x00040000;

    /// <summary>
    /// 分层窗口 —— 色键 / 统一 alpha 这两类"窗口级透明"的宿主样式位。
    ///
    /// <para>
    /// ⚠️ 加上这个样式位只是"开了分层"，<b>必须同时给出 alpha 来源</b>
    ///（<see cref="LWA_COLOR_KEY"/> 或 <c>LWA_ALPHA</c>），否则就是
    /// "分层但没有 alpha 源 → 整窗包括内容全部透明"那个事故
    /// （<see cref="WindowExtensions.SetTransparencyKey"/> 的文档里有完整因果）。
    /// </para>
    /// </summary>
    public const int WS_EX_LAYERED = 0x00080000;

    /// <summary>分层窗口属性：把 <c>crKey</c> 指定颜色的像素抠成透明（并且点击穿透）。</summary>
    public const uint LWA_COLOR_KEY = 0x00000001;

    /// <summary>分层窗口属性：<c>bAlpha</c> 为整窗统一 alpha（与色键可并存）。</summary>
    public const uint LWA_ALPHA = 0x00000002;

    /// <summary>系统菜单（左上角图标 + Alt+Space）。</summary>
    public const int WS_SYSMENU = 0x00080000;

    /// <summary>标题栏上的最大化按钮。</summary>
    public const int WS_MAXIMIZEBOX = 0x00010000;

    /// <summary>标题栏上的最小化按钮。</summary>
    public const int WS_MINIMIZEBOX = 0x00020000;

    const int SWP_NOSIZE = 0x0001;
    const int SWP_NOMOVE = 0x0002;
    const int SWP_NOZORDER = 0x0004;
    const int SWP_NOACTIVATE = 0x0010;
    const int SWP_FRAMECHANGED = 0x0020;
    const int HWND_TOPMOST = -1;
    const int HWND_NOTOPMOST = -2;

    internal static void SetTopMostWithoutActivation(nint hWnd, bool topMost) =>
        SetWindowPos(hWnd, topMost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>
    /// 读取窗口扩展样式。失败返回 0，需用 <see cref="Marshal.GetLastWin32Error"/> 判因。
    /// </summary>
    public static nint GetWindowLongPtr(nint hWnd, int nIndex)
    {
        // 32 位进程里没有 SetWindowLongPtr 这个导出（只有 SetWindowLong），
        // 所以按指针宽度分流 —— 这是这段互操作唯一需要分支的地方。
        return nint.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex)
            : GetWindowLong32(hWnd, nIndex);
    }

    /// <summary>
    /// 写入窗口扩展样式，返回改之前的值。失败返回 0 且设置 last error。
    /// </summary>
    public static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
    {
        return nint.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
            : SetWindowLong32(hWnd, nIndex, dwNewLong);
    }

    /// <summary>
    /// 改完扩展样式后必须调一次：样式位改了但窗口缓存的框架区域没刷新时，
    /// 命中测试仍会按旧样式走（表现为"设了穿透却还能点到"）。
    /// </summary>
    public static void RefreshFrame(nint hWnd) =>
        SetWindowPos(hWnd, 0, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

    internal static void ResizeFrame(nint hWnd, System.Drawing.Rectangle bounds) =>
        SetWindowPos(hWnd, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

    /// <summary>点不在任何显示器矩形内时返回距离最近的那一块。</summary>
    const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    /// <summary>
    /// 点落在哪块显示器上，返回 <c>HMONITOR</c>。
    ///
    /// <para>
    /// 用途只有一个：把 <see cref="System.Windows.Forms.Screen"/> 换成一个能问 DPI 的句柄
    /// （<see cref="ShcoreInterop.GetDpi"/>）—— <c>Display</c> 本身不暴露 DPI，
    /// 而显示器几何换算成逻辑像素时必须要它。
    /// </para>
    ///
    /// <para>
    /// <b>坐标必须是物理像素</b>（与 <c>Display.Bounds</c> 同口径）。
    /// 传入逻辑坐标会落到错误的显示器上 —— 在混合 DPI 的多屏环境里这不会报错，
    /// 只会安静地量错一块屏。
    /// </para>
    ///
    /// <para>
    /// <b>句柄不要缓存</b>：它只在显示器存在期间有效，拔插后会失效（并且可能被系统复用给新显示器）。
    /// 每次都现查。
    /// </para>
    /// </summary>
    public static nint MonitorFromPoint(int physicalX, int physicalY) =>
        MonitorFromPointInternal(new POINT(physicalX, physicalY), MONITOR_DEFAULTTONEAREST);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public POINT(int x, int y) { X = x; Y = y; }
        public int X;
        public int Y;
    }

    // ⚠️ EntryPoint 不能省：托管名与导出名不一致时（这里为了避开与公开包装重名而加了
    // Internal 后缀），DllImport 默认拿**托管名**去找导出 —— 找不到会在运行时抛
    // EntryPointNotFoundException（编译期完全看不出来）。这个坑本轮实测踩到过一次。
    [DllImport("user32.dll", EntryPoint = "MonitorFromPoint")]
    static extern nint MonitorFromPointInternal(POINT pt, uint dwFlags);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
    static extern nint GetWindowLong32(nint hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    static extern nint SetWindowLong32(nint hWnd, int nIndex, nint dwNewLong);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, int uFlags);

    /// <summary>
    /// 给分层窗口写"alpha 来源"。色键走 <see cref="LWA_COLOR_KEY"/>（crKey 是
    /// <c>0x00BBGGRR</c> 的 COLORREF —— 与 <c>System.Drawing.Color.ToArgb()</c>
    /// 的 <c>AARRGGBB</c> 字节序相反，换算别抄错）；alpha 走 <see cref="LWA_ALPHA"/>。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static extern bool SetLayeredWindowAttributes(nint hWnd, int crKey, byte bAlpha, uint dwFlags);

    /// <summary>
    /// 读某个虚拟键<b>此刻</b>的物理状态（<c>Key</c> 枚举的取值就是 Win32 虚拟键码，
    /// 可直接喂进来，见 <c>KeyMap</c> 的说明）。
    ///
    /// <para>
    /// <b>返回值语义</b>（Win32 原文）：最高位 <c>0x8000</c> = "此刻按着"；
    /// 最低位 <c>0x0001</c> = "自上次调用以来被按过" —— 后者是**一次性**的
    /// （读走就清），框架<b>只用最高位</b>，否则两次查询结果会互相影响。
    /// </para>
    ///
    /// <para>
    /// <b>这是八个平台里唯一真正的"OS 级"键盘态查询</b>：它不要求本进程有焦点、
    /// 也不要求该键的事件曾经到过本进程 —— 因为读的是系统输入队列的当前状态
    /// （<c>GetAsyncKeyState</c> 的 "Async" 就是这个意思）。
    /// Windows 上它同时覆盖所有会话内的按键；跨会话（UAC 提权提示、锁屏）读不到，
    /// 这是 Win32 的既定边界。
    /// </para>
    ///
    /// <para>
    /// 不抛异常：喂一个非法虚拟键码只会返回 0（Win32 原文："If the function fails,
    /// the return value is zero"），所以调用方不需要 try/catch。
    /// </para>
    /// </summary>
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);
}
