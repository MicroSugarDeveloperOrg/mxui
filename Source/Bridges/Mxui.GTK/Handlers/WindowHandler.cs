using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Input;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GtkWindow = MicroSugar.Mxui.GTK.Native.Gtk.Window;

using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Window>>;

using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.GTK;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<Native.Gtk.Window>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter, IScreenCoordinateMapper, INativeWindowOverlayHost, INativeWindowOwner
{
    // 背景色 / 透明背景都通过 CSS 实现，由 Handler 持有当前 provider。
    // GTK3 的 _gtk_style_cascade_add_provider 只做"插入"不做"替换"（同优先级下后加入者优先，
    // 见 gtkstylecascade.c 的迭代顺序），所以每次映射都新挂一个会让 cascade 单调增长，
    // 且两个属性各挂一份时会互相覆盖。故重挂前先撤下旧的。
    Native.CssProvider? _backgroundProvider;
    Native.CssProvider? _fontDpiProvider;
    int _appliedFontDpi;

    // —— "窗口被移动"的原生补丁（仅 Windows，原因见 Gtk3MoveInterop 的长注释）——
    // GTK3 在 Windows 上不发 configure-event，所以"窗口挪到别的屏"这件事没有任何 GTK 事件可听。
    // 这里挂一个 Gdk.Window 过滤器：过滤器只负责"窗口在动"这个信号，
    // 坐标仍由 Gtk.Window.GetPosition() 现查（两件事分开，才不会被消息里的物理像素带偏单位）。
    Native.Gdk.WindowFilter? _moveFilter;
    bool _positionSyncScheduled;
    bool _hasPlatformPosition;
    bool _applyingPlatformPosition;

    // OnLoaded 只触发一次；GtkWidget:map 在隐藏后再显示时会重复触发
    // （Hide()/Show() 循环、托盘图标应用常见）——与 GTK4 侧的同名字段同一理由。
    bool _loadedRaised;
    PlatformPreferences.GtkWindowsCaptionTheme? _captionTheme;

    // 「平台就绪」同样只报一次（契约见 IPlatformInitialized）。
    bool _platformInitializedRaised;
    int _lastPlatformX, _lastPlatformY;

    uint _shownResizeSource;
    double? _shownResizeWidth, _shownResizeHeight;

    // GTK3 客户区回写完全靠 Window_SizeAllocated 路径，不再需要 ScrolledWindow / Adjustment 相关字段。
    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 GTK3 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 窗口是<b>顶层表面</b>：它的内容被窗口系统裁在窗口之内，八平台一致。
    /// <c>true</c> 是既成事实；<c>false</c>（让内容画到窗口之外）在本平台不可能。
    /// </para>
    ///
    /// <para>
    /// <b>声明本接口只为把结论写成有据可查的</b>：<c>ClipToBounds</c> 在窗口上不构成可配置项，
    /// 与 <see cref="PanelHandler"/> 在 WinForms / GTK3 上的"如实声明 + 如实降级"同一姿态。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：窗口内容被窗口系统裁在窗口之内，false 无任何表达路径。
    }

    /// <summary>
    /// <see cref="IScreenCoordinateMapper"/> 的 GTK3 落地：把 <c>Poll()</c> 报出的屏幕坐标
    /// 换算成本窗口客户区的本地坐标（左上原点、DIP）。
    ///
    /// <para>
    /// <b>一步减法，两次换算</b>：
    /// <list type="number">
    /// <item>减掉窗口客户区原点（<c>gdk_window_get_origin</c>，见
    /// <see cref="Gtk3PointerInterop.TryGetWindowOrigin"/>）—— 这一步替掉了"用
    /// <c>IWindow.X/Y</c> 当原点"的做法。那对不上：<c>IWindow.X/Y</c> 走的是
    /// <c>Gtk.Window.GetPosition()</c>，报的是<b>外框</b>位置，与客户区差一条 WM 标题栏。</item>
    /// <item>应用像素 → DIP，走本桥唯一的换算层 <see cref="Dpi.ToDip"/>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么第 ① 步不需要任何单位换算</b>：<c>gdk_window_get_origin</c> 与
    /// <see cref="Gtk3PointerInterop.TryGetPosition"/> 是 GDK 的同一套 root 坐标
    /// （win32 后端两份实现里的归一公式逐字相同，取证见那个方法的注释），
    /// 所以"屏幕坐标 − 窗口原点"是合法的。这正是接口注释里"桥天然知道两边同空间"
    /// 那条约定在 GTK 上的形态。
    /// </para>
    ///
    /// <para>
    /// <b>为什么第 ② 步必须在减法之后</b>：<see cref="Dpi.ToDip"/> 的因子是
    /// <c>osScale / gtkScale</c>（见 <see cref="Dpi"/> 的说明），它描述的是
    /// "应用像素 ↔ DIP"的比例。<b>两个同空间的量相减之后仍然在那个空间里</b>，
    /// 所以减法可以在换算之前做 —— 反过来先各算各的再减也一样，但没必要。
    /// </para>
    ///
    /// <para>
    /// <b>窗口还没 realize 时返回 <c>null</c></b>，而不是去用 <c>Gtk.Window.GetPosition()</c> 兜底：
    /// 那是另一个原点（外框），拿来凑数会稳定地偏掉一条标题栏，
    /// 比明确的"读不到"难查得多（<see cref="IScreenCoordinateMapper"/> 的立场）。
    /// 顺带避开 GDK 的另一个陷阱：窗口已销毁时 <c>gdk_window_get_origin</c>
    /// <b>写 (0,0) 而不报错</b>，光看返回值分不出"原点真是 (0,0)"与"窗口没了"。
    /// </para>
    ///
    /// <para>
    /// <b>会话限制继承本桥的既有事实</b>：Wayland 下 GDK 给不出窗口外的指针位置，
    /// <see cref="Gtk3PointerInterop.IsAvailable"/> 为 <c>false</c>、<c>Poll()</c> 恒 <c>null</c>，
    /// 于是 <c>PointerPosition.GetCurrentPosition()</c> 在上游就返回 <c>null</c>，
    /// 根本走不到本方法。这里不重复判一次 —— 能力判断只该有一个出处。
    /// </para>
    /// </summary>
    public Point? ScreenToLocal(double screenX, double screenY)
    {
        var window = PlatformWindow;
        if (window is null || Native.Abi.gtk_widget_get_realized(window.Handle) == 0) return null;

        // Gdk.Window 只在 realize 之后存在；它就是我们换算的目标表面。
        var gdk = GtkPeers.Surface(window);
        if (gdk == IntPtr.Zero) return null;

        if (!Gtk3PointerInterop.TryGetWindowOrigin(gdk, out var originX, out var originY)) return null;

        // 同一个 root 坐标系里做减法 —— 不需要任何单位换算（理由见上面的 ①）。
        int localX = (int)Math.Round(screenX, MidpointRounding.AwayFromZero) - originX;
        int localY = (int)Math.Round(screenY, MidpointRounding.AwayFromZero) - originY;

        // 应用像素 → DIP。传 window 而不是 null：换算因子随控件所在显示器而变（见 Dpi.FactorOf）。
        return new Point(Dpi.ToDip(localX, window), Dpi.ToDip(localY, window));
    }

    // —— 安全访问器 ——
    // 泛型基类的 VirtualView / PlatformView 在未装配时是「抛异常」而不是返回 null
    // （见 ViewHandler<TVirtualView, TPlatformView> 的 `?? throw new InvalidOperationException`），
    // 因此不能写 `VirtualView is null` 或 `VirtualView?.Foo()` 做保护 —— 那恰恰会抛。
    // 统一退回非泛型的可空契约；原生销毁和事件处理器里的断开都可能让连接失效。
    GtkWindow? PlatformWindow => GetWindow(this);

    private Native.Gtk.WindowFocus? _focusOut;

    IWindow? VirtualWindow => ((ViewHandler)this).VirtualView as IWindow;

    // 静态 Map* / MapContent 只拿得到接口形式的 handler，没有实例属性可用，故补两个静态访问器。
    // 非泛型 IViewHandler.PlatformView 可空；泛型接口的 getter 仍然严格要求已连接。
    static GtkWindow? GetWindow(IWindowHandler? handler)
        => ((IViewHandler?)handler)?.PlatformView?.View as GtkWindow;

    // MapContent 的入参是**内容控件**的 handler（可能是 ButtonHandler 等），不能假定为窗口。
    static Widget? GetWidget(IViewHandler? handler)
        => handler?.PlatformView?.View as Widget;

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindowActivationPolicy.CanActivate)] = MapCanActivate,
        ["AppId"] = MapAppId, // IWindowAppId (standard WaylandProperties.AppId)
        ["NetWmWindowType"] = MapNetWmWindowType, // IWindowX11Type (standard X11Properties.NetWmWindowType)
        [nameof(IWindow.Content)] = MapContent,
        [nameof(IWindow.X)] = MapX,
        [nameof(IWindow.Y)] = MapY,
        [nameof(IWindow.Width)] = MapWidth,
        [nameof(IWindow.Height)] = MapHeight,
        // P0
        [nameof(IWindow.WindowState)] = MapWindowState,
        [nameof(IWindow.TopMost)] = MapTopMost,
        [nameof(IWindow.Owner)] = MapOwner,
        [nameof(IWindow.ShowInTaskbar)] = MapShowInTaskbar,
        [nameof(IWindow.Icon)] = MapIcon,
        [nameof(IWindow.MinWidth)] = MapGeometry,
        [nameof(IWindow.MinHeight)] = MapGeometry,
        [nameof(IWindow.MaxWidth)] = MapGeometry,
        [nameof(IWindow.MaxHeight)] = MapGeometry,
        // P1
        [nameof(IWindow.ResizeMode)] = MapResizeMode,
        [nameof(IWindow.WindowStyle)] = MapWindowStyle,
        [nameof(IWindow.Opacity)] = MapOpacity,
        [nameof(IWindow.StartPosition)] = MapStartPosition,
        // P2 Core
        [nameof(IWindow.ControlBox)] = MapControlBox,
        [nameof(IWindow.MaximizeBox)] = MapMaximizeBox,
        [nameof(IWindow.MinimizeBox)] = MapMinimizeBox,
        // 背景已收敛到 IView.Background，由全局 ViewMapper 分发，不再在这里注册。
        [nameof(IWindow.Backdrop)] = MapBackdrop,
        [nameof(IWindow.NativeMenu)] = MapNativeMenu,
        // 桌面挂件骨架 ①：输入命中（X11 能力，Wayland 下静默失效）
        [nameof(IWindow.IsInputTransparent)] = MapInputTransparent,
        [nameof(IWindow.InputRegion)] = MapInputTransparent,
        // 窗口形状 ①：圆角。视觉 + 输入一起走圆角矩形 region（X11 能力，硬边无 AA）
        [nameof(IWindow.CornerRadius)] = MapCornerRadius,
        // 窗口形状 ②：自由形状。并集轮廓 → cairo region，视觉与输入一起裁（X11 能力）
        [nameof(IWindow.Shape)] = MapShape,
        // 自定义标题栏（模型 B）。排在 Content 之后只是与 WinUI/macOS 保持同一份顺序惯例 ——
        // 本平台的 titlebar 与 window.Child 是两条独立通道，不需要搬运内容根。
        [nameof(IWindowTitleBarVisibility.TitleBarVisibility)] = MapTitleBarOptions,
        [nameof(IWindow.TitleBarContent)] = MapTitleBarContent,
        [nameof(IWindow.RequestedTitleBarHeight)] = MapTitleBarOptions,
        [nameof(IWindow.CaptionButtonsArea)] = MapTitleBarOptions,
        [nameof(IWindow.CaptionButtonsMargin)] = MapTitleBarOptions,
        [nameof(IWindow.VisibleCaptionButtons)] = MapTitleBarOptions,
        [nameof(IWindow.EnabledCaptionButtons)] = MapTitleBarOptions,
        [nameof(IWindow.CaptionButtonMode)] = MapTitleBarOptions,
        [nameof(IWindow.IsFullScreen)] = MapFullScreen,
        [nameof(IWindow.TitleBarLayoutMode)] = MapTitleBarLayoutMode,
    };

    public static ICommandMapper<IWindow, IWindowHandler> WindowCommandMapper = new CommandMapper<IWindow, IWindowHandler>(ViewHandler.ViewCommandMapper)
    {
        [WindowInputBlockRequest.Command] = static (h, _, args) =>
        {
            if (args is WindowInputBlockRequest request && h is WindowHandler handler && GetWindow(h) is { } window)
                handler.SetInputBlock(window, request.BlockedBy);
        },
        [WindowMoveRequest.Command] = MapBeginMove,
        [TrayCommands.RefreshMenu] = MapRefreshNativeMenu,
        [WindowPresentationRecoveryRequest.Command] = static (h, v, args) =>
        {
            if (args is WindowPresentationRecoveryRequest request && h is WindowHandler handler)
            { MapInputTransparent(h, v); handler.RefreshTitleBarGeometry(); request.TrySetResult(true); }
        },
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [WindowChromeRequest.Command] = MapWindowChrome,
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = static (_, window, args) => WindowEnvironmentRequest.MapContent(window, args),
        [nameof(IWindow.Activate)] = MapActivate,
        [nameof(IWindow.Close)] = MapClose,
        [nameof(IWindow.Show)] = MapShow,
        [nameof(IWindow.Hide)] = MapHide,
        [nameof(IWindow.IsBackdropSupported)] = MapIsBackdropSupported,
        [nameof(IWindow.IsShapeSupported)] = MapIsShapeSupported,
        [nameof(IWindow.IsTitleBarCustomSupported)] = MapIsTitleBarCustomSupported,
    };

    // RGBA 视觉是否已启用。X11 上窗口默认是 24bit SystemVisual —— 像素没有 alpha
    // 通道，CSS 的 transparent 只会得到黑底；换 32bit RGBA 视觉后整条 CSS 管线写的
    // 颜色才真正带 alpha（Wayland 上 RgbaVisual 恒非空，透明天生可用）。
    // 供 IsBackdropSupported 如实上报与注释引用；false = 无合成器，一切行为退回
    // 不透明表面，不会更糟。
    bool _rgbaSurface;

    static void MapWindowCapabilities(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowCapabilitiesRequest request) return;
        var features = WindowFeatures.FullScreen | WindowFeatures.TitleBarOverlay | WindowFeatures.CustomTitleBar | WindowFeatures.DragMove | WindowFeatures.Resize |
            WindowFeatures.SystemMenu | WindowFeatures.WholeWindowInputTransparency | WindowFeatures.None;
        if (v.IsBackdropSupported(WindowBackdropKind.Transparent)) features |= WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces;
        if (v.IsShapeSupported(WindowShapeKind.Region)) features |= WindowFeatures.ShapeRegion;
        if (v.IsShapeSupported(WindowShapeKind.RoundedCorners)) features |= WindowFeatures.RoundedCorners;
        if (v.IsShapeSupported(WindowShapeKind.InputRegion)) features |= WindowFeatures.InputRegion | WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion;
        request.TrySetResult(new("GTK", features, WindowCaptionButtons.All,
            transparencyRequiresBorderless: false, inputRegionRequiresGpu: false, inputRegionRequiresTransparency: false,
            notes: "RGBA/compositor, active GDK display and GL/Skia driver compatibility are runtime requirements.",
            customTitleBarInstallationBlocked: false));
    }

    private uint _redirectTime;
    private IWindow? _blockedBy;
    private static readonly Dictionary<IntPtr, WindowHandler> BlockedWindows = new();
    private IntPtr _blockedHandle;

    internal static bool IsInputBlocked(IntPtr window) => BlockedWindows.ContainsKey(window);

    // GDK dispatches on the GTK thread. Look up the current blocker even when
    // the window never became unblocked between two nested dialogs.
    private static bool FilterInput(IntPtr window, Native.Gdk.EventType type)
    {
        if (!BlockedWindows.TryGetValue(window, out var handler)) return false;
        if (type is Native.Gdk.EventType.ButtonPress or Native.Gdk.EventType.TouchBegin)
            handler.RedirectFocus();
        return true;
    }

    private void SetInputBlock(GtkWindow window, IWindow? blocker)
    {
        if (ReferenceEquals(_blockedBy, blocker)) return;
        if (blocker is not null && _blockedBy is null)
        {
            var handle = window.Handle;
            if (BlockedWindows.Count == 0) Native.Gdk.EventGate.SetFilter(FilterInput);
            BlockedWindows.Add(handle, this);
            _blockedHandle = handle;
        }
        else if (blocker is null)
        {
            BlockedWindows.Remove(_blockedHandle);
            _blockedHandle = IntPtr.Zero;
            if (BlockedWindows.Count == 0) Native.Gdk.EventGate.SetFilter(null);
        }
        _blockedBy = blocker;
    }

    static void MapBeginMove(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowMoveRequest request || request.Pointer.NativeEvent is not Native.Gdk.ButtonPress pointer || pointer.Handle == IntPtr.Zero || GetWindow(h) is not GtkWindow window) return;
        if (!Native.Gdk.WindowSurface.TryRoot(pointer.Handle, out int x, out int y)) return;
        request.TrySetResult(true);
        Native.Abi.gtk_window_begin_move_drag(window.Handle, 1, x, y, Native.Abi.gdk_event_get_time(pointer.Handle));
    }
    static void MapWindowChrome(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowChromeRequest request || GetWindow(h) is not GtkWindow window) return;
        if (request.Action == WindowChromeAction.Settings)
        {
            using var settings = new Native.Settings();
            request.DoubleClickMilliseconds = settings.DoubleClickTime;
            request.DragDistance = settings.DragDistance;
            request.DoubleClickDistance = settings.DoubleClickDistance;
            request.TrySetResult(true);
            return;
        }
        if (request.Pointer.NativeEvent is not Native.Gdk.ButtonPress pointer || pointer.Handle == IntPtr.Zero) return;
        if (request.Action == WindowChromeAction.DoubleClick)
        {
            using var settings = new Native.Settings();
            var action = settings.TitlebarDoubleClick;
            if (action == "minimize") { if ((WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Minimize) != 0) v.WindowState = WindowState.Minimized; }
            else if (action != "none" && (WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Maximize) != 0) v.WindowState = v.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            request.TrySetResult(true); return;
        }
        if (request.Action == WindowChromeAction.SystemMenu)
        {
            var menuSurface = GtkPeers.Surface(window);
            request.TrySetResult(menuSurface != IntPtr.Zero && Native.Abi.gdk_window_show_window_menu(menuSurface, pointer.Handle) != 0);
            return;
        }
        var edge = request.Role switch { WindowChromeRole.Left => Native.Gdk.WindowEdge.West, WindowChromeRole.Top => Native.Gdk.WindowEdge.North,
            WindowChromeRole.Right => Native.Gdk.WindowEdge.East, WindowChromeRole.Bottom => Native.Gdk.WindowEdge.South,
            WindowChromeRole.TopLeft => Native.Gdk.WindowEdge.NorthWest, WindowChromeRole.TopRight => Native.Gdk.WindowEdge.NorthEast,
            WindowChromeRole.BottomLeft => Native.Gdk.WindowEdge.SouthWest, _ => Native.Gdk.WindowEdge.SouthEast };
        if (!Native.Gdk.WindowSurface.TryRoot(pointer.Handle, out int x, out int y)) return;
        request.TrySetResult(true);
        Native.Abi.gtk_window_begin_resize_drag(window.Handle, (int)edge, 1, x, y, Native.Abi.gdk_event_get_time(pointer.Handle));
    }

    protected override PlatformView<Native.Gtk.Window> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var window = new Native.Gtk.Window();

        // 换 RGBA 视觉必须在 realize 之前 —— realize 后再换不会作用到已创建的
        // Gdk.Window。GtkWindow 的 realize 发生在 Show()，此处时序天然满足。
        // GTK3 从不自动选 RGBA 视觉，必须显式设（RgbaVisual 为 null = 没有合成器）。
        var rgbaVisual = Native.Abi.gdk_screen_get_rgba_visual(Native.Abi.gdk_screen_get_default());
        if (rgbaVisual != IntPtr.Zero)
        {
            Native.Abi.gtk_widget_set_visual(window.Handle, rgbaVisual);
            _rgbaSurface = true;
        }

        return new GtkPlatformView<Native.Gtk.Window>(window);
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<Native.Gtk.Window> platformView)
    {
        if (virtualView is null || platformView is null) return;
        var window = platformView.Peer<GtkWindow>();
        if (window is null) return;

        _delete = new(window.Handle, "delete-event", Window_DeleteEvent);
        _configure = new(window.Handle, "configure-event", e => { Window_ConfigureEvent(e); return false; });
        _stateChange = new(window.Handle, "window-state-event", e => { Window_WindowStateEvent(e); return false; });
        _focusIn = new(window.Handle, "focus-in-event", _ => { Window_FocusInEvent(); return false; });
        _focusOut = new Native.Gtk.WindowFocus(platformView.View!, Window_FocusOutEvent);
        // 键盘（B 通道）：按键事件送到"有焦点的那个控件"，未被它消费的才冒泡到窗口 ——
        // 细节（含"哪些键到不了窗口"的诚实边界）见 Window_KeyPressEvent。
        _keyPress = new(window.Handle, "key-press-event", Window_KeyPressEvent, after: false);
        _keyRelease = new(window.Handle, "key-release-event", Window_KeyReleaseEvent);
        _mapped = new(window.Handle, "map", Window_Show);
        _unmapped = new(window.Handle, "unmap", Window_Hide);
        _allocated = new(window.Handle, Window_SizeAllocated);
        // 位置补丁要等 Gdk.Window 存在（realize）才挂得上，unrealize 时摘掉。
        _realized = new(window.Handle, "realize", Window_Realized);
        _unrealized = new(window.Handle, "unrealize", Window_Unrealized);

        // The layout host reports a stable minimum independently of its last
        // allocation. Geometry hints only represent explicit window limits.
        MapGeometry(this, virtualView);

        // —— 窗口级指针通道（GTK3 特有，2026-09-29）——
        // Layout 是【无窗口容器】（HasWindow=false，设计上为透明叠加与父级绘制），
        // 而 GDK 的经典事件只派发给 GdkWindow 的属主 —— 面板的 ButtonPressEvent /
        // 手势控制器结构性收不到任何指针事件（实机实测：三种点击 + 移动全部无事件）。
        // GtkWindow 的 GdkWindow 拥有整个客户区，指针事件必达；按下时 GDK 隐式抓取，
        // Moved / Released 持续到达 —— 恰好是 Core 期望的"按住的视图持续收到事件"语义。
        //
        // 派发方式：Core 命中测试（IHitTest）找落点视图，调它的 OnPointerXxx
        // （PointerView 的公开上报方法）—— 与其它平台 PanelHandler 转发的事件流同形。
        // 有窗口的原生控件（GtkButton 等）的事件走它们自己的 GdkWindow，不会到这 —— 无双投。
        // 坐标：GDK 事件坐标已是逻辑单位（DIP），相对窗口 = 根视图本地，无需换算。
        Native.Abi.gtk_widget_add_events(window.Handle, (int)(Native.Gdk.EventMask.ButtonPressMask
            | Native.Gdk.EventMask.ButtonReleaseMask
            | Native.Gdk.EventMask.PointerMotionMask));
        _pointerPress = new(window.Handle, "button-press-event", e => WindowPointer(PointerPhase.Pressed, e));
        _pointerRelease = new(window.Handle, "button-release-event", e => WindowPointer(PointerPhase.Released, e));
        _pointerMotion = new(window.Handle, "motion-notify-event", e => WindowPointer(PointerPhase.Moved, e));

        // OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件）：宿主注册了 UseDragDrop 才接线 ——
        // 未注册完全不碰 GTK 拖放 API（应用内拖拽是纯 Core 合成，不经过这里）。
        // DestSet 在窗口上注册目标；OLE 语义上它是"最近注册的祖先"，
        // 子控件没注册时自然落到窗口。坐标是控件本地（= 根视图本地，GTK 逻辑像素）。
        if (MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)
        {
            _dropWired = true;
            // 目标清单是跨应用互通的 superset：GTK 应用之间常用 UTF8_STRING / STRING / TEXT，
            // 从 Windows 原生应用拖入（GDK Win32 把 CF_UNICODETEXT 映射成 text/plain;charset=utf-8）
            // 常只报后者 —— 只注册 text/plain 会让 DestFindTarget 匹配不到（实测过"拖进来没反应"）。
            // text/uri-list = GTK 生态的文件通道；⚠️ GDK3 Win32 后端【不】把 CF_HDROP transmute 成
            // uri-list（实测资源管理器/OLE 文件拖入被直接拒收）—— GTK3 的约定是：按 W32 格式名
            // 注册目标即可原样收该格式的字节（gdkdnd-win32.c 头注释，"CF_HDROP"/"FileNameW"…），
            // 所以文件通道用 W32 名注册 + 桥内解析 DROPFILES（v1.1）。
            using var targets = new Native.DragTargets(new[]
            {
                "text/plain", "text/plain;charset=utf-8", TransferUriList.Format, "UTF8_STRING",
                "STRING", "TEXT", "CF_HDROP", "FileDrop", "FileNameW", "FileName",
            }.Concat(MxuiApplication.SharedApplication.DragDrop.GetDataFormats()
                .Where(format => format != DataTransferPackage.Text)).ToArray(), false);
            targets.Install(window.Handle);
            _dropMotion = Native.DragSignals.Motion(window.Handle, Window_DragMotion);
            _dropLeave = Native.DragSignals.Leave(window.Handle, Window_DragLeave);
            _dropRequest = Native.DragSignals.Drop(window.Handle, Window_DragDrop);
            _dropReceived = Native.DragSignals.Received(window.Handle, Window_DragDataReceived);
        }
    }

    // ————————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————————

    // —— Core 捕获语义（见 RouteWindowPointer 的注释）——
    IPointerTarget? _capturedView;

    /// <summary>
    /// 窗口级指针事件的共同派发：命中测试 → 捕获语义 → 目标视图本地坐标 → 上报。
    ///
    /// <para>
    /// <b>捕获语义</b>：Core 的模型是"按住的视图持续收到 Moved / Released 直到抬起"
    /// （WinForms 隐式捕获、GTK 按下抓取、WinUI 的 CapturePointer 都是它）。
    /// 窗口级没有原生捕获可依赖 —— 这里自己记：按下（PointerPressed）时记住命中视图，
    /// 其后的 Moved / Released 一律投给那个视图（坐标换算也按它算）；
    /// 没有按下时的 Moved 投给命中视图（悬停）。不这样做的话，指针一离开源视图
    /// 事件就改投命中目标，拖拽引擎会在面板边缘"冻结"（实机实测）。
    /// </para>
    /// </summary>
    void RouteWindowPointer(PointerPhase phase, double x, double y, uint button, uint time)
    {
        var window = VirtualWindow;
        if (window?.Content is not IView root) return;

        // 事件坐标是 GDK 应用像素；Core 布局用 DIP —— 用桥的既有换算层归一
        // （FactorOf = osScale/gtkScale，随窗口所在屏缓存；Linux 上恒 1）。
        // 不归一的话，150% 屏上命中点会偏 1.5 倍（实测：拖到面板上命中落空）。
        double factor = Dpi.FactorOf(PlatformWindow);
        if (factor <= 0) factor = 1;
        x /= factor;
        y /= factor;

        IPointerTarget? deliverTo;
        if (phase == PointerPhase.Pressed)
        {
            deliverTo = (root as IHitTest)?.HitTest(x, y);
            _capturedView = deliverTo;   // 没命中（落空）也置 null —— 期间的移动不投递
        }
        else if (phase == PointerPhase.Released)
        {
            deliverTo = _capturedView ?? (root as IHitTest)?.HitTest(x, y);
            _capturedView = null;
        }
        else
        {
            deliverTo = _capturedView ?? (root as IHitTest)?.HitTest(x, y);
        }

        if (deliverTo is null) return;

        // 根本地 → 目标本地：从目标沿父链减 LayoutRect（窗口事件坐标是根本地）。
        double lx = x, ly = y;
        for (IVirtualView? node = deliverTo as IVirtualView; node is not null && !ReferenceEquals(node, root); node = node.Parent)
            if (node is IView v)
            {
                lx -= v.LayoutRect.X;
                ly -= v.LayoutRect.Y;
            }

        var args = new PointerEventArgs(phase, PointerDeviceType.Mouse)
        {
            X = lx,
            Y = ly,
            Button = button switch
            {
                1 => MouseButton.Left,
                2 => MouseButton.Middle,
                3 => MouseButton.Right,
                _ => MouseButton.None,
            },
            Timestamp = time,
        };
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        switch (phase)
        {
            case PointerPhase.Pressed: deliverTo.OnPointerPressed(args); break;
            case PointerPhase.Moved: deliverTo.OnPointerMoved(args); break;
            case PointerPhase.Released: deliverTo.OnPointerReleased(args); break;
        }
    }

    Native.Gdk.WidgetSignal? _mapped, _unmapped, _realized, _unrealized, _allocated, _headerAllocated;
    Native.Gdk.EventSignal? _delete, _configure, _stateChange, _focusIn, _keyPress, _keyRelease;
    Native.Gdk.EventSignal? _pointerPress, _pointerRelease, _pointerMotion;

    bool WindowPointer(PointerPhase phase, IntPtr handle)
    {
        var ev = new Native.Gdk.PointerEvent(handle);
        RouteWindowPointer(phase, ev.X, ev.Y, phase == PointerPhase.Moved ? 0 : ev.Button, ev.Time);
        return false;
    }

    /// <summary>原生拖放是否已接线（跟随宿主是否注册了 <see cref="IDragDropProvider"/>）。</summary>
    UIntPtr _dropMotion, _dropLeave, _dropRequest, _dropReceived;
    bool _dropWired;

    /// <summary>最近一次 Motion/Drop 的控件本地坐标。GTK3 的文本是异步到达的
    ///（GetData → DragDataReceived），Drop 的派发发生在 DataReceived 里 —— 坐标要靠它带上。</summary>
    double _dropPendingX, _dropPendingY;

    ModifierKeys _dropKeys;
    DragEffect _dropAllowed;

    unsafe ModifierKeys DragKeys(IntPtr context)
    {
        // A DND event does not include the pointer's modifier mask.
        var device = Native.Abi.gdk_drag_context_get_device(context);
        var surface = PlatformWindow is { } w ? Native.Abi.gtk_widget_get_window(w.Handle) : IntPtr.Zero;
        if (device == IntPtr.Zero || surface == IntPtr.Zero) return ModifierKeys.None;
        int mask = 0;
        Native.Abi.gdk_window_get_device_position(surface, device, IntPtr.Zero, IntPtr.Zero, (IntPtr)(&mask));
        return GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)mask);
    }

    // GTK3 reserves bit zero for DEFAULT. COPY, MOVE and LINK follow.
    static DragEffect Allowed(IntPtr context) =>
        (DragEffect)(Native.Abi.gdk_drag_context_get_actions(context) >> 1) & (DragEffect.Copy | DragEffect.Move | DragEffect.Link);

    bool Window_DragMotion(IntPtr context, int nativeX, int nativeY, uint time)
    {
        var window = VirtualWindow;
        if (window is null) return false;
        var (x, y) = DndNormalize(nativeX, nativeY);
        _dropPendingX = x;
        _dropPendingY = y;
        // 数据未到（异步）：Over 先给坐标，text/files 为 null —— 消费方按需判空。
        if (PlatformWindow is not { } widget || Native.Abi.gtk_drag_dest_find_target(widget.Handle, context, IntPtr.Zero) == IntPtr.Zero)
            return false;
        var effect = DragDrop.RouteSurface(DragPhase.Over, window, x, y, null, null, null, DragKeys(context), Allowed(context));
        Native.Abi.gdk_drag_status(context, effect == DragEffect.None ? Native.DragTargets.Copy : (int)effect << 1, time);
        return true;   // 接受这次拖放（不返回 true 目标不会高亮/继续收 Over）
    }

    void Window_DragLeave(IntPtr context, uint time)
    {
        var window = VirtualWindow;
        if (window is null) return;
        DragDrop.RouteSurface(DragPhase.Leave, window, 0, 0, null, null, null, DragKeys(context), Allowed(context));
    }

    nint _dataDropContext;
    Queue<IntPtr>? _transferTargets;
    DataTransferPackage _dropPackage = DataTransferPackage.Empty;
    string? _dropText;
    IReadOnlyList<DragFile>? _dropFiles;
    bool Window_DragDrop(IntPtr context, int nativeX, int nativeY, uint time)
    {
        var window = VirtualWindow;
        var widget = PlatformWindow;
        if (window is null || widget is null) return false;
        var (x, y) = DndNormalize(nativeX, nativeY);
        _dropPendingX = x;
        _dropPendingY = y;

        // 请求数据（异步）：结果在 DragDataReceived 里派发 Drop。
        // 没有匹配的目标（比如拖进来的是位图等 v1.1 不支持的载荷）：按放弃处理。
        var target = Native.Abi.gtk_drag_dest_find_target(widget.Handle, context, IntPtr.Zero);
        if (target != IntPtr.Zero)
        {
            _dropKeys = DragKeys(context);
            _dropAllowed = Allowed(context);
            _dataDropContext = context; _dropPackage = DataTransferPackage.Empty; _dropText = null; _dropFiles = null;
            var requested = MxuiApplication.SharedApplication.DragDrop.GetDataFormats();
            _transferTargets = new Queue<IntPtr>(Native.DragTargets.Offered(context)
                .Where(atom => atom != target && Native.DragTargets.Name(atom) is { } name && requested.Contains(name)).Take(DataTransferPackage.MaximumFormats));
            _dropAwaitingData = true;
            Native.Abi.gtk_drag_get_data(widget.Handle, context, target, time);
        }
        else
        {
            DragDrop.RouteSurface(DragPhase.Leave, window, x, y, null, null, null, DragKeys(context), Allowed(context));
            Native.Abi.gtk_drag_finish(context, 0, 0, time);
        }
        return true;
    }

    void Window_DragDataReceived(IntPtr context, int x, int y, IntPtr data, uint info, uint time)
    {
        var window = VirtualWindow;
        if (window is null) return;
        if (context != _dataDropContext) { Native.Abi.gtk_drag_finish(context, 0, 0, time); return; }
        if (!_dropAwaitingData) return;
        DragEffect effect;
        // Keep the session until every requested MIME representation is read.

        // 按 target 分派（v1.1 文件通道按 W32 格式名注册，数据原样直达，见 DestSet 注释）。
        var selection = new Native.Selection(data);
        var targetName = Native.DragTargets.Name(selection.Target);
        var text = selection.Text;
        var rawData = selection.Length >= 0 &&
            (targetName?.Contains('/') == true || targetName is "CF_HDROP" or "FileDrop" or "FileNameW")
            ? selection.Data : null;
        IReadOnlyList<DragFile>? files = null;
        switch (targetName)
        {
            case TransferUriList.Format:
                // GTK 文本转换不读取 URI 列表，需解码原始 MIME 数据。
                if (rawData is not null)
                    files = ParseUriList(System.Text.Encoding.UTF8.GetString(rawData).TrimEnd('\0'));
                if (files is { Count: > 0 }) text = null;   // uri 串不是人读的文本
                break;
            case "CF_HDROP":
            case "FileDrop":
                files = ParseDropFilesPaths(rawData);
                text = null;
                break;
            case "FileNameW":   // 单文件宽字符路径
                files = SingleFile(DecodeWide(rawData));
                text = null;
                break;
            case "FileName":    // 单文件 ANSI 路径
                files = SingleFile(text);
                text = null;
                break;
        }

        try
        {
            if (rawData is not null && targetName is not null && targetName.Contains('/'))
                _dropPackage = _dropPackage.WithBytes(DataTransferPackage.NormalizeFormat(targetName.Split(';')[0]), rawData);
            else if (text is not null) _dropPackage = _dropPackage.WithText(text);
            _dropText ??= text; _dropFiles ??= files;
            if (_transferTargets is { Count: > 0 } targets && PlatformWindow is { } widget)
            { Native.Abi.gtk_drag_get_data(widget.Handle, context, targets.Dequeue(), time); return; }
            _dropAwaitingData = false; _transferTargets = null;
            var package = _dropPackage; var dropText = _dropText; var dropFiles = _dropFiles;
            _dropPackage = DataTransferPackage.Empty; _dropText = null; _dropFiles = null;
            effect = DragDrop.RouteSurface(DragPhase.Drop, window, _dropPendingX, _dropPendingY, dropText, dropFiles, package, _dropKeys, _dropAllowed);
        }
        catch { _dropAwaitingData = false; _transferTargets = null; _dropPackage = DataTransferPackage.Empty; _dropText = null; _dropFiles = null; Native.Abi.gtk_drag_finish(context, 0, 0, time); return; }
        Native.Abi.gtk_drag_finish(context, effect != DragEffect.None ? 1 : 0, effect == DragEffect.Move ? 1 : 0, time);
    }

    /// <summary>解析 <c>text/uri-list</c>（RFC 2483）：按行拆、去注释，<c>file://</c> URI
    /// 还原成本地路径（<see cref="Uri.LocalPath"/> 处理 %XX 转义）。非 file URI（http 等）
    /// v1.1 忽略——没有"路径"可给，也不该伪装成文件。</summary>
    static IReadOnlyList<DragFile>? ParseUriList(string? uriList)
    {
        // ⚠️ netstandard2.0 的 BCL 没有 [NotNullWhen]，IsNullOrEmpty 之后解引用仍报 CS8602
        //（本仓 WarningAsError）—— 所以这里一律写 `is null`。
        if (uriList is null || uriList.Length == 0) return null;
        var files = new List<DragFile>();
        foreach (var rawLine in uriList.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            if (!line.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Uri.TryCreate(line, UriKind.Absolute, out var uri) || !uri.IsFile) continue;
            var path = uri.LocalPath;
            if (string.IsNullOrEmpty(path)) continue;
            files.Add(new DragFile(System.IO.Path.GetFileName(path), path));
        }
        return files;
    }

    /// <summary>解析 OLE <c>CF_HDROP</c>/<c>FileDrop</c> 的原始字节：头部 20 字节 DROPFILES
    /// （pFiles 偏移 + POINT + fWide），其后是 NUL 结尾的路径串（fWide=1 宽字符）。</summary>
    static IReadOnlyList<DragFile>? ParseDropFilesPaths(byte[]? raw)
    {
        if (raw is null || raw.Length < 20) return null;
        var listOffset = BitConverter.ToInt32(raw, 0);
        var wide = BitConverter.ToInt32(raw, 16) != 0;
        if (listOffset < 20 || listOffset >= raw.Length) return null;

        string body = wide
            ? System.Text.Encoding.Unicode.GetString(raw, listOffset, raw.Length - listOffset)
            : System.Text.Encoding.Default.GetString(raw, listOffset, raw.Length - listOffset);

        var files = new List<DragFile>();
        foreach (var path in body.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.IsNullOrEmpty(path)) continue;
            files.Add(new DragFile(System.IO.Path.GetFileName(path), path));
        }
        return files;
    }

    static IReadOnlyList<DragFile>? SingleFile(string? path)
    {
        // 同上：netstandard2.0 写 `is null`，不写 IsNullOrWhiteSpace。
        if (path is null) return null;
        path = path.TrimEnd('\0').Trim();
        if (path.Length == 0) return null;
        return new[] { new DragFile(System.IO.Path.GetFileName(path), path) };
    }

    static string? DecodeWide(byte[]? raw)
    {
        if (raw is null || raw.Length == 0) return null;
        return System.Text.Encoding.Unicode.GetString(raw).TrimEnd('\0');
    }

    /// <summary>是否在等我们显式请求的拖拽数据（见 Window_DragDrop 的注释）。</summary>
    bool _dropAwaitingData;

    /// <summary>将 GtkWindow 的拖放坐标换算为内容根视图的 DIP 坐标。</summary>
    (double X, double Y) DndNormalize(int x, int y)
    {
        var window = PlatformWindow;
        // 原生坐标包含客户端装饰和标题栏，Core 的内容布局从宿主原点开始。
        if (window is not null && _contentHost is { } host &&
            Native.Gtk.Allocation.Translate(window.Handle, host.Handle, x, y, out var contentX, out var contentY))
        {
            x = contentX;
            y = contentY;
        }

        double factor = Dpi.FactorOf(window);
        if (factor <= 0) factor = 1;
        return (x / factor, y / factor);
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<Native.Gtk.Window> platformView)
    {
        CancelShownResize();
        _captionTheme?.Dispose(); _captionTheme = null;
        _dropAwaitingData = false; _transferTargets = null; _dataDropContext = 0;
        _dropPackage = DataTransferPackage.Empty; _dropText = null; _dropFiles = null;
        if (virtualView is null || platformView is null) return;
        var window = platformView.Peer<GtkWindow>();
        if (window is null) return;

        // GTK may have destroyed the widget before the managed handler disconnects.
        var handle = window.LiveHandle;
        SetInputBlock(window, null);
        _pointerPress?.Disconnect(handle);
        _pointerRelease?.Disconnect(handle);
        _pointerMotion?.Disconnect(handle);
        _pointerPress = _pointerRelease = _pointerMotion = null;
        _delete?.Disconnect(handle); _delete = null;
        _configure?.Disconnect(handle); _configure = null;
        _stateChange?.Disconnect(handle); _stateChange = null;
        _focusIn?.Disconnect(handle); _focusIn = null;
        _focusOut?.Dispose();
        _focusOut = null;
        _keyPress?.Disconnect(handle); _keyPress = null;
        _keyRelease?.Disconnect(handle); _keyRelease = null;
        _mapped?.Disconnect(handle); _mapped = null;
        _unmapped?.Disconnect(handle); _unmapped = null;
        _allocated?.Disconnect(handle); _allocated = null;
        _realized?.Disconnect(handle); _realized = null;
        _unrealized?.Disconnect(handle); _unrealized = null;
        if (_dropWired)
        {
            Native.DragSignals.Disconnect(handle, ref _dropMotion);
            Native.DragSignals.Disconnect(handle, ref _dropLeave);
            Native.DragSignals.Disconnect(handle, ref _dropRequest);
            Native.DragSignals.Disconnect(handle, ref _dropReceived);
            _dropWired = false;
        }

        // 摘掉位置过滤器并把基线状态清空 —— handler 会被复用到下一个视图，
        // 留着上一个窗口的坐标基线会让"新窗口第一次移动"被误判成"没变"而漏报。
        DetachMoveFilter();
        DetachFrameClock();
        _contentResizePending = false;
        _hasPlatformPosition = false;
        _loadedRaised = false;
        _platformInitializedRaised = false;

        // 撤下 CSS。注意这里用的是入参 platformView 而不是 PlatformWindow 属性：
        // 基类 DisconnectHandler 在调用本方法之前就已经把 PlatformView 置为 null 了，
        // 此时属性必然取不到窗口。
        ApplyCss(window, null);
        ClearFontDpi();

        // 同步清缓存：窗口对象可能被复用，留着上次的 _appliedCss 会让下一次
        // "设同样的填充"被误判成"没变化"而跳过重挂。
        _appliedCss = null;
        _background = null;

        // per-monitor 的配套状态同样要清：handler 被复用到下一个 virtual view 时，
        // 留着上一个窗口的 scale 基线会让"下一次 scale 跳档"被误判成"没变"而漏掉补尺寸。
        _lastScale = -1;
        _lastOsScale = -1;
        _densityReassertPending = false;
        _densityReassertScheduled = false;
        _densityReassertFailed = false;
        _moveSizeActive = false;
        _moveSizeEndedPending = false;
        _densityGeneration++;
        _stableLogicalSize = default;
        _densityTargetLogicalSize = default;

        // 自定义标题栏的装配状态一并清空：handler 可能被复用（SetVirtualView 到新窗口），
        // 留着会让下一次 MapContent / 客户区回写走进已废弃的 CSD 结构。
        // 标题带内容属于用户的视图树，只摘引用、不销毁。
        ReleaseTitleBarOverlay(window); _fullScreenTransition?.Dispose(); _fullScreenTransition = null;
        _titleBarSlot = null;
        _clientTitleBar = false;
        if (_headerBar is { } bar)
        {
            _headerAllocated?.Disconnect(bar.LiveHandle); _headerAllocated = null;
            _headerBar = null;
            _titleBarHost = null;
        }
    }

    // —— 属性映射（均添加赋值前相等性检查，避免触发平台事件导致冗余往返）——
    static void MapNetWmWindowType(IWindowHandler h, IWindow v)
    {
        if (v is not IWindowX11Type typed || GetWindow(h) is not { } window) return;
        if (typed.NetWmWindowType == X11NetWmWindowType.Normal) { MapWindowStyle(h, v); return; } // WindowStyle decides
        // GDK applies the hint on X11 (before mapping); other GDK backends ignore it.
        var hint = typed.NetWmWindowType switch
        {
            X11NetWmWindowType.Dialog => Native.Gdk.WindowTypeHint.Dialog, X11NetWmWindowType.Utility => Native.Gdk.WindowTypeHint.Utility,
            X11NetWmWindowType.Menu => Native.Gdk.WindowTypeHint.Menu, X11NetWmWindowType.Toolbar => Native.Gdk.WindowTypeHint.Toolbar,
            X11NetWmWindowType.Splash => Native.Gdk.WindowTypeHint.Splashscreen, X11NetWmWindowType.Dock => Native.Gdk.WindowTypeHint.Dock,
            X11NetWmWindowType.Desktop => Native.Gdk.WindowTypeHint.Desktop, _ => Native.Gdk.WindowTypeHint.Normal
        };
        Native.Abi.gtk_window_set_type_hint(window.Handle, (int)hint);
    }
    static void MapAppId(IWindowHandler h, IWindow v)
    {
        if (v is IWindowAppId { AppId: { } appId })
        {
            var realized = GtkPeers.Surface(GetWindow(h));
            if (realized != IntPtr.Zero) GtkWaylandAppId.Apply(realized, appId);
        }
    }
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        var title = v.Title ?? string.Empty;
        if (h.PlatformView.View is { } native && native.Title != title) native.Title = title;
        if (h is WindowHandler { _headerBar: { } bar } && v.TitleBarContent is null) Native.Gtk.HeaderBar.SetTitle(bar.Handle, title);
    }
    static void MapX(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _applyingPlatformPosition: true }) return;
        var w = GetWindow(h);
        if (w is null || v is null) return;
        Native.Gtk.WindowMetrics.Position(w.Handle, out int curX, out int curY);
        // v.X 是 DIP，gtk_window_move 收应用像素 —— 过 Dpi。
        int x = Dpi.PositionToPixel(v.X, w);
        if (curX != x) Native.Abi.gtk_window_move(w.Handle, x, curY);
    }
    static void MapY(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _applyingPlatformPosition: true }) return;
        var w = GetWindow(h);
        if (w is null || v is null) return;
        Native.Gtk.WindowMetrics.Position(w.Handle, out int curX, out int curY);
        int y = Dpi.PositionToPixel(v.Y, w);
        if (curY != y) Native.Abi.gtk_window_move(w.Handle, curX, y);
    }
    static void MapWidth(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        // 宽度是 DIP，SetDefaultSize 收应用像素 —— 过 Dpi（150% 屏 ×1.5）。
        int width = Dpi.ToPixel(v.Width, w);
        var size = Native.Gtk.WindowMetrics.DefaultSize(w.Handle);
        if (size.Width != width) Native.Abi.gtk_window_set_default_size(w.Handle, width, size.Height);
        var contentHeight = v is IWindowSizeToContent { SizeToContent: SizeToContent.WidthAndHeight } ? v.Height : (double?)null;
        (h as WindowHandler)?.ResizeShownWindow(w, v.Width, contentHeight);
    }
    static void MapHeight(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        int height = Dpi.ToPixel(v.Height, w);
        var size = Native.Gtk.WindowMetrics.DefaultSize(w.Handle);
        if (size.Height != height) Native.Abi.gtk_window_set_default_size(w.Handle, size.Width, height);
        // GTK applies Resize asynchronously. Keep both requested dimensions when
        // SizeToContent publishes the width and height in consecutive mappings.
        var contentWidth = v is IWindowSizeToContent { SizeToContent: SizeToContent.WidthAndHeight } ? v.Width : (double?)null;
        (h as WindowHandler)?.ResizeShownWindow(w, contentWidth, v.Height);
    }
    // GTK3 applies the default size only on the first map. A Width/Height set on a
    // shown window resizes it, keeping the other dimension at its current (possibly
    // user-dragged) size. A pending DPI reassert adopts the request as its target.
    void ResizeShownWindow(GtkWindow window, double? width, double? height)
    {
        if (Native.Abi.gtk_widget_get_mapped(window.Handle) == 0 || width is not (null or > 0) || height is not (null or > 0)) return;
        // GetSize reports the last allocation. Combine synchronous Width/Height
        // mappings before GTK processes its next resize, so neither axis uses a
        // stale allocation for a dimension the application has just requested.
        _shownResizeWidth = width ?? _shownResizeWidth;
        _shownResizeHeight = height ?? _shownResizeHeight;
        if (_shownResizeSource != 0) return;
        _shownResizeSource = Native.MainLoop.HighIdle(() =>
        {
            _shownResizeSource = 0;
            var (requestedWidth, requestedHeight) = (_shownResizeWidth, _shownResizeHeight);
            _shownResizeWidth = _shownResizeHeight = null;
            if (!ReferenceEquals(PlatformWindow, window) || Native.Abi.gtk_widget_get_mapped(window.Handle) == 0) return false;
            if (_densityReassertPending)
            {
                _densityTargetLogicalSize = new Size(requestedWidth ?? _densityTargetLogicalSize.Width,
                    requestedHeight ?? _densityTargetLogicalSize.Height);
                return false;
            }

            Native.Gtk.WindowMetrics.Size(window.Handle, out int currentWidth, out int currentHeight);
            int pixelWidth = requestedWidth is { } w ? Dpi.ToPixel(w, window) : currentWidth;
            int pixelHeight = requestedHeight is { } h ? Dpi.ToPixel(h, window) : currentHeight;
            if (pixelWidth != currentWidth || pixelHeight != currentHeight) Native.Abi.gtk_window_resize(window.Handle, pixelWidth, pixelHeight);
            return false;
        });
    }

    void CancelShownResize()
    {
        if (_shownResizeSource == 0) return;
        Native.MainLoop.Remove(_shownResizeSource);
        _shownResizeSource = 0;
        _shownResizeWidth = _shownResizeHeight = null;
    }

    Layout? _contentHost;
    /// <summary>通过客户区 frame 宿主挂载内容，保留 Core 布局计算的根偏移。</summary>
    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || h is null) return;
        var w = GetWindow(h);
        if (w is null) return;
        var widget = GetWidget(v.Content?.Handler);
        if (h is not WindowHandler handler) return;
        // GtkWindow allocates its direct child at the client origin, ignoring Core's
        // SetFrame. Use the same frame-host path as ordinary panels, not native margins.
        var host = handler._contentHost ??= new Layout();
        if (handler._menuBox is null && Native.Abi.gtk_widget_get_parent(host.Handle) == IntPtr.Zero)
            handler.ContentOverlay(w).Add(host.Handle);
        if (widget is not null && Native.Abi.gtk_widget_get_parent(widget.Handle) == host.Handle) return;
        Native.Gtk.ContainerChildren.RemoveExcept(host.Handle);
        if (widget is null) return;
        Native.Abi.gtk_container_add(host.Handle, widget.Handle);
        if (v.Content is IView content)
        { host.SetChildFrame(widget, content.LayoutRect); content.InvalidateArrange(); }

        // ★ 与 <see cref="Layout.OnAdded"/> 同一个 GTK3 陷阱的又一处落点：GtkWindow.Add
        // **不会** show 新内容。窗口只在启动时 ShowAll 过一次（<see cref="MapShow"/> /
        // <see cref="ApplicationLifeCycle"/>），运行期重设 <c>Content</c> 挂上来的控件
        // Visible 恒为 false，而 gtk_widget_size_allocate 对不可见控件直接返回 ⇒
        // 换了内容却是整片空白。用 ShowAll 而不是 Show：内容通常是容器。
        Native.Abi.gtk_widget_show_all(host.Handle);
    }
    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;

        // 2026-09-16 再改：改用 <see cref="Dpi.OsScaleOf"/> 报 **osScale**，不再报 gtkScale。
        //
        // 为什么必须换：换算层落地之后，Core 的 1 DIP 已经对应 osScale 个设备像素
        // （150% 屏 = 1.5），而 GDK 的整数 scale 在同一块屏上是 1。继续报 1 的话，
        // 任何"用密度把 DIP 换回物理"的消费方都会算成 2/3 —— 与窗口实测的偏小 1/3 同源。
        // osScale 才是与 WinForms 的 DeviceDpi/96、macOS 的 backingScaleFactor 对齐的那个语义。
        //
        // 取不到时（窗口尚未 realize、或 GDK 没初始化）退回 1.0 —— 与"不换算"是同一个姿态，不抛。
        var w = GetWindow(h);
        r.TrySetResult((float)Dpi.OsScaleOf(w));
    }

    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        r.TrySetResult(Displays.CurrentFor(GetWindow(h)));
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        var state = (Native.Gdk.WindowState)Native.Gtk.WindowMetrics.State(w.Handle);
        bool isMaximized = (state & Native.Gdk.WindowState.Maximized) != 0;
        bool isIconified = (state & Native.Gdk.WindowState.Iconified) != 0;

        switch (v.WindowState)
        {
            case WindowState.Normal:
                if (isMaximized) Native.Abi.gtk_window_unmaximize(w.Handle);
                if (isIconified) Native.Abi.gtk_window_deiconify(w.Handle);
                break;
            case WindowState.Minimized:
                if (!isIconified) Native.Abi.gtk_window_iconify(w.Handle);
                break;
            case WindowState.Maximized:
                if (!isMaximized) Native.Abi.gtk_window_maximize(w.Handle);
                break;
        }
    }
    static void MapTopMost(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        // KeepAbove 为只写属性，直接赋值
        Native.Abi.gtk_window_set_keep_above(w.Handle, v.TopMost ? 1 : 0);
    }
    static void MapShowInTaskbar(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        // SkipTaskbarHint 与 ShowInTaskbar 语义相反
        if ((Native.Abi.gtk_window_get_skip_taskbar_hint(w.Handle) != 0) == v.ShowInTaskbar)
            Native.Abi.gtk_window_set_skip_taskbar_hint(w.Handle, v.ShowInTaskbar ? 0 : 1);
    }
    static void MapIcon(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        var src = v.Icon;
        if (src is null)
        {
            // GTK 无法清除图标，保持原样
            return;
        }
        // Icon 无法高效比较当前值，直接赋值
        try
        {
            if (src.ToLocalFilePath() is { } iconPath) { Native.Pixbuf.SetWindowIcon(w.Handle, iconPath); return; }
            if (src.Bytes is not null)
            {
                using var ms = new System.IO.MemoryStream(src.Bytes);
                using var pixbuf = new Native.Pixbuf(ms);
                Native.Abi.gtk_window_set_icon(w.Handle, pixbuf.Handle);
                return;
            }
            if (src.Stream is not null)
            {
                using var pixbuf = new Native.Pixbuf(src.Stream);
                Native.Abi.gtk_window_set_icon(w.Handle, pixbuf.Handle);
                return;
            }
        }
        catch { /* 保持原 Icon */ }
    }
    static void MapGeometry(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        // Gdk.Geometry 收的是应用像素，而 MinWidth/MaxWidth 是 DIP —— 过 Dpi。
        int minW = v.MinWidth > 0 ? Dpi.ToPixel(v.MinWidth, w) : 1;
        int minH = v.MinHeight > 0 ? Dpi.ToPixel(v.MinHeight, w) : 1;
        int maxW = v.MaxWidth > 0 ? Dpi.ToPixel(v.MaxWidth, w) : int.MaxValue;
        int maxH = v.MaxHeight > 0 ? Dpi.ToPixel(v.MaxHeight, w) : int.MaxValue;
        var hints = Native.Gdk.WindowHints.MinSize;
        if (v.MaxWidth > 0 || v.MaxHeight > 0) hints |= Native.Gdk.WindowHints.MaxSize;
        Native.Gtk.WindowMetrics.SetLimits(w.Handle, minW, minH, maxW, maxH, (int)hints);
    }

    // —— P1 外观 / 尺寸 / 启动位置 ——
    static void MapResizeMode(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        bool resizable;
        switch (v.ResizeMode)
        {
            case ResizeMode.NoResize:
                resizable = false;
                break;
            case ResizeMode.CanMinimize:
                resizable = false;
                break;
            default:
                resizable = true;
                break;
        }
        if ((Native.Abi.gtk_window_get_resizable(w.Handle) != 0) != resizable)
            Native.Abi.gtk_window_set_resizable(w.Handle, resizable ? 1 : 0);
        if (h is WindowHandler handler) handler.RefreshTitleBarOptions(v);
    }
    static void MapWindowStyle(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        bool decorated = v.WindowStyle switch
        {
            WindowStyle.None => false,
            WindowStyle.ToolWindow => true,
            WindowStyle.Dialog => true,
            _ => true
        };
        decorated = (decorated || WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible) && WindowTitleBarPolicy.IsVisible(v) && !(h is WindowHandler { _clientTitleBar: true });
        if ((Native.Abi.gtk_window_get_decorated(w.Handle) != 0) != decorated)
            Native.Abi.gtk_window_set_decorated(w.Handle, decorated ? 1 : 0);

        if (v is IWindowX11Type { NetWmWindowType: not X11NetWmWindowType.Normal })
            MapNetWmWindowType(h, v); // an explicit standard NetWmWindowType wins
        else if (v.WindowStyle == WindowStyle.Dialog)
            Native.Abi.gtk_window_set_type_hint(w.Handle, (int)Native.Gdk.WindowTypeHint.Dialog);
        else if (v.WindowStyle == WindowStyle.ToolWindow)
            Native.Abi.gtk_window_set_type_hint(w.Handle, (int)Native.Gdk.WindowTypeHint.Utility);
        else
            Native.Abi.gtk_window_set_type_hint(w.Handle, (int)Native.Gdk.WindowTypeHint.Normal);
        if (h is WindowHandler { _clientTitleBar: true } owner) owner.SyncTitleBarOverlay(w, v);
    }
    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        var op = v.Opacity;
        if (op < 0.0) op = 0.0;
        if (op > 1.0) op = 1.0;
        if (Math.Abs(Native.Abi.gtk_widget_get_opacity(w.Handle) - op) > 1e-6) Native.Abi.gtk_widget_set_opacity(w.Handle, op);
    }
    static void MapStartPosition(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        var pos = v.StartPosition switch
        {
            StartPosition.Manual => WindowPosition.None,
            // StartPosition is an initial placement policy, not a constraint
            // on every later allocation. CenterAlways recenters maximized
            // client geometry and moves its decorated frame off the work area.
            StartPosition.CenterScreen => WindowPosition.Center,
            StartPosition.CenterParent => WindowPosition.CenterOnParent,
            _ => WindowPosition.None
        };
        // GTK 使用 SetPosition 方法设置窗口位置策略
        Native.Abi.gtk_window_set_position(w.Handle, (int)pos);
    }

    // —— P2 Core：控制按钮 + 近似属性 ——
    static void MapControlBox(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        // 自定义标题栏活着时，"控制按钮区"落到 HeaderBar 的关闭按钮上 ——
        // 原生的 Decorated 近似反而会把整个 CSD 标题栏（连同标题带）藏掉。
        if (h is WindowHandler titleBarAware && titleBarAware._headerBar is { } bar)
        {
            titleBarAware.RefreshTitleBarOptions(v);
            return;
        }

        // GTK 无独立控制按钮开关，通过 Decorated 近似
        var decorated = (v.ControlBox || WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible) && WindowTitleBarPolicy.IsVisible(v) && !(h is WindowHandler { _clientTitleBar: true });
        if ((Native.Abi.gtk_window_get_decorated(w.Handle) != 0) != decorated)
            Native.Abi.gtk_window_set_decorated(w.Handle, decorated ? 1 : 0);
    }
    static void MapMaximizeBox(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        if (h is WindowHandler handler && handler._headerBar is not null) { handler.RefreshTitleBarOptions(v); return; }
        // GTK 无独立最大化按钮开关，通过可调整大小近似
        if (v.MaximizeBox && Native.Abi.gtk_window_get_resizable(w.Handle) == 0) Native.Abi.gtk_window_set_resizable(w.Handle, 1);
    }
    static void MapMinimizeBox(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        if (h is WindowHandler handler) handler.RefreshTitleBarOptions(v);
    }

    static void MapCanActivate(IWindowHandler handler, IWindow view)
    {
        if (GetWindow(handler) is { } window && Native.Abi.gtk_widget_get_visible(window.Handle) != 0 && view is IWindowActivationPolicy policy)
            Native.Abi.gtk_window_set_accept_focus(window.Handle, (Native.Abi.gtk_window_get_modal(window.Handle) != 0 || policy.CanActivate) ? 1 : 0);
    }

    // —— 命令映射 ——
    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        if (GetWindow(h) is { } window && (Native.Abi.gtk_window_get_modal(window.Handle) != 0 || v is not IWindowActivationPolicy { CanActivate: false }))
        {
            if (h is WindowHandler { _redirectTime: > 0 } target) PresentWithTime(window.Handle, target._redirectTime);
            else Native.Abi.gtk_window_present(window.Handle);
        }
    }
    static void MapClose(IWindowHandler h, IWindow v, object? _)
    {
        if (GetWindow(h) is not { } window) return;
        // gtk_window_close queues delete-event. A scoped flag would already be
        // gone then, and an owned dialog would close after its owner.
        // Owner-scoped dialogs can coexist, so the one closing need not be Top.
        var modal = (MxuiApplication.SharedApplication?.Windows as WindowManager)?.Modal;
        if (h is WindowHandler handler && (handler._blockedBy is not null ||
            modal?.Top is { } top && (ReferenceEquals(top, v) ||
                v.Owner is { } owner && modal.GetDialogsOwnedBy(owner).Contains(v))))
        {
            if (!handler.CancelClose() && window.LiveHandle != IntPtr.Zero)
                Native.Abi.gtk_widget_destroy(window.Handle);
        }
        else Native.Abi.gtk_window_close(window.Handle);
    }
    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        MapOwner(h, v); // transient-for before mapping, so the window manager places and stacks it on its owner
        WindowLayout.PrepareFirstShow(v);
        if (GetWindow(h) is { } window && Native.Abi.gtk_widget_get_visible(window.Handle) == 0)
        {
            if (v is IWindowActivationPolicy policy)
            {
                if (Native.Abi.gtk_window_get_modal(window.Handle) != 0 && !policy.CanActivate)
                    System.Diagnostics.Debug.WriteLine("A native modal dialog ignores Window.CanActivate.");
                Native.Abi.gtk_window_set_accept_focus(window.Handle, (Native.Abi.gtk_window_get_modal(window.Handle) != 0 || policy.CanActivate) ? 1 : 0);
                var focusOnMap = Native.Abi.gtk_window_get_modal(window.Handle) != 0 || (policy.CanActivate && policy.ShowActivated);
                var wasSuppressed = Native.Abi.gtk_window_get_focus_on_map(window.Handle) == 0;
                Native.Abi.gtk_window_set_focus_on_map(window.Handle, focusOnMap ? 1 : 0);
                if (!focusOnMap || wasSuppressed)
                    UpdateX11FocusTimestamp(GtkPeers.Surface(window), focusOnMap);
            }
            Native.Abi.gtk_widget_show_all(window.Handle);
        }
    }

    // GDK's FocusOnMap setter updates _NET_WM_USER_TIME only when the
    // property changes. Clicks in between Hide and Show can leave a newer time.
    private static void UpdateX11FocusTimestamp(IntPtr surface, bool focusOnMap)
    {
        if (surface == IntPtr.Zero || !System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux) ||
            IsX11Instance(surface, X11WindowType()) == 0) return;
        SetX11UserTime(surface, focusOnMap ? GetX11UserTime(Native.Abi.gdk_window_get_display(surface)) : 0);
    }

    [System.Runtime.InteropServices.DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a")]
    private static extern int IsX11Instance(nint instance, nuint type);
    [System.Runtime.InteropServices.DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_get_type")]
    private static extern nuint X11WindowType();
    [System.Runtime.InteropServices.DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_set_user_time")]
    private static extern void SetX11UserTime(nint window, uint time);
    [System.Runtime.InteropServices.DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_display_get_user_time")]
    private static extern uint GetX11UserTime(nint display);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_get_server_time")]
    private static extern uint GetX11ServerTime(nint window);
    [DllImport("libgtk-3.so.0", EntryPoint = "gtk_window_present_with_time")]
    private static extern void PresentWithTime(nint window, uint time);

    // GTK transient-for: the window stays above its owner and is placed relative to it by the window manager.
    static IntPtr WindowHandle(IViewHandler? handler) =>
        (handler?.PlatformView as PlatformView<Native.Gtk.Window>)?.View?.LiveHandle ?? IntPtr.Zero;

    bool INativeWindowOwner.HasNativeOwner
    {
        get
        {
            var window = WindowHandle(this);
            return window != IntPtr.Zero && Native.Abi.gtk_window_get_transient_for(window) != IntPtr.Zero;
        }
    }

    static void MapOwner(IWindowHandler handler, IWindow view)
    {
        var window = WindowHandle(handler);
        if (window == IntPtr.Zero) return;
        if (view.Owner is not null && NativeWindowOwnership.GetOwner(view) is null) return; // Invalid cycles remain a Core lifecycle concern.
        var owner = WindowHandle(view.Owner?.Handler as ViewHandler);
        if (owner == window) return;
        if (Native.Abi.gtk_window_get_transient_for(window) != owner)
            Native.Abi.gtk_window_set_transient_for(window, owner);
    }
    static void MapHide(IWindowHandler h, IWindow v, object? _)
    {
        if (GetWindow(h) is { } window) Native.Abi.gtk_widget_hide(window.Handle);
    }

    // —— 事件触发 ——
    // 以下回调全部经 VirtualWindow 访问 virtual view（原因见类顶部的安全访问器注释）。
    void Window_ConfigureEvent(IntPtr handle)
    {
        // ⚠️ 本路径在 Windows 上<b>从不触发</b>（实测：真鼠标拖拽跨屏，一次都不发），
        // 它是给 X11 走的 —— 那边 GDK 正常发 configure-event。Windows 的同义实现是
        // 下面的 AttachMoveFilter / SyncPositionFromPlatform（原因与证据见 Gtk3MoveInterop）。
        if (VirtualWindow is not { } v || handle == IntPtr.Zero) return;
        // 平台端窗口位置/尺寸变化回写到 VirtualView
        var ev = Native.Gdk.WindowEvents.Configure(handle);
        if (PlatformWindow is { } w)
        {
            // ⚠️ ConfigureEvent 给的是**应用像素**，而 Core 的 X/Y 是 **DIP** ——
            // 必须过 Dpi.ToDip，与 MapX / MapY 的 "Dpi.PositionToPixel" 严格互逆。
            // 不换算会形成正反馈环：位置变化 → 应用像素写进 DIP 属性 → MapX 再乘一次
            // 缩放因子 → Move 到 factor 倍远 → 又触发一次位置变化 …… 每来一个事件窗口
            // 就往外跳 factor 倍。100% 缩放（factor = 1）恰好无害，这正是它长期潜伏的原因；
            // 一旦缩放 > 1 窗口就会在几次拖动内飞出屏幕，与 WinUI 桥那个已知缺陷同源。
            // (0,0) is a valid position too, not an absent notification.
            SetPositionFromPlatform(v, w, ev.X, ev.Y);
        }
        if (ev.Width != 0 || ev.Height != 0)
        {
            v.OnSizeChanged();
        }
    }

    // —— 窗口位置（Windows 专用）：过滤器发信号 + 查询取坐标 ——
    // 背景：GTK3 在 Windows 上不发 configure-event，于是"窗口被拖到另一块屏"没有任何事件；
    // 而 Core 的 IWindow.CurrentDisplayChanged 是从 OnLocationChanged 派生的。
    // 证据、边界（X11/Wayland/GTK4 各自的情况）全部写在 Gtk3MoveInterop 的类注释里。

    void Window_Realized()
    {
        AttachMoveFilter();
        if (VirtualWindow is IWindowAppId { AppId: { } appId })
        {
            var realized = GtkPeers.Surface(PlatformWindow);
            if (realized != IntPtr.Zero) GtkWaylandAppId.Apply(realized, appId);
        }
        if (PlatformWindow is not { } window || VirtualWindow is not { } view) return;
        AttachFrameClock(window);
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) && MxuiApplication.SharedApplication is { } app)
        {
            _captionTheme ??= new(app, 3, () => GtkPeers.Surface(PlatformWindow));
            _captionTheme.Refresh();
        }
        ApplyFontDpi(window);

        // Width/Height were mapped before realize, when a secondary monitor could
        // only be guessed from GDK geometry. The HWND now supplies its actual DPI.
        int width = Dpi.ToPixel(view.Width, window);
        int height = Dpi.ToPixel(view.Height, window);
        if (width <= 0 || height <= 0 ||
            Native.Gtk.WindowMetrics.DefaultSize(window.Handle) == (width, height)) return;

        // Realized precedes the initial map: correct the initial request here.
        // A later idle Resize replays the original Width/Height after the first
        // frame (and even after a user resize), causing a visible resize/recenter.
        Native.Abi.gtk_window_set_default_size(window.Handle, width, height);
        view.InvalidateLayoutForDensityChange();
    }

    void Window_Unrealized()
    {
        DetachMoveFilter();
        DetachFrameClock();
        // The app theme subscription is only needed while the native surface exists.
        _captionTheme?.Dispose();
        _captionTheme = null;
    }

    void AttachMoveFilter()
    {
        if (!Gtk3MoveInterop.IsSupported) return;   // 非 Windows 走 configure-event（X11）/ 无位置概念（Wayland）
        if (PlatformWindow is not { } window) return;
        var surface = Native.Abi.gtk_widget_get_window(window.Handle);
        if (surface == IntPtr.Zero || _moveFilter?.Surface == surface) return;
        DetachMoveFilter();                        // 换过 Native.Gdk.Window（unrealize→realize）时先摘旧的

        _moveFilter = new Native.Gdk.WindowFilter(surface, OnGdkMessage);

        // 记下装配时的位置当基线：此后只有"真的变了"才上报 —— WM_WINDOWPOSCHANGED 在
        // 改尺寸 / 改层序时也会发，不去重的话这些都会变成假的"位置变化"。
        Native.Gtk.WindowMetrics.Position(window.Handle, out int x, out int y);
        _lastPlatformX = x;
        _lastPlatformY = y;
        _hasPlatformPosition = true;
    }

    void DetachMoveFilter()
    {
        var filter = _moveFilter;
        // 先清字段再碰原生对象：即使下面拿不到窗口，状态也必须已经收敛
        // （DisconnectHandler 是 handler 复用的收口点）。
        _moveFilter = null;
        _positionSyncScheduled = false;
        _moveSizeActive = false;
        _moveSizeEndedPending = false;

        filter?.Dispose();
    }

    void OnGdkMessage(IntPtr xevent)
    {
        if (Gtk3MoveInterop.IsMoveSizeStart(xevent)) _moveSizeActive = true;
        if (Gtk3MoveInterop.IsMoveSizeEnd(xevent))
        {
            _moveSizeActive = false;
            _moveSizeEndedPending = true;
            _densityReassertFailed = false;
        }

        // 过滤器跑在消息泵里，只做"一次结构体读取 + 排一个 idle"：
        // 坐标回写与 Core 通知（会牵动用户代码）全部推到 idle，不在消息派发途中跑。
        if (!_positionSyncScheduled && Gtk3MoveInterop.IsMoveMessage(xevent))
        {
            _positionSyncScheduled = true;
            Native.MainLoop.Idle(() =>
            {
                _positionSyncScheduled = false;
                SyncPositionFromPlatform();
                return false;
            });
        }
    }

    /// <summary>
    /// Windows 上"窗口位置变了"的唯一出口。语义与 <see cref="Window_ConfigureEvent"/>
    /// 的位置分支<b>逐字一致</b>：同一个原生值、同一条 Dpi 换算、同一个
    /// <see cref="IWindow.OnLocationChanged"/>（Core 那边正是靠它派生 CurrentDisplayChanged）。
    /// </summary>
    void SyncPositionFromPlatform()
    {
        if (VirtualWindow is not { } v) return;
        // The idle callback can run after the native window is gone.
        if (PlatformWindow is not { } w || w.LiveHandle == IntPtr.Zero) return;

        // WM_DPICHANGED may leave position unchanged, and GTK's integer scale may
        // stay at 1 on both monitors. Check the HWND density before position dedup.
        var allocation = Native.Gtk.Allocation.Size(w.Handle);
        if (allocation.Width > 0 && allocation.Height > 0)
            TrackScale(w);
        if (_densityReassertPending && !_moveSizeActive) ScheduleDensityReassert(50);
        if (_moveSizeEndedPending)
        {
            _moveSizeEndedPending = false;
            if (!_densityReassertPending) SyncClientSize(v, w);
        }

        Native.Gtk.WindowMetrics.Position(w.Handle, out int x, out int y);
        if (_hasPlatformPosition && x == _lastPlatformX && y == _lastPlatformY) return;
        _lastPlatformX = x;
        _lastPlatformY = y;
        _hasPlatformPosition = true;

        SetPositionFromPlatform(v, w, x, y);
    }

    void SetPositionFromPlatform(IWindow view, GtkWindow window, int x, int y)
    {
        // Native maximization may put the invisible frame outside the work
        // area. Reporting that position must not issue another Move, even if
        // gravity, rounding or a negative coordinate differs from a request.
        var previous = _applyingPlatformPosition;
        _applyingPlatformPosition = true;
        try
        {
            view.X = Dpi.ToDip(x, window);
            view.Y = Dpi.ToDip(y, window);
        }
        finally { _applyingPlatformPosition = previous; }
        view.OnLocationChanged(EventArgs.Empty);
    }

    void Window_WindowStateEvent(IntPtr handle)
    {
        if (VirtualWindow is not { } v || handle == IntPtr.Zero) return;
        // 平台端窗口状态变化（最大化/最小化/还原）回写到 VirtualView
        var state = (Native.Gdk.WindowState)Native.Gdk.WindowEvents.State(handle);
        FullScreenChanged((state & Native.Gdk.WindowState.Fullscreen) != 0, v);
        RefreshTitleBarGeometry();
        if (v.IsFullScreen) return;
        if ((state & Native.Gdk.WindowState.Maximized) != 0)
            v.WindowState = WindowState.Maximized;
        else if ((state & Native.Gdk.WindowState.Iconified) != 0)
            v.WindowState = WindowState.Minimized;
        else
            v.WindowState = WindowState.Normal;
    }
    bool Window_DeleteEvent(IntPtr handle)
    {
        if (_blockedBy is not { } dialog) return CancelClose();
        dialog.Activate();
        return true;
    }

    bool CancelClose()
    {
        if (VirtualWindow is not { } v) return false;
        var a = new WindowClosingEventArgs(isCancelable: true);
        v.OnClosing(a);
        if (a.Cancel)
        {
            return true; // 阻止关闭
        }
        // GDK can destroy a focused window without delivering a final focus-out.
        v.FocusedView?.OnLostFocus(EventArgs.Empty);
        v.OnClosed(EventArgs.Empty);
        return false; // 允许窗口销毁
    }
    void Window_FocusInEvent()
    {
        if (_blockedBy is null) VirtualWindow?.OnActivated(EventArgs.Empty);
        else RedirectFocus();
    }

    private void RedirectFocus()
    {
        Native.MainLoop.Idle(() =>
        {
            if (_blockedBy is { } dialog && PlatformWindow is { } window && Native.Abi.gtk_window_is_active(window.Handle) != 0)
            {
                // Filtered events don't advance the X11 user time. A stale
                // activation request can be ignored by the window manager.
                var surface = GtkPeers.Surface(window);
                if (dialog.Handler is WindowHandler target && surface != IntPtr.Zero &&
                    RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && IsX11Instance(surface, X11WindowType()) != 0)
                {
                    target._redirectTime = GetX11ServerTime(surface);
                    try { dialog.Activate(); }
                    finally { target._redirectTime = 0; }
                }
                else dialog.Activate();
            }
            return false;
        });
    }

    void Window_FocusOutEvent()
    {
        // 窗口失焦 = 本应用再也收不到 key-release：清掉跟踪态，防止"按住某键切走"
        // 之后那个键永远是按下的幽灵态（Wasm 桥的 window blur 是同一处置）。
        KeyboardState.Clear();
        VirtualWindow?.OnDeactivated(EventArgs.Empty);
    }

    /// <summary>
    /// 按键下行（B 通道）。职责只有两件：把 GDK 的键值原样译成 <see cref="MicroSugar.Mxui.Input.Key"/> 上报，
    /// 以及按 Core 的裁决决定要不要让 GTK 继续处理这个键。
    ///
    /// <para>
    /// <b>哪些键到得了这里（诚实边界）</b>：GTK 把按键事件送给"有焦点的那个控件"，
    /// 未被消费的才沿控件链向上冒泡到窗口。所以像 GtkButton 上的 <c>Space</c> / <c>Enter</c>
    /// 会被按钮自己消费（它们触发按钮的 activate），<b>不会</b>冒泡到窗口 ——
    /// 那几个键的语义本来就属于原生控件，框架不需要再路由一遍。
    /// Tab / 方向键 / Esc 这些没被控件消费，会正常到达（Tab 尤其重要：Core 的焦点遍历靠它）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么 <c>RetVal</c> 只有 <c>Handled</c> 时才置 true</b>：GTK 的 <c>RetVal</c>
    /// 语义是"这个事件已被处理"，置 true 会同时掐掉默认处理（焦点导航、快捷键）与继续传播。
    /// 框架没被要求拦的键必须原样交回去，否则会把平台的正常行为一起掐掉。
    /// </para>
    /// </summary>
    bool Window_KeyPressEvent(IntPtr handle)
    {
        // A handled key stops GTK signal emission before this handler is reached.
        // GTK 的自动重复是"再来一次 press"（不像 Win32 在消息里带重复位），
        // 所以 IsRepeat 恒 false —— 如实报"平台给不出"，不猜。
        var key = Native.Gdk.WindowEvents.KeyEvent(handle);
        var e = new KeyEventArgs(
            GtkKeyMap.ToKey(key.Key),
            GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)key.State),
            isRepeat: false);

        KeyboardState.Press(e.Key);
        VirtualWindow?.OnKeyDown(e);
        return e.Handled;
    }

    /// <summary>按键抬起（B 通道）。路由语义与 <see cref="Window_KeyPressEvent"/> 一致，只是没有 Tab 遍历。</summary>
    bool Window_KeyReleaseEvent(IntPtr handle)
    {
        var key = Native.Gdk.WindowEvents.KeyEvent(handle);
        var e = new KeyEventArgs(
            GtkKeyMap.ToKey(key.Key),
            GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)key.State),
            isRepeat: false);

        KeyboardState.Release(e.Key);
        VirtualWindow?.OnKeyUp(e);
        return e.Handled;
    }
    void Window_Show()
    {
        if (VirtualWindow is { } model) MapFullScreen(this, model);
        if (!_loadedRaised)
        {
            _loadedRaised = true;
            VirtualWindow?.OnLoaded();
        }
        VirtualWindow?.OnShown(EventArgs.Empty);

        // 平台就绪（契约见 IPlatformInitialized）：窗口已 map ⇒ 它的全部子控件此时也都
        // 已 realize/map 完毕，平台从此答得出固有尺寸。本机探针实测：这一刻 ①a 已答
        // 70×34，与 Activated 之后逐位相同。**放在 OnShown 之后** —— 契约承诺它比 Shown 更晚。
        ReportPlatformInitialized();
    }

    /// <summary>
    /// 上报一次「平台就绪」：**先让 Core 重测、再报** —— 顺序是契约的一半
    ///（<c>InvalidateMeasure()</c> 会当场跑完一整趟布局，所以处理器里读到的
    /// <c>DesiredSize</c> / <c>LayoutRect</c> 已是新值；先报后测等于事件白报）。
    /// 每窗口只报一次：<c>Mapped</c> 在 Hide/Show 循环里会重复触发。
    /// </summary>
    void ReportPlatformInitialized()
    {
        if (_platformInitializedRaised) return;
        _platformInitializedRaised = true;

        VirtualWindow?.InvalidateMeasure();
        VirtualWindow?.OnPlatformInitialized();
    }
    void Window_Hide()
    {
        CancelShownResize();
        VirtualWindow?.OnHidden(EventArgs.Empty);
    }

    // —— 客户区尺寸回写 + resize 重排入口 ——
    // GTK3 在你这一环境下不走 ConfigureEvent 通知窗口 resize，只走 SizeAllocated
    // （Native.Abi.gtk_widget_get_allocated_width(args.Handle)/Height 就是窗口客户区尺寸；X/Y 永远是 0 —— 该字段是 widget 相对
    // 直接父容器的位置，对 toplevel 无意义）。
    //
    // SizeAllocated is the notification, but Gtk.Window.GetSize supplies the
    // content dimensions: allocation may include client-side decorations.
    void Window_SizeAllocated(IntPtr allocation)
    {
        var v = VirtualWindow;
        if (v is null) return;
        int w = Marshal.ReadInt32(allocation, 2 * sizeof(int));
        int h = Marshal.ReadInt32(allocation, 3 * sizeof(int));
        if (w <= 0 || h <= 0) { v.OnSizeChanged(); return; }

        // per-monitor DPI 的配套：跨屏导致 scale 跳档时 GTK3 不会自己撑大窗口，得补一次。
        TrackScale(PlatformWindow);

        // Render and input must follow the actual client area even during a
        // native resize/DPI transition. The monitor replay target is saved
        // separately; publishing client geometry does not overwrite it.
        if (PlatformWindow is { } window)
        {
            var (clientWidth, clientHeight) = (v.ClientWidth, v.ClientHeight);
            SyncClientSize(v, window);
            // Content frames and surface size requests published by this client-size change
            // call QueueResize from inside the toplevel's size-allocate, which GTK3 silently
            // ignores; the last native resize would keep the previous content allocation.
            // The frame clock re-queues it at the end of this layout phase (see
            // FrameClock_Layout). An unchanged size does not repeat.
            if (v.ClientWidth != clientWidth || v.ClientHeight != clientHeight) QueueContentResize();
        }

        // 窗口渐变的 CSS 里写的是"角度 + 沿途比例"，而角度取决于宽高比 ——
        // 同一个 (0,0)→(1,1) 在方窗与扁窗上是两个角度，所以尺寸一变就得重新生成一次。
        _boxSize = new Size(w, h);
        ApplyBackgroundCss(VirtualWindow, PlatformWindow);

        if ((v.Shape is not null || v.CornerRadius > 0 || WindowInputRegions.GetEffective(v) is not null || v.IsInputTransparent) && PlatformWindow is { } shaped)
            ApplyShapeRegions(shaped);
    }

    static void SyncClientSize(IWindow v, GtkWindow window)
    {
        // GTK documents GetSize as the content size, excluding CSD, and warns
        // that widget Allocation is not interchangeable with Resize/GetSize.
        Native.Gtk.WindowMetrics.Size(window.Handle, out int width, out int height);
        double cw = Dpi.ToDip(width, window);
        double ch = Dpi.ToDip(height, window);
        // A late client title band lives inside GetSize's client rectangle.
        // Native CSD is already excluded by GTK and must not be subtracted again.
        if (v.Handler is WindowHandler { _clientTitleBar: true } titled && (titled._menuBox ?? (Widget?)titled._contentHost) is { } body)
            ch = Math.Max(0, ch - Dpi.ToDip(Native.Abi.gtk_widget_get_margin_top(body.Handle), window));
        if (v.Handler is WindowHandler menuHandler) ch = Math.Max(0, ch - Dpi.ToDip(menuHandler.MenuBandDevice(), window));

        using (WindowLayout.BeginUpdate(v))
        {
            if (Math.Abs(v.ClientWidth - cw) >= 1) v.ClientWidth = cw;
            if (Math.Abs(v.ClientHeight - ch) >= 1) v.ClientHeight = ch;
        }
        v.InvalidateWindowEnvironment();
        // 写入 ClientWidth/Height 后，OnBindablePropertyValueChanged 已经会调 InvalidateMeasure，
        // 这里不再重复触发。
        v.OnSizeChanged();
    }

    /// <summary>
    /// Track GTK and OS density without promoting a transient allocation to the
    /// next window-size target. Reassert only after native moving has ended.
    /// </summary>
    /// <param name="window">Current realized GTK window.</param>
    void TrackScale(GtkWindow? window)
    {
        var surface = window is null ? IntPtr.Zero : Native.Abi.gtk_widget_get_window(window.Handle);
        int scale = surface == IntPtr.Zero ? 0 : Native.Abi.gdk_window_get_scale_factor(surface);
        // 窗口尚未 realize 时拿不到 scale —— 与 MapGetDisplayDensity 同一姿态：不抛、不猜。
        if (scale <= 0) return;
        double osScale = Dpi.OsScaleOf(window);

        if (_lastScale < 0)
        {
            // 首次：只建立基线，不动窗口。
            _lastScale = scale;
            _lastOsScale = osScale;
            _stableLogicalSize = ToDipWindowSize(window!);
            ApplyFontDpi(window!);
            return;
        }

        if (scale == _lastScale && Math.Abs(osScale - _lastOsScale) < 0.001)
        {
            // gtk_window_get_size has the same geometry semantics as Resize;
            // GtkWidget.Allocation may include decorations and must not be saved.
            if (!_densityReassertPending && !_moveSizeActive)
                _stableLogicalSize = ToDipWindowSize(window!);
            return;
        }

        // Keep the last stable size across all intermediate allocations and DPI
        // changes while the user is dragging between monitors.
        if (!_densityReassertPending) _densityTargetLogicalSize = _stableLogicalSize;
        _lastScale = scale;
        _lastOsScale = osScale;
        _densityReassertPending = true;
        _densityReassertScheduled = false;
        _densityReassertFailed = false;
        _densityGeneration++;

        // GTK's integer scale can remain 1 while the Win32 DPI changes.
        Dpi.Invalidate();
        if (!_moveSizeActive) ScheduleDensityReassert(ReassertDelayMs);
    }

    void ScheduleDensityReassert(uint delay)
    {
        if (!_densityReassertPending || _densityReassertScheduled || _densityReassertFailed) return;
        if (PlatformWindow is not { } window || VirtualWindow is null) return;
        var target = _densityTargetLogicalSize;
        if (target.Width <= 0 || target.Height <= 0)
        {
            _densityReassertPending = false;
            return;
        }

        _densityReassertScheduled = true;
        int generation = _densityGeneration;

        Native.MainLoop.Timeout(delay, () =>
        {
            if (generation != _densityGeneration || !ReferenceEquals(PlatformWindow, window)) return false;
            if (_moveSizeActive) { _densityReassertScheduled = false; return false; }

            // Shrink native child requests before resizing the top-level window;
            // otherwise GTK may clamp the request to the previous monitor's size.
            ApplyFontDpi(window);
            VirtualWindow?.InvalidateLayoutForDensityChange();
            // Maximized/fullscreen geometry belongs to the window manager. Asking
            // it to accept a restored-window Resize can never converge and used
            // to leave _densityReassertPending set, suppressing all size updates.
            if (!ShouldResizeForDensity((Native.Gdk.WindowState)Native.Gtk.WindowMetrics.State(window.Handle, (int)Native.Gdk.WindowState.Withdrawn)))
            {
                CompleteDensityChange(window);
                return false;
            }
            int pixelWidth = Dpi.ToPixel(target.Width, window);
            int pixelHeight = Dpi.ToPixel(target.Height, window);
            Native.Abi.gtk_window_resize(window.Handle, pixelWidth, pixelHeight);
            Native.Abi.gtk_widget_queue_draw(window.Handle);

            // Resize is asynchronous. Confirm using GetSize (not Allocation),
            // and never feed an unconfirmed size back into the next DPI transition.
            int attempts = 0;
            Native.MainLoop.Timeout(100, () =>
            {
                if (generation != _densityGeneration || !ReferenceEquals(PlatformWindow, window)) return false;
                if (_moveSizeActive) { _densityReassertScheduled = false; return false; }
                if (!ShouldResizeForDensity((Native.Gdk.WindowState)Native.Gtk.WindowMetrics.State(window.Handle, (int)Native.Gdk.WindowState.Withdrawn)))
                {
                    CompleteDensityChange(window);
                    return false;
                }
                Native.Gtk.WindowMetrics.Size(window.Handle, out int actualWidth, out int actualHeight);
                if (Math.Abs(actualWidth - pixelWidth) <= 2 && Math.Abs(actualHeight - pixelHeight) <= 2)
                {
                    _densityReassertPending = false;
                    _densityReassertScheduled = false;
                    _densityReassertFailed = false;
                    _stableLogicalSize = ToDipWindowSize(window);
                    if (VirtualWindow is { } view)
                    {
                        SyncClientSize(view, window);
                        view.InvalidateLayoutForDensityChange();
                    }
                    Native.Abi.gtk_widget_queue_resize(window.Handle);
                    // The windowless Layout and native children can retain old
                    // pixels after their allocations shrink. Damage the whole
                    // GDK surface, including child windows, after the final
                    // density/layout replay; QueueDraw on GtkWindow alone does
                    // not guarantee that those regions are repainted.
                    InvalidateNativeSurface(window);
                    // QueueResize is asynchronous. Invalidate once more after
                    // GTK has allocated the children at their new pixel frames;
                    // otherwise pixels from the old drawing-area allocation
                    // can survive on the smaller-density monitor.
                    Native.MainLoop.Timeout(50, () =>
                    {
                        if (generation == _densityGeneration &&
                            ReferenceEquals(PlatformWindow, window) &&
                            !_densityReassertPending)
                            InvalidateNativeSurface(window);
                        return false;
                    });
                    return false;
                }

                if (++attempts < 4)
                {
                    Native.Abi.gtk_window_resize(window.Handle, pixelWidth, pixelHeight);
                    return true;
                }

                // Leave the original logical target intact on failure. This
                // avoids the old feedback loop that enlarged every drag.
                // Even a rejected restored-size request must not freeze client
                // layout at the old monitor's density indefinitely.
                CompleteDensityChange(window, updateStableSize: false);
                _densityReassertFailed = true;
                System.Diagnostics.Debug.WriteLine(
                    $"Mxui.GTK DPI resize not accepted: target={pixelWidth}x{pixelHeight}, actual={actualWidth}x{actualHeight}.");
                return false;
            });

            return false;   // 一次性
        });
    }

    internal static bool ShouldResizeForDensity(Native.Gdk.WindowState state)
        => (state & (Native.Gdk.WindowState.Maximized | Native.Gdk.WindowState.Fullscreen |
                     Native.Gdk.WindowState.Iconified | Native.Gdk.WindowState.Withdrawn)) == 0;

    void CompleteDensityChange(GtkWindow window, bool updateStableSize = true)
    {
        _densityReassertPending = _densityReassertScheduled = _densityReassertFailed = false;
        if (updateStableSize) _stableLogicalSize = ToDipWindowSize(window);
        if (VirtualWindow is { } view)
        {
            SyncClientSize(view, window);
            view.InvalidateLayoutForDensityChange();
        }
        Native.Abi.gtk_widget_queue_resize(window.Handle);
        InvalidateNativeSurface(window);
    }

    /// <summary>
    /// GTK 窗口的 GetSize（不含 CSD 的应用像素）→ DIP。
    /// Allocation 可能包含装饰，不可用来保存随后传给 Resize 的尺寸。
    /// </summary>
    static Size ToDipWindowSize(GtkWindow window)
    {
        Native.Gtk.WindowMetrics.Size(window.Handle, out int width, out int height);
        return new Size(Dpi.ToDip(width, window), Dpi.ToDip(height, window));
    }

    static void InvalidateNativeSurface(GtkWindow window)
    {
        var surface = Native.Abi.gtk_widget_get_window(window.Handle);
        if (surface != IntPtr.Zero)
            Native.Gdk.WindowSurface.Invalidate(surface);
        else
            Native.Abi.gtk_widget_queue_draw(window.Handle);
    }

    // GTK's screen-wide font DPI can remain at the startup monitor's value
    // while GetDpiForWindow changes. -gtk-dpi is inherited, so setting it on
    // this window adjusts native descendants without changing another window
    // that may currently be on a different monitor.
    void ApplyFontDpi(GtkWindow window)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        if (Native.StyleContext.TryGet(window.Handle) is not { } context) return;
        int dpi = FontDpiFor(Dpi.FactorOf(window));
        if (dpi == _appliedFontDpi) return;

        var provider = new Native.CssProvider();
        try { provider.LoadFromData(FormattableString.Invariant($"window {{ -gtk-dpi: {dpi}; }}")); }
        catch (InvalidOperationException)
        {
            provider.Dispose();
            return;
        }

        ClearFontDpi();
        context.AddProvider(provider, StyleProviderPriority.Application);
        _fontDpiProvider = provider;
        _appliedFontDpi = dpi;
    }

    internal static int FontDpiFor(double logicalToGtkScale)
        => (int)Math.Round(96 * logicalToGtkScale);

    void ClearFontDpi()
    {
        var provider = _fontDpiProvider;
        _fontDpiProvider = null;
        _appliedFontDpi = 0;
        provider?.Dispose(); // Releases the installation context even after native destroy.
    }

    // B 方案已去掉 ScrolledWindow 中间层，原本在 MapContent 末尾的 AttachScroller /
    // DetachScroller / OnScrollerAdjustmentChanged / UpdateClientSizeFromScroller 全部作废。
    // 客户区回写由 Window_SizeAllocated 承担（见该方法上方的注释）。

    // —— 窗口表面：Background（填充语义）与 Backdrop（合成语义）的唯一出口 ——
    //
    // 背景<color>不再</color>是本窗口自己的映射 —— 它已收敛到 IView.Background，
    // 由框架侧的 ViewHandler.ViewMapper 统一分发（见 ViewHandler.MapBackground）。
    // 本类只需要声明「我能画背景」（实现 IBackgroundSetter），
    // 于是同一个映射方法既服务于窗口、也服务于任意容器。
    //
    // Backdrop 仍由 IWindow 专属映射驱动：它是"窗口材质"意图，不是元素的填充色。
    // 但两者最终都落到同一张 CSS 上，所以共用 ApplyBackgroundCss 这一个出口。
    //
    // 本平台支持哪些形态：
    //   SolidColorBrush      → background-color
    //   LinearGradientBrush  → background-image: linear-gradient(...)
    //   ImageBrush           → background-image: url("file:///...")（仅 Path 来源，见 CssImageText）
    //   其余                 → 降级为不干预
    //
    // GTK 的窗口是少数几个"窗口 CSS 不需要打补丁"的地方：GtkWindow 的 CSS 名确实就是
    // window，且顶层背景由 GTK 自己经 GdkWindow 画出来 ——
    // 不像自研容器那样要 .brush-host class + OnDrawn（见 GTK PanelHandler 的长注释）。
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyBackgroundCss(VirtualWindow, PlatformWindow);
    }

    // 框架侧设过来的填充。null = 不干预。
    Brush? _background;

    // 最近一次布局给出的窗口客户区尺寸。渐变需要它才能算角度 ——
    // 属性变更与布局完成是两个时刻，属性先到、尺寸后到，所以必须能"等尺寸来了再算一次"。
    Size _boxSize;

    // —— per-monitor DPI 的配套状态（详见 TrackScale 的注释）——
    // 最近一次看到的 Gdk 缩放因子；-1 = 尚未建立基线。
    int _lastScale = -1;
    double _lastOsScale = -1;
    bool _densityReassertPending;
    bool _densityReassertScheduled;
    bool _densityReassertFailed;
    bool _moveSizeActive;
    bool _moveSizeEndedPending;
    int _densityGeneration;

    // scale 稳定时看到的客户区尺寸（GTK 逻辑单位）。
    // 跨屏 scale 跳档后要拿它把窗口重新撑回原来的逻辑尺寸。
    Size _stableLogicalSize;
    bool _contentResizePending;
    IntPtr _frameClock;
    Native.Gdk.WidgetSignal? _frameClockLayout;

    // GDK repeats the layout phase while a handler requests it again, and paints only
    // afterwards. Re-queueing here, after GTK's own allocation pass, gives the content its
    // new allocation before this frame is painted; an idle source would run after the paint
    // and present one frame of the previous content size.
    void AttachFrameClock(GtkWindow window)
    {
        var clock = Native.Abi.gtk_widget_get_frame_clock(window.Handle);
        if (clock == _frameClock) return;
        DetachFrameClock();
        if (clock == IntPtr.Zero) return;
        _frameClockLayout = new(clock, "layout", FrameClock_Layout);
        // Unrealize drops the surface that owns the clock before the handler is notified.
        _frameClock = Native.Abi.g_object_ref(clock);
        if (_contentResizePending) QueueContentResize();
    }

    void QueueContentResize()
    {
        _contentResizePending = true;
        // GTK also allocates outside the frame clock, for example while the window is first
        // shown. Request the phase so the pending allocation never waits for another change.
        if (_frameClock != IntPtr.Zero)
            Native.Abi.gdk_frame_clock_request_phase(_frameClock, (int)Native.Gdk.FrameClockPhase.Layout);
    }

    void DetachFrameClock()
    {
        if (_frameClock != IntPtr.Zero)
        {
            _frameClockLayout?.Disconnect(_frameClock);
            Native.Abi.g_object_unref(_frameClock);
        }
        _frameClock = IntPtr.Zero;
        _frameClockLayout = null;
    }

    void FrameClock_Layout()
    {
        if (!_contentResizePending) return;
        _contentResizePending = false;
        // Frames that Core changed during GTK's allocation never reached the children. The overlay between
        // the window and the hosts has already been allocated, so resizing the window alone stops there.
        ReplayFrames(_titleBarHost);
        ReplayFrames(_contentHost);
        if (_titleOverlay is { } overlay) Native.Abi.gtk_widget_queue_resize(overlay.Handle);
        if (PlatformWindow is { } window && Native.Abi.gtk_widget_get_realized(window.Handle) != 0)
            Native.Abi.gtk_widget_queue_resize(window.Handle);
    }
    static void ReplayFrames(Layout? host)
    { if (host is not null && Native.Abi.gtk_widget_get_mapped(host.Handle) != 0) host.OnSizeAllocated(); }
    Size _densityTargetLogicalSize;

    // 补尺寸的延时时长。实测 200ms 足以等 GTK 自己那趟重排落定；
    // 同步补会被它覆盖（这正是第一版补偿方案失败的原因）。
    const uint ReassertDelayMs = 200;

    // 已应用的那段 CSS。尺寸变化会走到重算逻辑，而重挂 provider 需要重新解析一遍 CSS ——
    // 内容没变就整段跳过。
    string? _appliedCss;

    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyBackgroundCss(v, handler.PlatformWindow);
    }

    /// <summary>
    /// 按当前填充 / Backdrop / 客户区尺寸重新生成窗口 CSS 并应用。
    /// 填充与材质共用同一张样式表：GTK3 的 provider 是「插入」而非「替换」，同优先级下后加入者优先，
    /// 两个来源各挂一份的话最终哪条生效取决于映射顺序（原实现即如此）。
    ///
    /// <para>
    /// 优先级：显式设了填充就以填充为准；没设时看 Backdrop。
    /// 这与"元素背景"和"窗口材质"的直觉一致 —— 用户明确要的颜色应当压过材质效果。
    /// 注意降级路径也遵守这条：设了本平台画不出的形态时不会掉头去执行材质的透明意图，
    /// 只是那份填充画不出来而已。
    /// </para>
    ///
    /// <para>
    /// <b>渐变的角度依赖窗口的宽高比</b>，所以窗口被拖拽缩放时必须重算 CSS ——
    /// 挂载点是既有的 <see cref="Window_SizeAllocated"/>。
    /// 这与 WinUI / iOS / macOS 那种"把相对坐标交给平台自己解析"的写法不同：
    /// CSS 这条路必须由我们重新生成样式串。
    /// </para>
    /// </summary>
    void ApplyBackgroundCss(IWindow? virtualView, GtkWindow? window)
    {
        if (window is null) return;

        string? css = null;

        switch (_background)
        {
            case SolidColorBrush solid:
                // 用 Invariant 拼接：CSS 里的小数点必须是 '.'，不能跟随当前区域设置。
                css = FormattableString.Invariant(
                    $"window {{ background-color: {CssGradientText.ToCssColor(solid.Color)}; background-image: none; }}");
                break;

            case LinearGradientBrush gradient:
                // 渐变在 CSS 里是 background-image，不是 background-color。
                // 同时把底色清成 transparent：否则主题给窗口的底色会透过带 alpha 的色标显出来，
                // 表现为"渐变的淡出部分发灰"这种很难查的偏差。
                css = FormattableString.Invariant(
                    $"window {{ background-color: transparent; background-image: {CssGradientText.ToCssGradient(gradient, _boxSize)}; }}");
                break;

            case ImageBrush image:
                // 贴图：复用共享的声明串（与容器那条路是同一份文本，因此两边样式不会漂移），
                // 外面套上 window 选择器。
                // 返回 null = 连 URL 都拼不出来（无路径、字节读不出、临时目录不可写）→ css 保持 null = 不干预。
                // 内存态来源会先落临时文件再走 file:///；那个文件不能在这里删（首帧之前删 = 静默不画，实测）。
                string? imageDeclarations = CssImageText.ToGtkBackground(image);
                if (imageDeclarations is not null)
                {
                    css = FormattableString.Invariant($"window {{ {imageDeclarations} }}");
                }
                break;
        }

        // 没有显式填充时才考虑材质。GTK3 没有 Mica / Acrylic 这类合成器材质接口，
        // Backdrop 能落地的只有 Transparent。
        // background-image: none 必须与透明底色成对写：Adwaita 会给窗口画装饰性
        // 底图，只清 background-color 时底图仍盖在上面 —— 与 WASM 侧"两条成对写"
        // 是同一条规则。
        if (css is null && _background is null && virtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            css = "window { background-color: transparent; background-image: none; } window decoration { background: transparent; box-shadow: none; }";
        }

        if (css == _appliedCss) return;
        _appliedCss = css;

        // 其他材质类型：GTK 无对应实现，保持默认外观。
        ApplyCss(window, css);
    }

    /// <summary>
    /// 把一段 CSS 应用到指定窗口；css 为 null 表示撤下之前应用的样式。
    /// </summary>
    /// <remarks>
    /// gtk_style_context_add_provider 只做插入：它会 g_object_ref 保存 provider（见
    /// gtkstylecascade.c 的 _gtk_style_cascade_add_provider），但不会替换同优先级的既有 provider。
    /// 因此每次映射都新挂一个会让 cascade 单调增长、旧样式一直留在表里。
    /// 这里由 Handler 持有当前 provider，重挂前先 RemoveProvider 再 Dispose。
    /// </remarks>
    void ApplyCss(GtkWindow? window, string? css)
    {
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
        if (css is null || css.Length == 0 || window is null || Native.StyleContext.TryGet(window.Handle) is not { } context) return;

        var provider = new Native.CssProvider();
        provider.LoadFromData(css);
        context.AddProvider(provider, StyleProviderPriority.Application);
        _backgroundProvider = provider;
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        // GTK 仅支持 Transparent，其余材质不支持。
        // Transparent 的真伪取决于 RGBA 视觉（= 有没有合成器在跑）：
        // 32bit 视觉没拿到时 CSS 的 transparent 得到的是黑底不是透明 —— 如实报
        // false，让调用方降级，而不是虚报一个"看起来没效果"的能力。
        bool supported = q.Kind switch
        {
            WindowBackdropKind.None => true,
            WindowBackdropKind.Solid => true,
            WindowBackdropKind.Transparent => h is WindowHandler handler && handler._rgbaSurface && Native.Abi.gdk_screen_is_composited(Native.Abi.gdk_screen_get_default()) != 0,
            _ => false
        };
        q.TrySetResult(supported);
    }

    // —— 输入命中（桌面挂件骨架 ①）——

    // —— 输入命中 + 窗口形状：输入 region 的唯一出口 ——

    /// <summary>
    /// 点击穿透：GTK3 用 <c>gtk_widget_input_shape_combine_region()</c> ——
    /// 传入一个<b>空的</b> <c>cairo_region_t</c> 表示"输入区域为空"，即整窗不吃输入。
    ///
    /// <para>
    /// <b>注意 <c>null</c> 与"空 region"是相反的两件事</b>：
    /// 传 <c>null</c> 的语义是"取消自定义输入形状、恢复默认（整个窗口都吃输入）"；
    /// 要"完全穿透"必须传一个真正空的 region。这正是本方法的关键点。
    /// </para>
    ///
    /// <para>
    /// 输入区域能力取决于当前 GDK Display，使用 SupportsInputShapes 查询。
    /// 不把视觉 Shape 的 X11 限制当作所有后端输入区域的统一结论。
    /// </para>
    ///
    /// <para>
    /// <b>实际的写入不在这里</b>：输入 region 有两个写入方（IsInputTransparent 与
    /// CornerRadius），各写各的会互相覆盖 —— 后写的赢。所以这里只转发到
    /// <see cref="ApplyShapeRegions"/>，由它按优先级合成（穿透永远赢，见其注释）。
    /// </para>
    /// </summary>
    static void MapInputTransparent(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null && handler.PlatformWindow is { } w)
            handler.ApplyShapeRegions(w);
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    /// <summary>
    /// 圆角 → 圆角矩形 region，<b>视觉与输入一起裁</b> —— 这是本平台与 macOS
    /// （只裁视觉）的关键区别，也是 region 路线相对"内容层画圆角"的核心优势：
    /// 命中区域自动跟随轮廓，圆角外的点击直接穿到下方窗口。
    ///
    /// <para>
    /// <b>代价（region 路线的固有属性）</b>：region 是布尔几何，<b>硬边无抗锯齿</b>，
    /// 圆弧只能用条带逼近；半径取整到像素。想要 AA 的圆角，走
    /// "Backdrop = Transparent + 内容层画圆角"的逐像素路线（应用层组合）。
    /// </para>
    ///
    /// <para>
    /// <b>能力边界与输入穿透相同</b>：X11 专属，Wayland 下静默失效（见
    /// <see cref="MapInputTransparent"/> 的实测注释）。
    /// </para>
    /// </summary>
    static void MapCornerRadius(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null && handler.PlatformWindow is { } w)
            handler.ApplyShapeRegions(w);
    }

    // —— 窗口形状（异形窗口 ②：自由形状）——

    /// <summary>
    /// 自由形状 → 并集 region，<b>视觉与输入一起裁</b>（与圆角同一机制，见
    /// <see cref="MapCornerRadius"/> 的优势/代价注释 —— 硬边无 AA、X11 专属）。
    /// 轮廓来源的优先级（Shape 压过 CornerRadius）与穿透的硬规则都在
    /// <see cref="ApplyShapeRegions"/> 里合成。
    /// </summary>
    static void MapShape(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null && handler.PlatformWindow is { } w)
            handler.ApplyShapeRegions(w);
    }

    /// <summary>
    /// 视觉与输入两个 region 的统一出口。轮廓来源按优先级：<b>Shape（自由形状并集）
    /// 压过 CornerRadius（圆角矩形）</b> —— 见 IWindow.Shape 的关系注释：同时设置时
    /// 形状表达交给 Shape，圆角只剩"对不支持 Region 的平台兜底"的语义。
    /// 输入 region 的优先级是硬规则：<b>穿透（空 region）永远赢</b> —— 它是更强的
    /// 显式意图；其次轮廓；最后恢复默认。视觉 region 只由轮廓驱动（穿透是命中概念，
    /// 不影响外观）。轮廓 region 只构建一次，视觉与输入共用同一份（GDK 两侧各自拷贝）。
    /// </summary>
    void ApplyShapeRegions(GtkWindow window)
    {
        var v = VirtualWindow;
        if (v is null) return;

        Native.Cairo.Region? outline = null;
        try
        {
            // 尺寸未知（Allocation 为 0）时轮廓构建返回 null —— 等 SizeAllocated 重放。
            if (v.Shape is { } shape)
                outline = TryBuildShapeRegion(window, shape);
            else if (v.CornerRadius > 0 && TryBuildRoundedRegion(window, v.CornerRadius, out var rounded))
                outline = rounded;

            if (v.IsInputTransparent)
            {
                // 穿透赢过一切：输入区域清空（真正的空 region，不是 null —— 见
                // MapInputTransparent 的注释）。视觉不受影响，轮廓照裁。
                using var empty = new Native.Cairo.Region();
                Native.Abi.gtk_widget_input_shape_combine_region(window.Handle, empty.Handle);
            }
            else if (WindowInputRegions.GetEffective(v) is { } input && Native.Gtk.Allocation.Size(window.Handle) is { Width: > 0, Height: > 0 } windowSize)
            {
                var client = new Rect(0, 0, windowSize.Width, windowSize.Height);
                if (_contentHost is { } host && Native.Gtk.Allocation.Size(host.Handle) is { Width: > 0, Height: > 0 } hostSize &&
                    Native.Gtk.Allocation.Translate(host.Handle, window.Handle, 0, 0, out var x, out var y))
                    client = new Rect(x, y, hostSize.Width, hostSize.Height);
                var rectangles = input.GetRectangles((int)client.Width, (int)client.Height)
                    .Select(r => new Native.Cairo.RectangleInt { X = (int)(r.X + client.X), Y = (int)(r.Y + client.Y), Width = (int)r.Width, Height = (int)r.Height }).ToList();
                if (v.WindowStyle != WindowStyle.None || v.TitleBarContent is not null)
                {
                    void Append(int x0, int y0, int width, int height)
                    { if (width > 0 && height > 0) rectangles.Add(new Native.Cairo.RectangleInt { X = x0, Y = y0, Width = width, Height = height }); }
                    Append(0, 0, windowSize.Width, (int)client.Y);
                    Append(0, (int)client.Bottom, windowSize.Width, windowSize.Height - (int)client.Bottom);
                    Append(0, (int)client.Y, (int)client.X, (int)client.Height);
                    Append((int)client.Right, (int)client.Y, windowSize.Width - (int)client.Right, (int)client.Height);
                }
                using var region = new Native.Cairo.Region(rectangles.ToArray());
                Native.Abi.gtk_widget_input_shape_combine_region(window.Handle, region.Handle);
            }            else if (outline is not null)
            {
                Native.Abi.gtk_widget_input_shape_combine_region(window.Handle, outline.Handle);
            }
            else
            {
                // 恢复默认：传 null 才是正确语义（不是传空 region）。
                Native.Abi.gtk_widget_input_shape_combine_region(window.Handle, IntPtr.Zero);
            }

            if (outline is not null)
                Gtk3RegionInterop.ShapeCombineRegion(window.Handle, outline.Handle);
            else
                Gtk3RegionInterop.ShapeCombineRegion(window.Handle, 0);
        }
        finally
        {
            outline?.Dispose();
        }
    }

    /// <summary>
    /// 把 <see cref="WindowShape"/> 并集编译为 cairo region —— 相对坐标按当前
    /// Allocation 投影成窗口像素，逐个基本形状建 region 后 <c>Union</c>
    /// （cairo region 的并集是原生操作；条带并集不依赖缠绕方向，Core 侧的
    /// nonzero 规范在这里用不上也不碍事）。椭圆与多边形用 1px 水平条带逼近 ——
    /// region 无 AA，这是几何上限；条带在行中心 y+0.5 处采样，避免整行偏移。
    ///
    /// <para>
    /// 窗口尚未分配尺寸、或全部基本形状都退化（围不出面积）时返回 <c>null</c>：
    /// 前者等 SizeAllocated 重放，后者视为无效轮廓 —— <b>绝不能返回空 region</b>，
    /// 那会把窗口整个裁没（不可见也不可点），比"没形状"糟糕得多。
    /// </para>
    /// </summary>
    static Native.Cairo.Region? TryBuildShapeRegion(GtkWindow window, WindowShape shape)
    {
        var (w, h) = Native.Gtk.Allocation.Size(window.Handle);
        if (w <= 0 || h <= 0) return null;

        using var result = new Native.Cairo.Region();
        foreach (var primitive in shape.Primitives)
        {
            using var part = PrimitiveRegion(primitive, w, h);
            if (part is null) continue;
            result.Union(part);
        }

        if (result.NumRectangles == 0) return null;   // 全退化：宁可没形状，不要空 region
        return result.Copy();   // result 由 using 持有，交出所有权用拷贝
    }

    // 相对坐标 → 窗口像素。所有投影走这一个函数，规则只有一份。
    static double Proj(double relative, int span) => relative * span;

    /// <summary>单个基本形状 → region。退化为零面积时返回 null（并集里跳过它）。</summary>
    static Native.Cairo.Region? PrimitiveRegion(WindowShapePrimitive primitive, int w, int h)
    {
        switch (primitive)
        {
            case WindowShapeRectangle rect:
            {
                int x0 = (int)Math.Round(Proj(rect.Bounds.X, w));
                int y0 = (int)Math.Round(Proj(rect.Bounds.Y, h));
                int x1 = (int)Math.Round(Proj(rect.Bounds.Right, w));
                int y1 = (int)Math.Round(Proj(rect.Bounds.Bottom, h));
                if (x1 - x0 <= 0 || y1 - y0 <= 0) return null;
                return new Native.Cairo.Region(new[]
                {
                    new Native.Cairo.RectangleInt { X = x0, Y = y0, Width = x1 - x0, Height = y1 - y0 },
                });
            }

            case WindowShapeEllipse ellipse:
            {
                double cx = Proj(ellipse.Center.X, w), cy = Proj(ellipse.Center.Y, h);
                double rx = Proj(ellipse.RadiusX, w), ry = Proj(ellipse.RadiusY, h);
                if (rx <= 0 || ry <= 0) return null;

                var strips = new List<Native.Cairo.RectangleInt>();
                for (int y = 0; y < h; y++)
                {
                    double dy = (y + 0.5 - cy) / ry;
                    if (dy <= -1 || dy >= 1) continue;
                    double half = rx * Math.Sqrt(1 - dy * dy);
                    int x0 = (int)Math.Round(cx - half);
                    int x1 = (int)Math.Round(cx + half);
                    if (x1 - x0 <= 0) continue;
                    strips.Add(new Native.Cairo.RectangleInt { X = x0, Y = y, Width = x1 - x0, Height = 1 });
                }
                if (strips.Count == 0) return null;
                return new Native.Cairo.Region(strips.ToArray());
            }

            case WindowShapePolygon polygon:
            {
                // 扫描线 even-odd 填充：对每行的行中心做水平线，收集与各边的交点、
                // 排序后两两配对成区间。even-odd 对简单多边形结果正确，自相交多边形
                // 也有一致的定义（奇偶规则），且不依赖缠绕方向。
                var pts = new (double X, double Y)[polygon.Points.Count];
                for (int i = 0; i < pts.Length; i++)
                {
                    pts[i] = (Proj(polygon.Points[i].X, w), Proj(polygon.Points[i].Y, h));
                }

                var strips = new List<Native.Cairo.RectangleInt>();
                var xs = new List<double>();
                for (int y = 0; y < h; y++)
                {
                    double sy = y + 0.5;
                    xs.Clear();
                    for (int i = 0; i < pts.Length; i++)
                    {
                        var (ax, ay) = pts[i];
                        var (bx, by) = pts[(i + 1) % pts.Length];
                        // 半开区间避免顶点被相邻两条边重复计入（交点数翻倍 → 配对错位）。
                        if ((ay <= sy && by > sy) || (by <= sy && ay > sy))
                            xs.Add(ax + (sy - ay) * (bx - ax) / (by - ay));
                    }
                    if (xs.Count < 2) continue;
                    xs.Sort();
                    for (int i = 0; i + 1 < xs.Count; i += 2)
                    {
                        int x0 = (int)Math.Round(xs[i]);
                        int x1 = (int)Math.Round(xs[i + 1]);
                        if (x1 - x0 <= 0) continue;
                        strips.Add(new Native.Cairo.RectangleInt { X = x0, Y = y, Width = x1 - x0, Height = 1 });
                    }
                }
                if (strips.Count == 0) return null;
                return new Native.Cairo.Region(strips.ToArray());
            }

            default:
                return null;   // 认不出的形状（新版本 Core）按退化处理，不抛
        }
    }

    /// <summary>
    /// 用 1px 水平条带拼成圆角矩形 region —— region 无 AA，条带越密边缘越接近圆弧，
    /// 1px 已是几何上限。半径向下取整并被夹在 min(w,h)/2 内，避免小窗口上圆角互相穿透。
    /// 窗口尚未分配尺寸（Allocation 为 0）时返回 false —— SizeAllocated 之后会重放。
    /// Native.Cairo.RectangleInt 是公开字段的结构体（无构造函数），Region 有整段数组构造，
    /// 一次 native 调用建完，比逐条 Union 少一圈封送。
    /// </summary>
    static bool TryBuildRoundedRegion(GtkWindow window, double radius, out Native.Cairo.Region region)
    {
        // 失败路径不建任何原生对象（cairo_region_t 是要 Dispose 的原生资源）：
        // 调用方只在返回 true 时才读 region。
        region = null!;

        var (w, h) = Native.Gtk.Allocation.Size(window.Handle);
        if (w <= 0 || h <= 0) return false;

        int r = (int)Math.Round(Math.Min(radius, Math.Min(w, h) / 2d));
        if (r <= 0) return false;   // 有效半径为 0 = 不需要形状，交给调用方的默认分支

        // 条带数有上界（2 + 2r），直接算容量省得 List 扩容。
        var rects = new List<Native.Cairo.RectangleInt>(2 + 2 * r);

        // 中间横带（y ∈ [r, h-r)）：全宽，不含任何圆角。
        rects.Add(new Native.Cairo.RectangleInt { X = 0, Y = r, Width = w, Height = h - 2 * r });

        // 上下圆角带：逐行按圆弧算左右内缩。圆心在 (r, r)，行 y=i 的半弦长
        // sqrt(r² - (r-y-0.5)²)，内缩 dx = r - 半弦。1px 条带逼近是硬边 region
        // 能拿到的最圆结果。
        for (int i = 0; i < r; i++)
        {
            double dy = r - (i + 0.5);
            int dx = (int)Math.Round(r - Math.Sqrt(r * (double)r - dy * dy));
            if (dx <= 0) continue;

            int width = Math.Max(1, w - 2 * dx);
            rects.Add(new Native.Cairo.RectangleInt { X = dx, Y = i, Width = width, Height = 1 });
            rects.Add(new Native.Cairo.RectangleInt { X = dx, Y = h - 1 - i, Width = width, Height = 1 });
        }

        region = new Native.Cairo.Region(rects.ToArray());
        return true;
    }

    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        var display = GetWindow(h) is { } window ? Native.Abi.gtk_widget_get_display(window.Handle) : IntPtr.Zero;
        var inputShapes = display != IntPtr.Zero && Native.Abi.gdk_display_supports_input_shapes(display) != 0;
        var supportsRegion = inputShapes && Native.Abi.gdk_display_supports_shapes(display) != 0;
        q.TrySetResult(q.Kind == WindowShapeKind.InputRegion ? inputShapes :
            q.Kind is WindowShapeKind.RoundedCorners or WindowShapeKind.Region && supportsRegion);
    }

    // —— 自定义标题栏（模型 B：标题带由 Core 布局，系统按钮保留）——
    //
    // 本平台的落地通路（CSD，全版本可用）：
    //   Gtk.HeaderBar 挂到 GtkWindow.Titlebar     窗口切到客户端装饰，headerbar 画在内容之上；
    //   HeaderBar.CustomTitle = Layout 帧宿主      标题带区交给 Core 布局（gtkheaderbar.c 对
    //                                             custom title 的分配：高度拿满整条 bar，
    //                                             hexpand 时吃满两侧按钮之间的全部宽度，
    //                                             只需把 setter 强制的 valign CENTER 改回 FILL）；
    //   ShowCloseButton                            系统关闭按钮由 headerbar 绘制与命中，框架不触碰。
    //
    // 结构上不需要包裹层：GTK 的 titlebar 与 window.Child 是两条独立通道，
    // 内容根原地不动（MapContent 照旧），只有客户区回写需要扣掉标题带高度。
    //
    // 拖拽：headerbar 自带整条 bar 的拖拽语义，带内的交互控件（按钮等）各自消费
    // button-press 后仍正常收点击 —— 与 WinUI SetTitleBar / macOS mouseDownCanMoveWindow
    // 的分工一致。Maximize/Minimize 按钮按主题的 button-layout 默认布局出现。

    /// <summary>CSD 标题栏。null = 自定义标题栏未启用。</summary>
    Native.Gtk.Widget? _headerBar;

    /// <summary>标题带宿主（GTK3 的帧宿主，作为 headerbar 的 custom title）。</summary>
    Layout? _titleBarHost;

    static void MapTitleBarOptions(IWindowHandler h, IWindow v)
    {
        MapWindowStyle(h, v);
        MapTitleBarContent(h, v);
        if (h is WindowHandler handler) { handler.RefreshTitleBarOptions(v); handler.RefreshTitleBarGeometry(); }
    }

    void RefreshTitleBarOptions(IWindow model)
    {
        if (_headerBar is not { } bar) return;
        Native.Gtk.WidgetLayout.Height(bar.Handle, model.TitleBarContent is not null && model.RequestedTitleBarHeight > 0 ? Dpi.ToPixel(model.RequestedTitleBarHeight, bar) : -1);
        var visible = WindowTitleBarPolicy.NativeVisible(model);
        var parts = new List<string>();
        if ((visible & WindowCaptionButtons.Minimize) != 0) parts.Add("minimize");
        if ((visible & WindowCaptionButtons.Maximize) != 0) parts.Add("maximize");
        if ((visible & WindowCaptionButtons.Close) != 0) parts.Add("close");
        var layout = ":" + string.Join(",", parts);
        Native.Gtk.HeaderBar.SetDecoration(bar.Handle, layout);
        Native.Abi.gtk_header_bar_set_show_close_button(bar.Handle, visible != WindowCaptionButtons.None ? 1 : 0);
        var enabled = WindowTitleBarPolicy.Enabled(model);
        void Visit(IntPtr widget)
        {
            if (widget == _titleBarHost?.Handle) return;
            if (Native.Abi.g_type_check_instance_is_a(widget, Native.Abi.gtk_button_get_type()) != 0 && Native.StyleContext.TryGet(widget) is { } style && style.HasClass("titlebutton"))
            {
                var role = style.HasClass("close") ? WindowCaptionButtons.Close :
                    style.HasClass("minimize") ? WindowCaptionButtons.Minimize :
                    style.HasClass("maximize") ? WindowCaptionButtons.Maximize : WindowCaptionButtons.None;
                if (role != WindowCaptionButtons.None) Native.Abi.gtk_widget_set_sensitive(widget, (enabled & role) != 0 ? 1 : 0);
            }
            if (Native.Abi.g_type_check_instance_is_a(widget, Native.Abi.gtk_container_get_type()) != 0)
                Native.Gtk.ContainerChildren.Visit(widget, Visit);
        }
        Visit(bar.Handle);
    }

    static void MapTitleBarContent(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler) return;
        var w = GetWindow(h);
        if (w is null || v is null) return;

        if (v.TitleBarContent is null) handler.RemoveTitleBar(w, v);
        else handler.ApplyTitleBar(w, v);
    }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not TitleBarSupportRequest q) return;
        // gtk_window_set_titlebar（CSD）是 GTK 3.10+ 的正式 API，全版本可用。
        q.TrySetResult(true);
    }

    /// <summary>
    /// 装配自定义标题栏。幂等 —— 已装配时只做标题带内容的换绑。
    /// </summary>
    void ApplyTitleBar(GtkWindow w, IWindow v)
    {
        if (_headerBar is null)
        {
            _clientTitleBar = Native.Abi.gtk_widget_get_realized(w.Handle) != 0;
            var header = new Native.Gtk.HeaderBar();
            Native.Abi.gtk_header_bar_set_show_close_button(header.Handle, 1);
            // The existing layout, DPI and caption traversal share one widget peer.
            var bar = header;
            bar.Connect("destroy", bar.Dispose, GtkPeers.Report);
            // Core arranges the title inside GTK's size-allocate, where GTK drops the resize
            // request. Replay the changed frame in this frame's layout phase instead.
            var host = new Layout { ChildFrameChanged = QueueContentResize };
            Native.Abi.gtk_widget_set_hexpand(host.Handle, 1);
            _headerBar = bar;
            _titleBarHost = host;
            Native.Abi.gtk_header_bar_set_custom_title(bar.Handle, host.Handle);
            // GTK resets the custom title to CENTER in the setter.
            Native.Abi.gtk_widget_set_valign(host.Handle, (int)Native.Gtk.Align.Fill);

            // 订阅 headerbar 自身的分配：标题带高度只能在这里拿到实测值
            //（窗口 allocation 含它，但反推需要知道 bar 的自然高度 —— 直接问它最准）。
            _headerAllocated = new(bar.Handle, _ => RefreshTitleBarGeometry());

            var slot = _titleBarSlot = new Native.Gtk.Box(true, 0);
            slot.Connect("destroy", slot.Dispose, GtkPeers.Report);
            Native.Abi.gtk_box_pack_start(slot.Handle, bar.Handle, 1, 1, 0); if (!_clientTitleBar) Native.Abi.gtk_window_set_titlebar(w.Handle, slot.Handle);
        }

        SyncTitleBarOverlay(w, v);
        if (_headerBar is { } activeBar && _titleBarHost is { } activeHost && Native.Abi.gtk_header_bar_get_custom_title(activeBar.Handle) != activeHost.Handle)
        { Native.Abi.gtk_header_bar_set_custom_title(activeBar.Handle, activeHost.Handle); Native.Abi.gtk_widget_set_valign(activeHost.Handle, (int)Native.Gtk.Align.Fill); }
        RefreshTitleBarOptions(v);
        if (v.TitleBarContent?.Handler?.PlatformView?.View is Widget titleUi && _titleBarHost is { } barHost)
        {
            // 与 MapContent 同一条惯例：GTK3 的 Remove 语义不安全，已挂对就什么都不做。
            Native.Gtk.ContainerChildren.RemoveExcept(barHost.Handle, titleUi.Handle);
            if (Native.Abi.gtk_widget_get_parent(titleUi.Handle) != barHost.Handle)
            {
                Native.Abi.gtk_container_add(barHost.Handle, titleUi.Handle);
                // Like MapContent, a title added after Show needs its initial frame and visibility.
                if (v.TitleBarContent is IView title)
                {
                    barHost.SetChildFrame(titleUi, title.LayoutRect);
                    title.InvalidateArrange();
                }
                Native.Abi.gtk_widget_show_all(barHost.Handle);
            }
        }
    }

    /// <summary>
    /// 摘下自定义内容并恢复原生 HeaderBar，保留已显示窗口的 CSD 槽位。
    /// 标题带内容与内容根都属于用户的视图树，只摘引用、不销毁。
    /// </summary>
    void RemoveTitleBar(GtkWindow w, IWindow v)
    {
        if (_headerBar is not { } bar) return;

        // Retain the native CSD slot: replacing GtkWindow.titlebar on a mapped
        // window is not portable. Restore a normal native HeaderBar instead.
        if (_titleBarHost is { } host)
        {
            Native.Gtk.ContainerChildren.RemoveExcept(host.Handle);
            // 摘掉 custom title，让 headerbar 失去对宿主的引用（host 由本桥持有，随 handler 复用）。
            Native.Abi.gtk_header_bar_set_custom_title(bar.Handle, IntPtr.Zero);
        }
        Native.Gtk.HeaderBar.SetTitle(bar.Handle, v.Title); Native.Gtk.WidgetLayout.Height(bar.Handle, -1);
        SyncTitleBarOverlay(w, v);
        if (_titleBarSlot is { } slot) Native.Gtk.WidgetLayout.SetVisible(slot.Handle, WindowTitleBarPolicy.IsVisible(v));
        RefreshTitleBarOptions(v);
        v.TitleBarHeight = 0d; v.TitleBarLayout = default;
    }

    /// <summary>
    /// headerbar 分配回调：实测标题带高度回写 Core（应用像素 → DIP）。
    /// 高度一变，标题带与内容都要按新约束重排 —— InvalidateMeasure 走 Core 的
    /// MeasureOverride（TitleBarHeight 是标题带的高度约束量）。
    /// </summary>
    void RefreshTitleBarGeometry()
    {
        if (VirtualWindow is not { } v) return;
        if (_headerBar is not { } header) return;
        SyncTitleBarOverlay(PlatformWindow!, v);
        if (v.TitleBarContent is null) { v.TitleBarHeight = 0; v.TitleBarLayout = default; return; }
        if (!WindowTitleBarPolicy.IsVisible(v)) { v.TitleBarHeight = 0; v.TitleBarLayout = default; return; }
        double height = Dpi.ToDip(Native.Abi.gtk_widget_get_allocated_height(header.Handle), PlatformWindow);
        if (height <= 0) return;
        RefreshTitleBarOptions(v);
        if (_titleBarHost is { } host && _headerBar is { } bar)
        {
            Native.Gtk.Allocation.Translate(host.Handle, bar.Handle, 0, 0, out var x, out var y);
            var content = new Rect(Math.Max(0, Dpi.ToDip(x, bar)), Math.Max(0, Dpi.ToDip(y, bar)),
                Math.Max(0, Dpi.ToDip(Native.Abi.gtk_widget_get_allocated_width(host.Handle), bar)), Math.Max(0, Dpi.ToDip(Native.Abi.gtk_widget_get_allocated_height(host.Handle), bar)));
            var width = Dpi.ToDip(Native.Abi.gtk_widget_get_allocated_width(header.Handle), bar);
            var buttons = content.Right < width ? new Rect(content.Right, 0, Math.Max(0, width - content.Right), height) : Rect.Zero;
            v.TitleBarLayout = new WindowTitleBarLayout(height, content, buttons);
        }
        if (Math.Abs(v.TitleBarHeight - height) > 0.01d)
        {
            v.TitleBarHeight = height;
            v.InvalidateMeasure();
        }
    }

}
