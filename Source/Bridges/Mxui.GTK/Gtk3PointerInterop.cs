using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 全局指针的原生互操作 —— 只做两件事：读"指针此刻在屏幕哪儿"与"此刻按着什么键"。
///
/// <para>
/// <b>为什么必须自己引 P/Invoke，而不是用 GtkSharp 的托管封装</b>：
/// 旧版 GtkSharp 3.24.24.95 所有 pointer-position 绑定的<b>第一个 <c>out</c> 槽位都被写坏</b>
/// （实测 <c>Gdk.Window.GetPointer</c> / <c>GetDevicePosition</c> / <c>AtPointer</c>
/// 三条路给出 <c>1601687071</c> / <c>-858141543</c> / <c>-573059056</c> 这种随机大整数，
/// 而 y 却正常）—— 指向生成代码里的 <c>Int32&amp;</c> marshalling 缺陷，换 API 绕不过去。
/// 另外 <c>Gdk.Device.GetPosition</c> 那条路更糟：它会让 GTK 内部状态损坏，
/// 紧接的第一次 <c>Gtk.Button.set_Label</c> 直接 <c>0xC0000005</c> 崩。
/// </para>
///
/// <para>
/// <b>自持 P/Invoke 为什么能绕开</b>：全程只传裸 <see cref="nint"/> + 两个 <c>out int</c>，
/// <b>从不还原托管 GObject</b>（GtkSharp 的薄弱环节正是"从裸指针还原托管对象"，
/// 见 GtkSharp issue #131：<c>Display.DefaultSeat</c> 返回 null 后 AccessViolation，
/// 崩点正在 <c>GLib.ObjectManager.CreateObject</c>）。
/// 而 <c>gdk_device_get_position</c> 的 <c>screen</c> 出参<b>可以传 NULL</b>，
/// 于是只剩两个 <c>gint*</c> → <c>out int</c>，是最不可能出 marshalling 问题的形状。
/// </para>
///
/// <para>
/// <b>为什么不用 DllImport 一个固定名</b>：GTK 原生库文件名因平台而异
/// （Windows <c>libgdk-3-0.dll</c> / Linux <c>libgdk-3.so.0</c> / macOS <c>libgdk-3.0.dylib</c>），
/// 本类按平台挑对应的 DllImport 声明 —— 只调用匹配当前平台的那一个，
/// 其余声明永远不会被 JIT 触发，也就不会在别的平台上尝试加载不存在的库。
/// 与 <see cref="Gtk3RegionInterop"/> 同一做法。
/// </para>
///
/// <para>
/// <b>本类不做任何降级判断</b>：拿不到就返回 <c>false</c>，由调用方
/// （<see cref="PointerMonitorProvider"/>）决定怎么向上报。
/// </para>
/// </summary>
internal static class Gtk3PointerInterop
{
    // —— GDK 按钮位（GdkModifierType 里与按钮相关的部分）——
    // ⚠️ X11 传统：BUTTON2 是<b>中键</b>、BUTTON3 是<b>右键</b> —— 与"1/2/3 = 左/中/右"的直觉相反。
    // 这与 PanelHandler.MapButton 的按钮号映射（1=左、2=中、3=右）是同一套约定的两种表达。
    //
    // 修饰键那部分不在这里 —— 由 KeyboardProvider.ToModifiers(Gdk.ModifierType) 统一负责，
    // 本桥的键盘事件走的就是它，指针快照必须复用同一份映射，
    // 否则同一个物理键在两条路径上会报出不同的 ModifierKeys。
    public const int Button1Mask = 1 << 8;       // 左
    public const int Button2Mask = 1 << 9;       // 中
    public const int Button3Mask = 1 << 10;      // 右

    /// <summary>
    /// 屏幕坐标的<b>量级合理性上界</b>（±2²⁴ = ±16,777,216 像素）。
    /// </summary>
    /// <remarks>
    /// <b>为什么需要这道闸门 —— 实测出来的一个静默错数据缺陷</b>：
    /// GDK 的 win32 后端在桌面读不到光标时（锁屏 / 会话切换 / RDP 断开等），
    /// <c>GetCursorPos</c> 会失败，而 <c>gdk_device_get_position</c>
    /// <b>不是"不写出参"，而是写进一个垃圾值</b>。2026-09-21 在本机三次复现：
    /// <c>X=1796431520</c> / <c>X=-1805101376</c> / <c>X=343301456</c>，
    /// 而同时刻 Win32 的 <c>GetCursorPos</c> 明确返回失败。
    /// 注意 <c>y</c> 反而看着正常（307 / 599 / 406）—— 只看一个轴发现不了。
    /// <para>
    /// <b>这正是本接口最不能接受的一类失败</b>：静默污染所有依赖屏幕坐标的逻辑，
    /// 比崩溃更难排查。所以宁可判为"读不到"（返回 <c>false</c>），也不放它过去。
    /// </para>
    /// <para>
    /// <b>为什么不按"屏幕实际范围"判</b>：那需要再引 <c>gdk_display_get_n_monitors</c> /
    /// <c>gdk_monitor_get_geometry</c> 一组声明，而且监视器几何本身在同样的降级状态下
    /// 也不可信。这里只要拦住"绝不可能是真实坐标"的量级即可 ——
    /// 真实虚拟桌面即使堆上百台 8K 显示器也远达不到 1600 万像素。
    /// </para>
    /// <para>
    /// <b>已试过并否决的方案</b>：把出参预置成 <c>int.MinValue</c> 当哨兵，
    /// 靠"原生没写 ⇒ 哨兵还在"来判断。已用 <c>GetCursorPos</c> 验证该机制<b>本身可行</b>
    /// （原生失败时预置值确实存活），但<b>对 GDK 无效</b> ——
    /// GDK 是主动写垃圾，哨兵必然被冲掉。所以改用这道量级闸门。
    /// </para>
    /// </remarks>
    const int ImplausibleCoordinate = 1 << 24;

    static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    static bool IsMacOS => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

    // —— 会话后端判断 ——
    //
    // Wayland 下 GDK 给不出"窗口外的指针位置"（协议刻意不给），
    // 所以本桥在 Wayland 会话必须如实报降级，而不是给出陈旧坐标。
    //
    // 判断逻辑刻意照抄 GDK 自己的后端选择顺序（GDK_BACKEND 优先，
    // 否则有 WAYLAND_DISPLAY 就用 Wayland，否则回落到 X11/Win32/Quartz）。
    // 只看环境变量 ⇒ 不依赖 GTK 是否已初始化；后端在一次会话内不会变，故只算一次。
    static readonly bool IsWayland = DetectWayland();

    static bool DetectWayland()
    {
        var forced = Environment.GetEnvironmentVariable("GDK_BACKEND");
        if (!string.IsNullOrEmpty(forced))
            return forced.IndexOf("wayland", StringComparison.OrdinalIgnoreCase) >= 0;

        return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
    }

    enum ProbeResult
    {
        /// <summary>库在，能调。</summary>
        Ok,

        /// <summary>库还加载不了 —— <b>这多半是"还没到时候"，不是"平台不行"</b>。</summary>
        NotLoadedYet,

        /// <summary>库在但形状不对（缺导出 / 架构不符）—— 这是稳定的否定。</summary>
        Unusable,
    }

    // 探测结果缓存：0 未判定 / 1 可用 / -1 不可用（稳定否定）。
    static int _available;

    /// <summary>
    /// 本平台<b>此刻</b>能不能读到全局指针。两个条件都要满足：
    /// <list type="number">
    /// <item>不是 Wayland 会话（见 <see cref="IsWayland"/> 的说明）；</item>
    /// <item><b>整条读数链现在走得通</b>（<c>display</c> → <c>seat</c> → <c>pointer</c> 都不是 NULL）。</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// <b>⚠️ 这里有一个实测出来的陷阱，别想当然</b>：<c>Gtk.Application.Init()</c> <b>之前</b>
    /// 调 <c>gdk_display_get_default()</c> 抛的是 <see cref="DllNotFoundException"/>，
    /// <b>不是</b>返回 NULL（2026-09-21 在 GTK 3.24.24 Windows 上连跑两次确认，稳定复现）。
    /// 也就是说 <b>Init 之前 <c>libgdk-3-0.dll</c> 根本加载不了</b> ——
    /// 那是应用还没把原生运行时挂上，跟"本平台做不到"毫无关系。
    /// <para>
    /// 所以这里<b>只把"稳定的否定"缓存下来</b>：缺导出 / 架构不符才写 <c>-1</c>；
    /// 加载不了就返回 <c>false</c> 但<b>不缓存</b>，等下一次再判。
    /// 否则应用只要在 Init 之前读一次 <see cref="PointerMonitorMode"/>，
    /// 就会永久看到 <c>None</c> —— 那是个假话。
    /// </para>
    /// <para>
    /// <b>为什么探测要走完整条链，而不是只探"库能不能调"</b>：<c>gdk_display_get_default()</c>
    /// 在<b>没有 display 时返回 NULL 而不抛异常</b>（无头 Linux、或工具包还没打开显示时）。
    /// 只看"抛不抛"的话这种情形会被判成可用 —— 于是 <see cref="PointerMonitorMode"/> 报
    /// <c>Poll</c>，而 <see cref="TryGetPosition"/> 却永远返回 <c>false</c>。
    /// <b>那等于让 <c>Mode</c> 说假话</b>，而 <c>Mode</c> 存在的全部意义就是让平台如实说出
    /// "这一档此刻做不到"。所以探测必须问到"真能读到一个位置"为止。
    /// </para>
    /// <para>
    /// 由此得到一条<b>三平台一致的时序</b>：工具包起来之前报 <c>None</c>、起来之后报 <c>Poll</c>
    /// （Windows 上因为 <c>DllNotFoundException</c>、Linux 上因为 display 还是 NULL，
    /// 两条路都落到"不缓存"这一格）。消费方本来就不该把 <c>Mode</c> 当常量读。
    /// </para>
    /// <para>
    /// <b>代价</b>：Init 之前反复读会反复走一次失败的探测（异常路径不便宜）。
    /// 这是刻意接受的：正常应用在 <c>Run()</c> 之后才读能力，那时结果已缓存；
    /// 而"宁可多花一次探测也不能缓存一个假 None"是本接口的一贯立场。
    /// </para>
    /// </remarks>
    public static bool IsAvailable
    {
        get
        {
            if (IsWayland) return false;

            var cached = Volatile.Read(ref _available);
            if (cached != 0) return cached == 1;

            switch (Probe())
            {
                case ProbeResult.Ok:
                    Volatile.Write(ref _available, 1);
                    return true;

                case ProbeResult.Unusable:
                    Volatile.Write(ref _available, -1);
                    return false;

                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// 确认<b>此刻真能读到一个位置</b>（而不是仅仅"库能被调用"，理由见 <see cref="IsAvailable"/>）。
    /// </summary>
    static ProbeResult Probe()
    {
        try
        {
            // 链走不通 ⇒ 还没到时候（display 尚未打开 / 会话还没有指针设备），不是"平台不行"。
            return TryGetPositionCore(out _, out _) ? ProbeResult.Ok : ProbeResult.NotLoadedYet;
        }
        catch (DllNotFoundException) { return ProbeResult.NotLoadedYet; }
        catch (EntryPointNotFoundException) { return ProbeResult.Unusable; }
        catch (BadImageFormatException) { return ProbeResult.Unusable; }
    }

    /// <summary>
    /// 读指针此刻的<b>屏幕坐标</b>（左上原点，像素）。拿不到返回 <c>false</c>，
    /// 出参保持 0 —— <b>绝不用 (0,0) 冒充一次成功</b>。
    ///
    /// <para>
    /// "拿不到"有两种：链走不通（无 display / 无指针设备），以及
    /// <b>GDK 悄悄写出一个垃圾值</b>（桌面读不到光标时，见 <see cref="ImplausibleCoordinate"/>）。
    /// 后者会给出一个看似成功的错坐标，所以必须靠量级闸门拦下来。
    /// </para>
    /// </summary>
    public static bool TryGetPosition(out int x, out int y)
    {
        try
        {
            return TryGetPositionCore(out x, out y);
        }
        catch (DllNotFoundException) { x = 0; y = 0; return false; }
        catch (EntryPointNotFoundException) { x = 0; y = 0; return false; }
        catch (BadImageFormatException) { x = 0; y = 0; return false; }
    }

    /// <summary>
    /// 裸的读数链，<b>不吞异常</b> —— 让 <see cref="Probe"/> 能区分"库根本不在"与"库在但读不到"。
    /// 出参语义与 <see cref="TryGetPosition"/> 一致。
    /// </summary>
    static bool TryGetPositionCore(out int x, out int y)
    {
        x = 0;
        y = 0;

        if (!TryResolvePointerDevice(out var device)) return false;

        // screen 出参传 NULL（GDK 允许）—— 少一个出参就少一处可能被写坏的 marshalling。
        DeviceGetPosition(device, 0, out x, out y);

        // 桌面读不到光标时 GDK 会写出一个垃圾值（理由与实测数据见 ImplausibleCoordinate）。
        // 判为"读不到"，绝不放一个看似成功的错坐标过去。
        if (x <= -ImplausibleCoordinate || x >= ImplausibleCoordinate ||
            y <= -ImplausibleCoordinate || y >= ImplausibleCoordinate)
        {
            x = 0;
            y = 0;
            return false;
        }

        return true;
    }

    /// <summary>
    /// 把 <c>display → seat → pointer device</c> 这条链走通。走不通返回 <c>false</c>（出参为 0）。
    ///
    /// <para>
    /// 刻意抽成一处：位置与按键态读的是<b>同一个设备</b>，
    /// 两份各自展开这条链迟早会分叉（改一份忘一份）。
    /// </para>
    /// </summary>
    static bool TryResolvePointerDevice(out nint device)
    {
        device = 0;

        var display = DisplayGetDefault();
        if (display == 0) return false;

        var seat = DisplayGetDefaultSeat(display);
        if (seat == 0) return false;

        device = SeatGetPointer(seat);
        return device != 0;
    }

    /// <summary>
    /// 读此刻的修饰键 + 鼠标按钮位（<c>GdkModifierType</c> 原样返回，由调用方解释）。
    /// 拿不到返回 <c>false</c>。
    ///
    /// <para>
    /// 走 <c>gdk_device_get_state</c>，需要一个窗口参数 —— 传
    /// <c>gdk_get_default_root_window()</c>。axes 传 NULL（位置另有
    /// <see cref="TryGetPosition"/> 负责，不必重复读）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>返回的按键位在 Win32 后端上不是全局的。</b>
    /// GDK 的 win32 实现（<c>gdk_device_win32_query_state</c> → <c>get_current_mask()</c>）
    /// 用的是 <c>GetKeyboardState</c>，而那是<b>线程消息队列级</b>的状态 ——
    /// MSDN 原文：状态只在"线程从自己的队列里取走消息"时更新，
    /// 别的线程队列里发生的事本线程读不到。
    /// 后果：<b>只有点击落在 Mxui 自己窗口上时才读得到按键</b>，
    /// 点在桌面 / 任务栏 / 别的应用上恒为 0（不报错、不崩，只是恒空）。
    /// 位置那条路不受影响 —— win32 后端的位置走 <c>GetCursorPos</c>，本来就是全局的。
    /// X11 会话下两者都全局（走 <c>XQueryPointer</c>）。
    /// 受影响的是<b>整份 mask</b> —— 修饰键与三个鼠标按钮读的是同一个 <c>GetKeyboardState</c>。
    /// </para>
    ///
    /// <para>
    /// 处置：<b>暂缓</b>。本桥的定位是 Linux（Windows 的生产路径是 WinForms / WinUI，
    /// GTK3 在 Windows 上只用于开发期验证），因此<b>不</b>为 Win32 加平台分支。
    /// </para>
    /// </summary>
    public static bool TryGetState(out int mask)
    {
        try
        {
            mask = 0;

            if (!TryResolvePointerDevice(out var device)) return false;

            var root = GetDefaultRootWindow();
            if (root == 0) return false;

            DeviceGetState(device, root, 0, out mask);
            return true;
        }
        catch (DllNotFoundException) { mask = 0; return false; }
        catch (EntryPointNotFoundException) { mask = 0; return false; }
        catch (BadImageFormatException) { mask = 0; return false; }
    }

    /// <summary>
    /// 读某个 GDK 窗口的<b>客户区原点</b>在屏幕上的位置（应用像素，左上原点）。
    /// 拿不到返回 <c>false</c>（出参为 0）。
    ///
    /// <para>
    /// 走 <c>gdk_window_get_origin</c>。GDK 文档<b>明确区分</b>了它与
    /// <c>gdk_window_get_frame_extents</c>：后者是"窗口外框（含 WM 标题栏与边框）的包围盒"，
    /// 而本函数给的是<b>窗口自身</b>的位置 —— 正是 Core 要的客户区原点。
    /// 这也与 GTK 自己的 <c>gtk_window_get_position()</c> 不同（那个报的是外框位置），
    /// 与 <see cref="IScreenCoordinateMapper"/> 注释里"不要拿窗口外框原点做近似"那条要求一致。
    /// </para>
    ///
    /// <para>
    /// <b>"与 <see cref="TryGetPosition"/> 同空间"是本函数能成立的全部理由</b>：
    /// 两者都出自 GDK，都经过同一套归一 —— gtk-3-24 源码里
    /// <c>gdk_win32_window_get_root_coords</c> 的
    /// <c>*root_x = (tx + _gdk_offset_x) / impl-&gt;window_scale</c>
    /// 与 <c>gdkdevice-win32.c</c> 的
    /// <c>*root_x = (point.x + _gdk_offset_x) / impl-&gt;window_scale</c>
    /// 是同一个形状（同样的 <c>_gdk_offset</c>、同样的 <c>window_scale</c> 除法）。
    /// 所以<b>相减是合法的</b>，不需要任何单位换算，也不需要关心 GDK 用的是
    /// 应用像素还是物理像素 —— 接口注释里"桥天然知道两边同空间"那条约定，
    /// 在这里就是这一句。
    /// </para>
    ///
    /// <para>
    /// <b>证据分级（本仓库惯例）</b>：上面那段是 <b>[源码]</b> 级 ——
    /// win32 两份实现的归一公式逐字取自 gtk-3-24。X11 侧是 <b>[文档]</b> 级：
    /// GDK 把这两个函数都定义为返回"root window coordinates"，
    /// 且本桥另一处已实测过 GDK 的 root 坐标与应用像素同口径
    /// （见 <see cref="Gtk3MoveInterop"/> 里"<c>Gtk.Window.GetPosition()</c> 实测与应用像素同口径"），
    /// 但<b>未</b>逐行核过 <c>gdk/x11/gdkwindow-x11.c</c>。
    /// 本桥的主战场正是 X11，所以这条实机验收时应优先确认（跑 <c>Sample.GTK</c> →
    /// <c>SystemInfoWindow</c> 的"视图本地坐标"读数）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不直接用 GtkSharp 的 <c>Gdk.Window.GetOrigin</c></b>：与本文件开头记录的
    /// 那条绑定缺陷<b>同形状</b>（两个 <c>out int</c>），先例已有实测失败，不重复踩。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>调用方必须自己先确认窗口已 realize</b>：GDK 在窗口已销毁时
    /// <b>写出 (0,0) 而不是报错</b>（<c>gdk_window_get_root_coords</c> 的
    /// <c>GDK_WINDOW_DESTROYED</c> 分支就是 <c>*root_x = 0; *root_y = 0;</c>），
    /// 单看返回值分不出"原点真的是 (0,0)"与"窗口没了" ——
    /// 前者在"窗口贴着屏幕左上角"时完全合法。这条与
    /// <see cref="ImplausibleCoordinate"/> 那道闸门是同一类问题的两种表现。
    /// </para>
    /// </summary>
    public static bool TryGetWindowOrigin(nint gdkWindow, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (gdkWindow == 0) return false;

        try
        {
            WindowGetOrigin(gdkWindow, out x, out y);
            return true;
        }
        catch (DllNotFoundException) { x = 0; y = 0; return false; }
        catch (EntryPointNotFoundException) { x = 0; y = 0; return false; }
        catch (BadImageFormatException) { x = 0; y = 0; return false; }
    }

    // —— 原生声明 ——
    // 每个函数三份，只调用匹配当前平台的那一份（理由见类注释）。
    // ExactSpelling 必须开：Windows 上不带扩展名的名字会被运行时自动补 ".dll"，
    // 而这里名字本身就带扩展名。

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_display_get_default", ExactSpelling = true)]
    static extern nint DisplayGetDefault_Win();
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_display_get_default", ExactSpelling = true)]
    static extern nint DisplayGetDefault_Linux();
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_display_get_default", ExactSpelling = true)]
    static extern nint DisplayGetDefault_Mac();

    static nint DisplayGetDefault()
        => IsWindows ? DisplayGetDefault_Win()
         : IsMacOS ? DisplayGetDefault_Mac()
         : DisplayGetDefault_Linux();

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_display_get_default_seat", ExactSpelling = true)]
    static extern nint DisplayGetDefaultSeat_Win(nint display);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_display_get_default_seat", ExactSpelling = true)]
    static extern nint DisplayGetDefaultSeat_Linux(nint display);
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_display_get_default_seat", ExactSpelling = true)]
    static extern nint DisplayGetDefaultSeat_Mac(nint display);

    static nint DisplayGetDefaultSeat(nint display)
        => IsWindows ? DisplayGetDefaultSeat_Win(display)
         : IsMacOS ? DisplayGetDefaultSeat_Mac(display)
         : DisplayGetDefaultSeat_Linux(display);

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_seat_get_pointer", ExactSpelling = true)]
    static extern nint SeatGetPointer_Win(nint seat);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_seat_get_pointer", ExactSpelling = true)]
    static extern nint SeatGetPointer_Linux(nint seat);
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_seat_get_pointer", ExactSpelling = true)]
    static extern nint SeatGetPointer_Mac(nint seat);

    static nint SeatGetPointer(nint seat)
        => IsWindows ? SeatGetPointer_Win(seat)
         : IsMacOS ? SeatGetPointer_Mac(seat)
         : SeatGetPointer_Linux(seat);

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_device_get_position", ExactSpelling = true)]
    static extern void DeviceGetPosition_Win(nint device, nint screen, out int x, out int y);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_device_get_position", ExactSpelling = true)]
    static extern void DeviceGetPosition_Linux(nint device, nint screen, out int x, out int y);
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_device_get_position", ExactSpelling = true)]
    static extern void DeviceGetPosition_Mac(nint device, nint screen, out int x, out int y);

    static void DeviceGetPosition(nint device, nint screen, out int x, out int y)
    {
        if (IsWindows) DeviceGetPosition_Win(device, screen, out x, out y);
        else if (IsMacOS) DeviceGetPosition_Mac(device, screen, out x, out y);
        else DeviceGetPosition_Linux(device, screen, out x, out y);
    }

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_get_default_root_window", ExactSpelling = true)]
    static extern nint GetDefaultRootWindow_Win();
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_get_default_root_window", ExactSpelling = true)]
    static extern nint GetDefaultRootWindow_Linux();
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_get_default_root_window", ExactSpelling = true)]
    static extern nint GetDefaultRootWindow_Mac();

    static nint GetDefaultRootWindow()
        => IsWindows ? GetDefaultRootWindow_Win()
         : IsMacOS ? GetDefaultRootWindow_Mac()
         : GetDefaultRootWindow_Linux();

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_device_get_state", ExactSpelling = true)]
    static extern void DeviceGetState_Win(nint device, nint window, nint axes, out int mask);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_device_get_state", ExactSpelling = true)]
    static extern void DeviceGetState_Linux(nint device, nint window, nint axes, out int mask);
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_device_get_state", ExactSpelling = true)]
    static extern void DeviceGetState_Mac(nint device, nint window, nint axes, out int mask);

    static void DeviceGetState(nint device, nint window, nint axes, out int mask)
    {
        if (IsWindows) DeviceGetState_Win(device, window, axes, out mask);
        else if (IsMacOS) DeviceGetState_Mac(device, window, axes, out mask);
        else DeviceGetState_Linux(device, window, axes, out mask);
    }

    // gdk_window_get_origin(GdkWindow*, gint* x, gint* y) -> gint
    // 返回值按 GDK 文档"not meaningful, ignore"，所以声明成 void 也无妨；
    // 这里仍按原样声明成 int，免得日后有人以为漏了返回值判断。
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_window_get_origin", ExactSpelling = true)]
    static extern int WindowGetOrigin_Win(nint window, out int x, out int y);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_window_get_origin", ExactSpelling = true)]
    static extern int WindowGetOrigin_Linux(nint window, out int x, out int y);
    [DllImport("libgdk-3.0.dylib", EntryPoint = "gdk_window_get_origin", ExactSpelling = true)]
    static extern int WindowGetOrigin_Mac(nint window, out int x, out int y);

    static void WindowGetOrigin(nint window, out int x, out int y)
    {
        if (IsWindows) _ = WindowGetOrigin_Win(window, out x, out y);
        else if (IsMacOS) _ = WindowGetOrigin_Mac(window, out x, out y);
        else _ = WindowGetOrigin_Linux(window, out x, out y);
    }
}
