using Gtk;
using GtkWindow = Gtk.Window;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Gtk.Window>>;

using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// GTK4 窗口 Handler。
/// </summary>
/// <remarks>
/// <b>移植自 Mxui.GTK，但 GTK4 删除了一大批 GTK3 的窗口 API</b>，因此部分映射只能降级为
/// 空实现或近似实现。凡是"平台确实没有对应能力"的位置，都在对应 <c>Map*</c> 方法上写明了
/// 被移除的 GTK3 API 名称与原因 —— 这样后续对照 GTK3 版本时能立刻区分
/// "这个平台做不到"和"这里没实现"。
/// <para>
/// 主要缺口（GTK4 已移除、且无等价替代）：
/// X / Y 定位、StartPosition、TopMost、ShowInTaskbar、MaxWidth / MaxHeight、
/// WindowStyle 里的 Dialog / ToolWindow 类型提示。
/// </para>
/// </remarks>
public partial class WindowHandler : ViewHandler<IWindow, PlatformView<GtkWindow>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter, INativeWindowOwner, INativeWindowLifetime
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GtkWindow, WindowHandler> NativeWindows = new();
    private HashSet<Action<GtkWindow>>? _renderSurfaces;
    private Action<GtkWindow>[]? _closingRenderSurfaces;
    private uint _closeCleanupSource;

    bool INativeWindowLifetime.CanShowAfterClose => false;

    internal static void TrackRenderSurface(GtkWindow window, Action<GtkWindow> release)
    {
        if (NativeWindows.TryGetValue(window, out var handler))
            (handler._renderSurfaces ??= new()).Add(release);
    }

    internal static void UntrackRenderSurface(GtkWindow window, Action<GtkWindow> release)
    {
        if (NativeWindows.TryGetValue(window, out var handler))
            handler._renderSurfaces?.Remove(release);
    }

    // —— 平台事件委托 ——
    // 显式保存委托实例：GTK 的信号订阅需要成对退订，而方法组每转换一次都会产生新的委托，
    // 只写 `window.OnMap -= Window_Map` 是退订不掉的。
    GObject.ReturningSignalHandler<GtkWindow, bool>? _onCloseRequest;
    GObject.SignalHandler<Widget>? _onMap;
    GObject.SignalHandler<Widget>? _onUnmap;
    GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _onNotify;
    Gtk4WindowDisplayWatch? _displayWatch;
    Gdk.Surface? _displaySurface;
    DisplaySignalCallbacks? _displaySignalCallbacks;
    GObject.SignalHandler<Gdk.Surface, Gdk.Surface.EnterMonitorSignalArgs>? _enterMonitor;
    GObject.SignalHandler<Gdk.Surface, Gdk.Surface.LeaveMonitorSignalArgs>? _leaveMonitor;
    GObject.SignalHandler<Gdk.Surface, Gdk.Surface.LayoutSignalArgs>? _surfaceLayout;
    GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _displaySurfaceNotify;

    // 键盘：控制器 + 两个委托实例（GirCore 的信号订阅同样要成对退订，且必须同一个委托实例）。
    Gtk.EventControllerKey? _keyController;
    GObject.ReturningSignalHandler<Gtk.EventControllerKey, Gtk.EventControllerKey.KeyPressedSignalArgs, bool>? _onKeyPressed;
    GObject.SignalHandler<Gtk.EventControllerKey, Gtk.EventControllerKey.KeyReleasedSignalArgs>? _onKeyReleased;


    // 背景色 / 透明背景都通过 CSS 实现。gtk_style_context_add_provider 只做插入，不替换同优先级的
    // 既有 provider（同优先级下后加入者优先），每次映射都新挂一个会让 cascade 单调增长，
    // 且 BackgroundColor 与 Backdrop 各挂一份时会互相覆盖。因此由 Handler 持有当前 provider，
    // 重挂前先 RemoveProvider 再 Dispose。
    Gtk.CssProvider? _backgroundProvider;

    // OnLoaded 只触发一次；GtkWidget:map 在隐藏后再显示时会重复触发。
    bool _loadedRaised;
    PlatformPreferences.GtkWindowsCaptionTheme? _captionTheme;

    // 「平台就绪」同样只报一次（契约见 IPlatformInitialized）。
    bool _platformInitializedRaised;
    string? _lastDpiTrace;

    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 GTK4 落地：<b>两个方向都是无操作</b>。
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

    // —— 安全访问器 ——
    // 注意：泛型基类的 VirtualView / PlatformView 在未装配时是「抛异常」而不是返回 null
    // （见 ViewHandler<TVirtualView, TPlatformView> 的 `?? throw new InvalidOperationException`），
    // 所以信号回调里不能写 `VirtualView is null` 做判断 —— 那恰恰会抛。这里统一走 base 访问。
    GtkWindow? PlatformWindow => GetWindow(this);

    IWindow? VirtualWindow => base.VirtualView as IWindow;

    // 静态 Map* / MapContent 只拿得到接口形式的 handler，没有实例属性可用，故补两个静态访问器。
    // 关键点是向下转型到**非泛型** ViewHandler：它上面的 PlatformView 是可空的；
    // 泛型 ViewHandler<TVirtualView, TPlatformView> 用 `new` 藏了一个 `?? throw` 版本，
    // 而 IViewHandler.PlatformView 的显式接口实现恰好转发到那个会抛的版本 ——
    // 所以 `h?.PlatformView?.View` 在未装配时不会返回 null，而是抛。
    static GtkWindow? GetWindow(IWindowHandler? handler)
        => handler?.PlatformView?.View;

    // MapContent 的入参是**内容控件**的 handler（可能是 ButtonHandler 等），不能假定为窗口。
    static Widget? GetWidget(IViewHandler? handler)
        => handler?.PlatformView?.View as Widget;

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindowActivationPolicy.CanActivate)] = MapCanActivate,
        ["AppId"] = MapAppId, // IWindowAppId (standard WaylandProperties.AppId)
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
        [nameof(IWindow.MinWidth)] = MapMinSize,
        [nameof(IWindow.MinHeight)] = MapMinSize,
        [nameof(IWindow.MaxWidth)] = MapMaxSize,
        [nameof(IWindow.MaxHeight)] = MapMaxSize,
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
        // Input regions belong to the GDK surface and are replayed after map/resize.
        [nameof(IWindow.IsInputTransparent)] = MapInputTransparent,
        [nameof(IWindow.InputRegion)] = MapInputTransparent,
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

    static void MapWindowCapabilities(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowCapabilitiesRequest request) return;
        var features = WindowFeatures.FullScreen | WindowFeatures.TitleBarOverlay | WindowFeatures.CustomTitleBar | WindowFeatures.DragMove | WindowFeatures.Resize |
            WindowFeatures.SystemMenu | WindowFeatures.WholeWindowInputTransparency | WindowFeatures.None;
        if (v.IsBackdropSupported(WindowBackdropKind.Transparent)) features |= WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces;
        if (v.IsShapeSupported(WindowShapeKind.Region)) features |= WindowFeatures.ShapeRegion;
        if (v.IsShapeSupported(WindowShapeKind.RoundedCorners)) features |= WindowFeatures.RoundedCorners;
        if (v.IsShapeSupported(WindowShapeKind.InputRegion)) features |= WindowFeatures.InputRegion | WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion;
        request.TrySetResult(new("GTK4", features, WindowCaptionButtons.All,
            transparencyRequiresBorderless: false, inputRegionRequiresGpu: false, inputRegionRequiresTransparency: false,
            notes: "Native shape regions are unavailable; input support depends on the active GDK display.",
            customTitleBarInstallationBlocked: false));
    }

    private uint _redirectTime;
    private IWindow? _blockedBy;
    private bool _closingFromCode;
    private Gtk.EventControllerLegacy? _inputBlock;
    private GObject.ReturningSignalHandler<Gtk.EventControllerLegacy, Gtk.EventControllerLegacy.EventSignalArgs, bool>? _onBlockedInput;

    // Keep GTK focus transitions (including GtkText focus-out) and the
    // application's own sensitivity intact. Capture before the focused child.
    private void SetInputBlock(GtkWindow window, IWindow? blocker)
    {
        _blockedBy = blocker;
        if (blocker is not null && _inputBlock is null)
        {
            var controller = Gtk.EventControllerLegacy.New();
            controller.SetPropagationPhase(Gtk.PropagationPhase.Capture);
            _onBlockedInput = OnBlockedInput;
            controller.OnEvent += _onBlockedInput;
            window.AddController(controller);
            _inputBlock = controller;
        }
        else if (blocker is null && _inputBlock is { } controller)
        {
            controller.OnEvent -= _onBlockedInput!;
            window.RemoveController(controller);
            controller.Dispose();
            _inputBlock = null;
            _onBlockedInput = null;
        }
    }

    private bool OnBlockedInput(Gtk.EventControllerLegacy controller, Gtk.EventControllerLegacy.EventSignalArgs args)
    {
        if (_blockedBy is null || controller.GetCurrentEvent() is not { } input) return false;
        var type = input.GetEventType();
        if (type is Gdk.EventType.ButtonPress or Gdk.EventType.TouchBegin)
            RedirectFocus();
        return type is Gdk.EventType.ButtonPress or Gdk.EventType.ButtonRelease or Gdk.EventType.MotionNotify
            or Gdk.EventType.Scroll or Gdk.EventType.KeyPress or Gdk.EventType.KeyRelease
            or Gdk.EventType.TouchBegin or Gdk.EventType.TouchUpdate or Gdk.EventType.TouchEnd
            or Gdk.EventType.TouchpadSwipe or Gdk.EventType.TouchpadPinch or Gdk.EventType.TouchpadHold
            or Gdk.EventType.PadButtonPress or Gdk.EventType.PadButtonRelease or Gdk.EventType.PadRing or Gdk.EventType.PadStrip;
    }

    static void MapBeginMove(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowMoveRequest request || request.Pointer.NativeEvent is not Gdk.Event pointer ||
            h.PlatformView?.View?.GetSurface() is not Gdk.Toplevel toplevel || pointer.GetDevice() is not { } device ||
            !pointer.GetPosition(out var x, out var y)) return;
        request.TrySetResult(true);
        toplevel.BeginMove(device, 1, x, y, pointer.GetTime());
    }
    static void MapWindowChrome(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowChromeRequest request || h.PlatformView?.View?.GetSurface() is not Gdk.Toplevel toplevel) return;
        if (request.Action == WindowChromeAction.Settings)
        {
            if (Gtk.Settings.GetDefault() is { } settings)
            {
                request.DoubleClickMilliseconds = settings.GtkDoubleClickTime;
                request.DoubleClickDistance = settings.GtkDoubleClickDistance;
                request.DragDistance = settings.GtkDndDragThreshold;
            }
            request.TrySetResult(true); return;
        }
        if (request.Pointer.NativeEvent is not Gdk.Event pointer) return;
        if (request.Action == WindowChromeAction.DoubleClick)
        {
            var action = Gtk.Settings.GetDefault()?.GtkTitlebarDoubleClick;
            if (action == "minimize") { if ((WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Minimize) != 0) v.WindowState = WindowState.Minimized; }
            else if (action != "none" && (WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Maximize) != 0) v.WindowState = v.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            request.TrySetResult(true); return;
        }
        if (request.Action == WindowChromeAction.SystemMenu) { request.TrySetResult(toplevel.ShowWindowMenu(pointer)); return; }
        if (pointer.GetDevice() is not { } device || !pointer.GetPosition(out var x, out var y)) return;
        var edge = request.Role switch { WindowChromeRole.Left => Gdk.SurfaceEdge.West, WindowChromeRole.Top => Gdk.SurfaceEdge.North,
            WindowChromeRole.Right => Gdk.SurfaceEdge.East, WindowChromeRole.Bottom => Gdk.SurfaceEdge.South,
            WindowChromeRole.TopLeft => Gdk.SurfaceEdge.NorthWest, WindowChromeRole.TopRight => Gdk.SurfaceEdge.NorthEast,
            WindowChromeRole.BottomLeft => Gdk.SurfaceEdge.SouthWest, _ => Gdk.SurfaceEdge.SouthEast };
        request.TrySetResult(true); toplevel.BeginResize(edge, device, 1, x, y, pointer.GetTime());
    }

    protected override PlatformView<GtkWindow> CreatePlatformElement()
    {
        // GTK4 移除了参数化的 Gtk.Window 构造（GTK3 的 WindowType.Toplevel 已不存在），
        // 改为无参工厂 gtk_window_new()。
        var window = GtkWindow.New();
        return new PlatformView<GtkWindow>(window, window.Handle.DangerousGetHandle(), () =>
        {
            window.Destroy(); // GTK itself owns every toplevel until then; a closed window has been destroyed already
            window.Dispose();
        });
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<GtkWindow> platformView)
    {
        if (platformView?.View is not GtkWindow window) return;

        if (NativeWindows.TryGetValue(window, out var connected))
        {
            if (ReferenceEquals(connected, this)) return;
            throw new InvalidOperationException("The GTK window already has a connected window handler.");
        }
        NativeWindows.Add(window, this);
        _onCloseRequest = Window_CloseRequest;
        window.OnCloseRequest += _onCloseRequest;

        _onMap = Window_Map;
        window.OnMap += _onMap;

        _onUnmap = Window_Unmap;
        window.OnUnmap += _onUnmap;

        _onNotify = Window_Notify;
        window.OnNotify += _onNotify;

        // 键盘（B 通道）：GTK4 用事件控制器（GTK3 的 key-press-event 信号没有直接对应物，
        // 键与指针统一走 GtkEventController 体系）。
        _keyController = Gtk.EventControllerKey.New();

        // ⚠️ Capture 阶段是关键，不能省：
        // GTK4 的事件传播是"自顶向下 capture → 目标 → 自底向上 bubble"三段。
        // 挂 Bubble（默认）只能看到**没被聚焦控件消费掉**的键 —— 而按钮会消费
        // Space / Enter，窗口自身的键盘控制器也会消费 Tab（焦点导航）。
        // 挂 Capture 才有"窗口先看一眼"的语义，与 WinForms 桥的消息过滤器、
        // macOS 桥的 local monitor 是同一立场：**Core 才是焦点与遍历的权威**，
        // 平台的原生导航不该抢在框架路由之前决定去向。
        _keyController.SetPropagationPhase(Gtk.PropagationPhase.Capture);

        _onKeyPressed = Window_KeyPressed;
        _onKeyReleased = Window_KeyReleased;
        _keyController.OnKeyPressed += _onKeyPressed;
        _keyController.OnKeyReleased += _onKeyReleased;
        window.AddController(_keyController);

        // OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件）：宿主注册了 UseDragDrop 才接线 ——
        // 未注册完全不碰 GTK 拖放 API（应用内拖拽是纯 Core 合成，不经过这里）。
        // Preload=true：进入即预载数据，Enter/Motion/Drop 信号的 Value 才拿得到载荷。
        // 坐标是控件本地（= 根视图本地，GTK 逻辑像素）—— 派发前统一 DndNormalize。
        if (MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)
        {
            // ⚠️ 顺序是硬约束：as-is 格式的反序列化器必须先于 DropTarget 构造注册 ——
            // DropTarget 的 formats 在构造时做"GType 能从哪些 mime 读"的并集，
            // 晚了就不认识外部 Windows 拖入的 application/x.windows.* 名字（见 Win32DropFormats）。
            Win32DropFormats.EnsureRegistered();

            // ⚠️ 文本与文件是<b>两个 DropTarget</b>（G_TYPE_STRING / G_TYPE_STRV）：
            // gdkdnd 读 mime 的循环 quirk 只让"请求清单里最后一个 mime"的匹配结果存活
            // —— 单 GType 挂两个 as-is 自定义格式时，另一个格式的拖入会在读取阶段被
            // 拒掉（status 落空 → DoDragDrop 得 None，实测）。两个 GType 的 mime 集合
            // 互不相交 ⇒ 文本拖入只匹配文本目标、文件拖入只匹配文件目标，各自的请求
            // 清单里只有一个自定义格式，quirk 不再咬人。Linux 上 CF_HDROP 不存在，
            // 文件目标永远不匹配 —— 同一份二进制在 Linux 行为不变。
            _textDrop = new DropChannel(this, GObject.Type.String, files: false);
            _fileDrop = new DropChannel(this, GObject.Type.StringArray, files: true);
            window.AddController(_textDrop.Target);
            window.AddController(_fileDrop.Target);
            using var transferFormats = Gdk.ContentFormats.New(MxuiApplication.SharedApplication.DragDrop.GetDataFormats().Where(format => format != DataTransferPackage.Text).ToArray());
            _dataDrop = Gtk.DropTargetAsync.New(transferFormats, DropActions);
            _dataDrop.OnDragEnter += DataEnter;
            _dataDrop.OnDragMotion += DataMotion;
            _dataDrop.OnDragLeave += DataLeave;
            _dataDrop.OnDrop += OnDataDrop;
            window.AddController(_dataDrop);
        }
    }

    // ————————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————————

    /// <summary>文本 / 文件两条接收通道（见接线处的双 DropTarget 注释）。</summary>
    DropChannel? _textDrop;
    DropChannel? _fileDrop;
    Gtk.DropTargetAsync? _dataDrop;
    CancellationTokenSource? _dataDropCancellation;
    const Gdk.DragAction DropActions = Gdk.DragAction.Copy | Gdk.DragAction.Move | Gdk.DragAction.Link;

    static DragEffect Allowed(Gdk.Drop? drop) => drop is null ? DragEffect.Copy : (DragEffect)(drop.GetActions() & DropActions);

    [System.Runtime.InteropServices.DllImport("libgtk-4.so.1", EntryPoint = "gdk_surface_get_device_position")]
    static extern int DevicePosition(nint surface, nint device, out double x, out double y, out Gdk.ModifierType mask);

    static ModifierKeys DragKeys(Gtk.EventController controller, Gdk.Drop? drop)
    {
        // X11 DND messages can lack state even while a modifier is held.
        var state = controller.GetCurrentEventState();
        if (OperatingSystem.IsLinux() && state == 0 && drop != null)
            DevicePosition(drop.GetSurface().Handle.DangerousGetHandle(), drop.GetDevice().Handle.DangerousGetHandle(), out _, out _, out state);
        return Gtk4KeyMap.ToModifiers(state);
    }

    Gdk.DragAction DataHover(DragPhase phase, Gtk.DropTargetAsync sender, Gdk.Drop drop, double x, double y)
    {
        if (VirtualView is not { } window) return Gdk.DragAction.None;
        var point = DndNormalize(x, y);
        var effect = DragDrop.RouteSurface(phase, window, point.X, point.Y, null, null, null,
            DragKeys(sender, drop), Allowed(drop));
        return effect == DragEffect.None ? Gdk.DragAction.Copy : (Gdk.DragAction)effect;
    }

    Gdk.DragAction DataEnter(Gtk.DropTargetAsync sender, Gtk.DropTargetAsync.DragEnterSignalArgs args)
        => DataHover(DragPhase.Enter, sender, args.Drop, args.X, args.Y);

    Gdk.DragAction DataMotion(Gtk.DropTargetAsync sender, Gtk.DropTargetAsync.DragMotionSignalArgs args)
        => DataHover(DragPhase.Over, sender, args.Drop, args.X, args.Y);

    void DataLeave(Gtk.DropTargetAsync sender, Gtk.DropTargetAsync.DragLeaveSignalArgs args)
    {
        if (VirtualView is { } window)
            DragDrop.RouteSurface(DragPhase.Leave, window, 0, 0, null, null, null,
                DragKeys(sender, args.Drop), Allowed(args.Drop));
    }

    bool OnDataDrop(Gtk.DropTargetAsync sender, Gtk.DropTargetAsync.DropSignalArgs args)
    {
        if (VirtualView is not { } window) return false;
        var formats = window is not null && MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.DragDrop.GetDataFormats() : DataTransferFormats.Default;
        var keys = DragKeys(sender, args.Drop);
        var allowed = Allowed(args.Drop);
        var drop = args.Drop; var point = DndNormalize(args.X, args.Y);
        _dataDropCancellation?.Cancel(); _dataDropCancellation?.Dispose(); var cancel = _dataDropCancellation = new();
        var dispatcher = MxuiApplication.SharedApplication.Dispatcher; ReadDrop(); return true;
        async void ReadDrop()
        {
            var accepted = DragEffect.None;
            try
            {
                var data = await Gtk4ClipboardData.ReadAsync(drop.Handle.DangerousGetHandle(), formats, cancel.Token, drop: true);
                using var imports = NativeFileImports.UriList(data?.GetText(TransferUriList.Format));
                await dispatcher.InvokeAsync(() => { if (!cancel.IsCancellationRequested && ReferenceEquals(VirtualView, window) && data is not null)
                { accepted = DragDrop.RouteSurface(DragPhase.Drop, window, point.X, point.Y, data.GetText(), imports.Files.Select(file => new DragFile(file)).ToArray(), data, keys, allowed); } });
            }
            catch { /* A rejected/native-cancelled transfer must not escape a signal. */ }
            finally { try { await dispatcher.InvokeAsync(() => drop.Finish((Gdk.DragAction)accepted)); } catch { } }
        }
    }

    /// <summary>一个 DropTarget 控制器 + 它的四路信号订阅（退订要用的引用都在这）。</summary>
    sealed class DropChannel
    {
        readonly WindowHandler _owner;
        internal readonly bool _files;
        readonly GObject.ReturningSignalHandler<Gtk.DropTarget, Gtk.DropTarget.AcceptSignalArgs, bool> _accept;
        readonly GObject.ReturningSignalHandler<Gtk.DropTarget, Gtk.DropTarget.EnterSignalArgs, Gdk.DragAction> _enter;
        readonly GObject.ReturningSignalHandler<Gtk.DropTarget, Gtk.DropTarget.MotionSignalArgs, Gdk.DragAction> _motion;
        readonly GObject.SignalHandler<Gtk.DropTarget> _leave;
        readonly GObject.ReturningSignalHandler<Gtk.DropTarget, Gtk.DropTarget.DropSignalArgs, bool> _drop;

        public DropChannel(WindowHandler owner, GObject.Type type, bool files)
        {
            _owner = owner;
            _files = files;
            Target = Gtk.DropTarget.New(type, DropActions);
            Target.Preload = true;
            _accept = OnAccept;
            _enter = OnEnter;
            _motion = OnMotion;
            _leave = OnLeave;
            _drop = OnDrop;
            Target.OnAccept += _accept;
            Target.OnEnter += _enter;
            Target.OnMotion += _motion;
            Target.OnLeave += _leave;
            Target.OnDrop += _drop;
        }

        public Gtk.DropTarget Target { get; }

        bool OnAccept(Gtk.DropTarget sender, Gtk.DropTarget.AcceptSignalArgs args)
        {
            try
            {
                using var offered = args.Drop.GetFormats();
                // A rich item often also advertises plain text. Let the async
                // multi-format channel own it, not a second plain-text drop.
                if (_owner._dataDrop is not null && MxuiApplication.SharedApplication.DragDrop.GetDataFormats()
                    .Any(format => format != DataTransferPackage.Text && offered.ContainMimeType(format))) return false;
                using var accepted = sender.GetFormats(); return accepted?.Match(offered) == true;
            }
            catch { return false; }
        }

        Gdk.DragAction OnEnter(Gtk.DropTarget sender, Gtk.DropTarget.EnterSignalArgs args)
            => _owner.RouteChannel(this, args.X, args.Y, DragPhase.Enter);

        Gdk.DragAction OnMotion(Gtk.DropTarget sender, Gtk.DropTarget.MotionSignalArgs args)
            => _owner.RouteChannel(this, args.X, args.Y, DragPhase.Over);

        void OnLeave(Gtk.DropTarget sender, EventArgs args)
        {
            var window = _owner.VirtualView;
            if (window is null) return;
            DragDrop.RouteSurface(DragPhase.Leave, window, 0, 0, null, null, null, DragKeys(sender, sender.GetCurrentDrop()), Allowed(sender.GetCurrentDrop()));
        }

        bool OnDrop(Gtk.DropTarget sender, Gtk.DropTarget.DropSignalArgs args)
        {
            // GtkDropTarget finishes the drop after the signal returns.
            return _owner.RouteChannel(this, args.X, args.Y, DragPhase.Drop) != Gdk.DragAction.None;
        }

        internal void Detach(GtkWindow? window)
        {
            if (window is null) return;
            Target.OnAccept -= _accept;
            Target.OnEnter -= _enter;
            Target.OnMotion -= _motion;
            Target.OnLeave -= _leave;
            Target.OnDrop -= _drop;
            window.RemoveController(Target);
        }
    }

    /// <summary>两条通道共同的路由：坐标归一 → 按通道取载荷 → 喂 Core 的表面路由。</summary>
    Gdk.DragAction RouteChannel(DropChannel channel, double rawX, double rawY, DragPhase phase)
    {
        var window = VirtualView;
        if (window is null) return Gdk.DragAction.None;
        var (x, y) = DndNormalize(rawX, rawY);

        string? text = null;
        IReadOnlyList<DragFile>? files = null;

        // ⚠️ Enter / Motion 阶段 Value 可能是 null —— 这是 GTK 的正常时序，不是故障。
        // gtk_drop_target_get_value() 对"值还没装载"的 target 返回 NULL
        // （GTK 4.22 源码：if (!G_IS_VALUE (&self->value)) return NULL;），而
        // Preload = true 发起的读取是异步的：它在 drag-enter 里发起，在 ::enter 信号
        // 发出之后才落地。实测（普通 GTK4 探针 + 真实跨进程拖入）：::enter 时 Value 为 null，
        // 下一拍 ::motion 才拿到值，会话收尾的 ::leave 又变回 null。
        //
        // 于是"没带载荷"和"载荷还没到"在这一刻同形 —— 两者都按"这一刻没有"如实上报。
        // 直接读 Target.Value 会在这两种情况下都抛 NullReferenceException（被下面 TryGet*
        // 的 catch 吞掉：功能没错，但异常是真的，调试器会断在这里）。
        if (channel.Target.Value is { } value)
        {
            if (channel._files)
                files = TryGetFiles(value);
            else
                text = TryGetString(value);
        }

        var effect = DragDrop.RouteSurface(phase, window, x, y, text, files, null,
            DragKeys(channel.Target, channel.Target.GetCurrentDrop()), Allowed(channel.Target.GetCurrentDrop()));
        return phase != DragPhase.Drop && text is null && files is null && effect == DragEffect.None
            ? Gdk.DragAction.Copy : (Gdk.DragAction)effect;
    }

    /// <summary>从预载的 GValue 里取文本（GirCore 0.8 的公开出口是 <c>GetString()</c>，
    /// 通用 <c>Extract&lt;T&gt;()</c> 是 internal —— 反射核实过）。空拖拽（没带数据）时
    /// GValue 为空 —— 如实回 <c>null</c>，不把"没数据"伪装成"空串"。
    /// <para>
    /// 调用点的 <c>is { }</c> 已经挡掉"值还没装载"（<c>Value == null</c>）这一最常见的空值形状；
    /// 这里的 catch 只兜"值已存在但不是可读内容"（GValue 类型不符等）——
    /// 读取失败按"没有载荷"处理，不把异常抛给拖放会话。
    /// </para></summary>
    static string? TryGetString(GObject.Value value)
    {
        try { return value.GetString(); }
        catch (Exception) { return null; }   // 读不出来的本地告警路径：正常的能力分支，不是故障
    }

    /// <summary>从文件通道（G_TYPE_STRV）的预载值取文件列表。Strv 是本地全路径，
    /// DragFile.Name 只要文件名。调用点已挡掉 <c>Value == null</c>（见 <see cref="TryGetString"/>）。</summary>
    static IReadOnlyList<DragFile>? TryGetFiles(GObject.Value value)
    {
        try
        {
            if (value.GetStringArray() is not { } paths || paths.Length == 0) return null;
            var files = new List<DragFile>(paths.Length);
            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                files.Add(new DragFile(System.IO.Path.GetFileName(path), path));
            }
            return files.Count > 0 ? files : null;
        }
        catch (Exception) { return null; }   // 读不出来：同 TryGetString 的本地告警路径
    }

    /// <summary>将 GtkWindow 的拖放坐标换算为内容根视图的 DIP 坐标。</summary>
    (double X, double Y) DndNormalize(double x, double y)
    {
        var window = PlatformWindow;
        if (window is null) return (x, y);

        // 以内容宿主为原点，避开原生窗口的客户端标题栏。
        if (_contentHost?.Widget is { } host &&
            window.TranslateCoordinates(host, x, y, out var contentX, out var contentY))
        {
            x = contentX;
            y = contentY;
        }

        return (Dpi.ToDip(x, window), Dpi.ToDip(y, window));
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<GtkWindow> platformView)
    {
        if (platformView?.View is { } nativeWindow) { SetInputBlock(nativeWindow, null); Gtk4RetiredWidgets.Retire(nativeWindow); }
        if (_closeCleanupSource != 0)
        {
            GLib.Functions.SourceRemove(_closeCleanupSource);
            _closeCleanupSource = 0;
        }
        var closingRenderSurfaces = _closingRenderSurfaces;
        _closingRenderSurfaces = null;
        UnbindDisplayWatch();
        _inputSurface = 0; _inputApplied = false; _appliedInputRegion = null;
        _displayWatch = null;
        // 键盘控制器：先退订、再从窗口摘掉、最后释放 —— 三步都不能省。
        // （控制器会被 GTK 持有到 RemoveController 为止；只退订会留下一个活的空控制器。）
        if (_keyController is { } keyController)
        {
            if (_onKeyPressed is not null) keyController.OnKeyPressed -= _onKeyPressed;
            if (_onKeyReleased is not null) keyController.OnKeyReleased -= _onKeyReleased;
            platformView?.View?.RemoveController(keyController);
            keyController.Dispose();
        }
        _keyController = null;
        _onKeyPressed = null;
        _onKeyReleased = null;

        // OS 级拖放控制器：摘控制器（DropChannel.Detach 内含退订）→ 置空（与键盘控制器同一思路）。
        _textDrop?.Detach(platformView?.View);
        _fileDrop?.Detach(platformView?.View);
        _textDrop = null;
        _fileDrop = null;
        _dataDropCancellation?.Cancel(); _dataDropCancellation?.Dispose(); _dataDropCancellation = null;
        if (_dataDrop is { } dataDrop) { dataDrop.OnDragEnter -= DataEnter; dataDrop.OnDragMotion -= DataMotion; dataDrop.OnDragLeave -= DataLeave; dataDrop.OnDrop -= OnDataDrop; platformView?.View?.RemoveController(dataDrop); dataDrop.Dispose(); _dataDrop = null; }

        _renderSurfaces = null;
        if (platformView?.View is GtkWindow window)
        {
            if (NativeWindows.TryGetValue(window, out var connected) && ReferenceEquals(connected, this))
                NativeWindows.Remove(window);
            if (_onCloseRequest is not null) window.OnCloseRequest -= _onCloseRequest;
            if (_onMap is not null) window.OnMap -= _onMap;
            if (_onUnmap is not null) window.OnUnmap -= _onUnmap;
            if (_onNotify is not null) window.OnNotify -= _onNotify;
        }

        _captionTheme?.Dispose(); _captionTheme = null;
        _onCloseRequest = null;
        _onMap = null;
        _onUnmap = null;
        _onNotify = null;
        // Overlay mode makes GtkOverlay the direct child; clear our actual body
        // host callback before removing that wrapper or releasing native widgets.
        if (_contentHost is { } bodyHost)
        {
            bodyHost.SizeAllocated = null;
            bodyHost.Clear();
            _contentHost = null;
        }

        // 撤下 CSS：Handler 可能被复用到下一个 virtual view，样式不能跟着泄漏过去。
        // 必须用入参 platformView 取窗口 —— 基类 DisconnectHandler 在调用本方法之前
        // 就已经把 PlatformView 置为 null 了，此时走 PlatformWindow 属性会拿不到窗口，
        // 撤下会静默变成空操作（provider 既没被移除也没被释放）。
        ApplyBackgroundCss(null, platformView?.View);
        _loadedRaised = false;
        _platformInitializedRaised = false;
        _lastDpiTrace = null;

        // 同步清缓存：Handler 可能被复用到下一个 virtual view，
        // 留着上次的 _appliedCss 会让下一次"设同样的填充"被误判成"没变化"而跳过重挂。
        _appliedCss = null;
        _background = null;

        // 自定义标题栏的装配状态一并清空：handler 可能被复用（SetVirtualView 到新窗口）。
        // 标题带内容属于用户的视图树，只摘引用、不销毁（Clear 只是 Unparent）。
        if (platformView?.View is { } oldWindow) ReleaseTitleBarOverlay(oldWindow);
        _fullScreenTransition?.Dispose(); _fullScreenTransition = null;
        if (_onTitleBarNotify is not null && _titleBarBox is { } box)
            box.OnNotify -= _onTitleBarNotify;
        _onTitleBarNotify = null;
        if (_titleBarHost is { } titleHost) { titleHost.SizeAllocated = null; titleHost.Clear(); }
        if (_defaultTitleLabel is { } label) { _titleBarBox?.Remove(label); label.Dispose(); _defaultTitleLabel = null; }
        _titleBarSlot = null;
        _clientTitleBar = false;
        _titleBarHandle = null;
        _titleBarBox = null;
        _titleBarControls = null;
        _titleBarHost = null;

        if (closingRenderSurfaces is not null && platformView?.View is { } closedWindow)
            foreach (var release in closingRenderSurfaces) release(closedWindow);
    }

    // —— 属性映射（均添加赋值前相等性检查，避免触发平台 notify 造成冗余往返）——
    static void MapAppId(IWindowHandler h, IWindow v)
    {
        if (v is not IWindowAppId { AppId: { } appId } || GetWindow(h) is not { } window) return;
        if (window.GetSurface() is { } surface) { GtkWaylandAppId.Apply(surface.Handle.DangerousGetHandle(), appId); return; }
        // Not realized yet: apply once its surface exists.
        void Realized(Gtk.Widget sender, EventArgs e)
        {
            window.OnRealize -= Realized;
            if (v is IWindowAppId { AppId: { } current } && window.GetSurface() is { } created) GtkWaylandAppId.Apply(created.Handle.DangerousGetHandle(), current);
        }
        window.OnRealize += Realized;
    }
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        var title = v.Title ?? string.Empty;
        if (w.Title != title) w.Title = title;
        if (h is WindowHandler { _defaultTitleLabel: { } label }) label.SetText(title);
    }

    // GTK4 删除了 gtk_window_move / gtk_window_get_position，也没有 WindowPosition 概念
    // （Wayland 下窗口位置本就由合成器决定，应用无权指定）。X / Y 读写均无通用公开 API，
    // 不把 Accessible.GetBounds 冒充桌面位置；换屏通过 surface 信号单独协调。
    // 要强制定位只能走 X11 的 _NET_WM_MOVERESIZE 等平台私有扩展，不属于 GTK4 公开接口，故不实现。
    static void MapX(IWindowHandler h, IWindow v) { }

    static void MapY(IWindowHandler h, IWindow v) { }

    static void MapWidth(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        int width = Dpi.ToGtkSize(v.Width, w);
        if (w.DefaultWidth != width) { w.SetDefaultSize(width, w.DefaultHeight); PresentShownSize(w); }
    }

    static void MapHeight(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        int height = Dpi.ToGtkSize(v.Height, w);
        if (w.DefaultHeight != height) { w.SetDefaultSize(w.DefaultWidth, height); PresentShownSize(w); }
    }

    // A changed default size reaches a mapped GTK4 window only when its toplevel is presented
    // again (GTK itself does so for layout changes such as Resizable). default-width/height track
    // the current, possibly user-dragged size, so the unchanged dimension is kept. The window
    // manager owns maximized and fullscreen geometry.
    static void PresentShownSize(GtkWindow w)
    {
        if (!w.GetMapped() || w.IsMaximized() || w.IsFullscreen() || w.GetSurface() is not Gdk.Toplevel toplevel) return;
        var layout = Gdk.ToplevelLayout.New();
        layout.SetResizable(w.GetResizable());
        toplevel.Present(layout);
    }

    Layout? _contentHost;
    /// <summary>Attach Core content through a client-sized host that accepts its SetFrame.</summary>
    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || GetWindow(h) is not { } window) return;
        var widget = GetWidget(v.Content?.Handler);
        if (h is not WindowHandler owner) return;
        var host = owner._contentHost ??= new Layout();
        if (owner._titleOverlay is null && owner._menuBox is null && !ReferenceEquals(window.Child, host.Widget))
        {
            host.Widget.SetHexpand(true); host.Widget.SetVexpand(true);
            host.Widget.Halign = Align.Fill; host.Widget.Valign = Align.Fill;
            window.SetChild(host.Widget);
        }
        if (widget is null || !ReferenceEquals(widget.Parent, host.Widget))
        {
            host.Clear();
            if (widget is not null)
            {
                host.Add(widget, -1);
                if (v.Content is IView content)
                { host.SetChildFrame(widget, content.LayoutRect); content.InvalidateArrange(); }
            }
        }
        // The outer allocation is the full client size, never the inset content size.
        // This also works when Content is not itself a Layout.
        host.SizeAllocated = (width, height) =>
        {
            var clientWidth = Dpi.ToDip(width, window);
            var clientHeight = Dpi.ToDip(height, window);
            using (WindowLayout.BeginUpdate(v))
            {
                if (v.ClientWidth != clientWidth) v.ClientWidth = clientWidth;
                if (v.ClientHeight != clientHeight) v.ClientHeight = clientHeight;
            }
            v.InvalidateWindowEnvironment();

            // 仅在显式指定诊断文件时记录 GTK 侧的实际单位。Windows 的 HWND 物理尺寸
            // 由 Scripts/probe-gtk4-dpi.ps1 单独读取，避免先假定 GTK 已经或尚未换算 DPI。
            owner.WriteDpiTrace(window, v, width, height);
            owner.ApplyInputRegion();

            // 窗口渐变的角度取决于宽高比。外层宿主始终铺满客户区，
            // 不使用已经扣除 Margin 的内容分配尺寸；CSS 未变时内部跳过重建。
            owner._boxSize = new Size(width, height);
            owner.ApplyBackgroundCss(v, owner.PlatformWindow);
        };
    }

    void WriteDpiTrace(GtkWindow window, IWindow view, int width, int height)
    {
        var path = Environment.GetEnvironmentVariable("MXUI_GTK4_DPI_TRACE_FILE");
        if (string.IsNullOrWhiteSpace(path)) return;

        var surfaceScale = window.GetSurface()?.GetScale();
        var measurements = $"CoreRequested={view.Width}x{view.Height} " +
            $"CoreClient={view.ClientWidth}x{view.ClientHeight} " +
            $"GtkDefault={window.DefaultWidth}x{window.DefaultHeight} " +
            $"GtkAllocation={width}x{height} " +
            $"GtkScaleFactor={window.GetScaleFactor()} " +
            $"GdkSurfaceScale={surfaceScale?.ToString() ?? "unavailable"}";
        if (measurements == _lastDpiTrace) return;

        try
        {
            System.IO.File.AppendAllText(path,
                $"{DateTimeOffset.Now:O} PID={Environment.ProcessId} {measurements}{Environment.NewLine}");
            _lastDpiTrace = measurements;
        }
        catch (System.IO.IOException) { /* Diagnostic output must not break the UI. */ }
        catch (UnauthorizedAccessException) { /* An unwritable trace path is not fatal. */ }
        catch (ArgumentException) { /* An invalid opt-in path is not fatal. */ }
        catch (NotSupportedException) { /* An unsupported opt-in path is not fatal. */ }
    }
    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;
        // Core 的显示密度是 Windows 设备像素 / DIP，不是 GTK 的 widget scale。
        r.TrySetResult(Displays.CurrentFor(GetWindow(h))?.Density ?? (float)Dpi.OsScale);
    }

    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is CurrentDisplayRequest request) request.TrySetResult(Displays.CurrentFor(GetWindow(h)));
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        switch (v.WindowState)
        {
            case WindowState.Normal:
                if (w.Maximized) w.Unmaximize();
                if (IsMinimized(w)) w.Unminimize();
                break;
            case WindowState.Minimized:
                if (!IsMinimized(w)) w.Minimize();
                break;
            case WindowState.Maximized:
                if (!w.Maximized) w.Maximize();
                break;
        }
    }

    /// <summary>
    /// 读取窗口是否处于最小化。Gtk.Window 没有 IsMinimized 之类的属性，
    /// 最小化状态只存在于 GdkToplevel 的状态位中；窗口尚未 realize（拿不到 surface）时无从判断，
    /// 按"未最小化"处理。
    /// </summary>
    static bool IsMinimized(GtkWindow window)
    {
        if (window.GetSurface() is not Gdk.Toplevel toplevel) return false;
        return (toplevel.GetState() & Gdk.ToplevelState.Minimized) == Gdk.ToplevelState.Minimized;
    }

    // GTK4 删除了 gtk_window_set_keep_above 以及 Gdk.Window 层的全部 z-order 控制，
    // 置顶能力下沉到合成器（X11 的 _NET_WM_STATE_ABOVE / Wayland 无对应协议）。
    // Gtk.Window 上没有任何等价 API，保持空实现。
    static void MapTopMost(IWindowHandler h, IWindow v) { }

    // GTK4 删除了 gtk_window_set_skip_taskbar_hint。任务栏可见性改由桌面环境按 application-id
    // 与 .desktop 文件决定，应用层无法直接控制，保持空实现。
    static void MapShowInTaskbar(IWindowHandler h, IWindow v) { }

    static void MapIcon(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        // GTK4 的窗口图标只接受"主题图标名"（Gtk.Window:icon-name），不再像 GTK3 那样能直接塞
        // GdkPixbuf，因此 ImageSource 的 Bytes / Stream 两种形式没有对应能力，无法映射。
        // Path 形式可以折算：把图标所在目录追加进 IconTheme 的搜索路径，再用去掉扩展名的
        // 文件名当图标名。副作用是该目录对同一 display 上的所有窗口可见（IconTheme 是 display 级的）。
        // 资源名形态（ImageSource.Asset）会先被 ToLocalFilePath 换算成绝对路径，
        // 于是与 Path 形态同路 —— 见下面那段的说明。
        if (v.Icon?.ToLocalFilePath() is not { Length: > 0 } path) return;

        var iconName = System.IO.Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrEmpty(iconName)) return;

        var directory = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            var display = w.GetDisplay();
            // 窗口尚未 realize 时理论上可能拿不到 display；拿到就拿，拿不到直接跳过图标设置。
            if (display is not null)
                IconTheme.GetForDisplay(display).AddSearchPath(directory);
        }

        if (w.IconName != iconName) w.IconName = iconName;
    }

    static void MapMinSize(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        // GTK4 删除了 Gdk.Geometry 与 gtk_window_set_geometry_hints，改用 widget 级的
        // 尺寸请求：GtkWidget:width-request / height-request 在 toplevel 上正好是"窗口最小尺寸"
        // 语义（0 表示不约束），这是 GTK4 官方推荐的替代路径。
        int minW = v.MinWidth > 0 ? Dpi.ToGtkSize(v.MinWidth, w) : 0;
        int minH = v.MinHeight > 0 ? Dpi.ToGtkSize(v.MinHeight, w) : 0;

        w.GetSizeRequest(out int currentW, out int currentH);
        if (currentW != minW || currentH != minH) w.SetSizeRequest(minW, minH);
    }

    // GTK4 连同 Gdk.Geometry 一起删除了最大尺寸约束，且没有任何等价物：
    // CSS 的 max-width / max-height 只约束控件布局分配，对用户拖拽调整 toplevel 尺寸不生效。
    // 保持空实现，宁可"明确不支持"也不做看似生效实则无效的映射。
    static void MapMaxSize(IWindowHandler h, IWindow v) { }

    // —— P1 外观 / 尺寸 / 启动位置 ——
    static void MapResizeMode(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        bool resizable = v.ResizeMode switch
        {
            ResizeMode.NoResize => false,
            ResizeMode.CanMinimize => false,
            _ => true,
        };

        if (w.Resizable != resizable) w.Resizable = resizable;
        if (h is WindowHandler handler && handler._titleBarControls is { } controls)
            handler.ApplyTitleBarButtons(controls, v);
    }

    static void MapWindowStyle(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        // GTK4 删除了 gtk_window_set_type_hint 与 Gdk.WindowTypeHint，
        // Dialog / Utility 这类类型提示不再存在，只剩 Decorated 一个可映射维度。
        bool decorated = v.WindowStyle != WindowStyle.None;
        decorated = (decorated || WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible) && WindowTitleBarPolicy.IsVisible(v) && !(h is WindowHandler { _clientTitleBar: true });
        if (w.Decorated != decorated) w.Decorated = decorated;
        if (h is WindowHandler { _clientTitleBar: true } owner) owner.SyncTitleBarOverlay(w, v);
        if (h is WindowHandler handler) handler.ApplyInputRegion();
    }

    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        // 窗口级不透明度直接映射到 GtkWidget:opacity（该属性 GTK4 仍然保留）。
        var op = v.Opacity;
        if (op < 0.0) op = 0.0;
        if (op > 1.0) op = 1.0;
        if (Math.Abs(w.Opacity - op) > 1e-6) w.Opacity = op;
    }

    // GTK4 删除了 Gtk.WindowPosition 与 gtk_window_set_position：初始位置完全交给合成器，
    // 应用层已无法指定（X11 下也要与 WM 协商）。保持空实现。
    static void MapStartPosition(IWindowHandler h, IWindow v) { }

    // —— P2 Core：控制按钮 + 近似属性 ——
    static void MapControlBox(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;

        // 自定义标题栏活着时，"控制按钮区"落到 WindowControls 的装饰布局上 ——
        // 原生的 Decorated 近似反而会把整个 CSD 标题栏（连同标题带）藏掉。
        if (h is WindowHandler titleBarAware && titleBarAware._titleBarControls is { } controls)
        {
            titleBarAware.ApplyTitleBarButtons(controls, v);
            return;
        }

        // GTK4 的窗口装饰要么由服务端（WM）绘制，要么由客户端 HeaderBar / Gtk.WindowControls 绘制，
        // 没有"整块控制按钮区开关"的公开 API。沿用 GTK3 的近似做法：用 Decorated 表达"有无装饰"。
        var decorated = (v.ControlBox || WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible) && WindowTitleBarPolicy.IsVisible(v) && !(h is WindowHandler { _clientTitleBar: true });
        if (w.Decorated != decorated) w.Decorated = decorated;
    }

    static void MapMaximizeBox(IWindowHandler h, IWindow v)
    {
        var w = GetWindow(h);
        if (w is null || v is null) return;
        if (h is WindowHandler handler && handler._titleBarControls is { } controls) { handler.ApplyTitleBarButtons(controls, v); return; }
        // 没有单独控制"最大化按钮"的 API（按钮由 WM / 主题绘制）。
        // 沿用 GTK3 的近似：把"允许最大化"折算为"允许缩放"。
        if (v.MaximizeBox && !w.Resizable) w.Resizable = true;
    }

    // 与最大化同理：GTK4 没有单独控制"最小化按钮"的 API，保持空实现。
    static void MapMinimizeBox(IWindowHandler h, IWindow v) { if (h is WindowHandler handler && handler._titleBarControls is { } controls) handler.ApplyTitleBarButtons(controls, v); }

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
    // window，且顶层背景由 GTK 自己画出来 —— 不像自研容器那样要 .brush-host class + OnDrawn。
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

    // 已应用的那段 CSS。尺寸变化会走到重算逻辑，而重挂 provider 需要重新解析一遍 CSS ——
    // 内容没变就整段跳过。
    string? _appliedCss;

    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyBackgroundCss(v, handler.PlatformWindow);
    }

    /// <summary>
    /// 按当前填充 / Backdrop / 客户区尺寸重新生成窗口 CSS 并应用。
    /// 两者共用同一张样式表，因此合成后再一次性下发 —— 否则后映射的那个会覆盖掉前一个
    /// （GTK3 版本每次映射都新挂一个 provider，最终是哪条生效取决于映射顺序）。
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
    /// 挂载点与客户区回写同一个位置（GTK4 没有窗口级的 size-allocate 信号，
    /// 内容宿主铺满窗口，它的 SizeAllocated 就是窗口客户区尺寸的来源）。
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

        // 没有显式填充时才考虑材质。GTK4 没有 Mica / Acrylic 这类合成器材质接口，
        // Backdrop 能落地的只有 Transparent。
        if (css is null && _background is null && virtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            css = "window { background-color: transparent; background-image: none; } window > contents { background: transparent; } window decoration { background: transparent; box-shadow: none; }";
        }

        // 其他材质类型：GTK4 无对应实现，保持默认外观。
        if (css == _appliedCss) return;
        _appliedCss = css;

        ApplyCss(window, css);
    }

    /// <summary>
    /// 把一段 CSS 应用到指定窗口；css 为 null 表示撤下之前应用的样式。
    /// 窗口由调用方传入而不是内部取 PlatformWindow 属性 —— 断开连接时该属性已被基类置空。
    /// </summary>
    void ApplyCss(GtkWindow? window, string? css)
    {
        if (window is null) return;

        if (_backgroundProvider is not null)
        {
            window.GetStyleContext().RemoveProvider(_backgroundProvider);
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (string.IsNullOrEmpty(css)) return;

        var provider = Gtk.CssProvider.New();
        provider.LoadFromString(css);
        window.GetStyleContext().AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _backgroundProvider = provider;
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        // GTK4 没有合成器材质接口：Mica / Acrylic 一类一律不支持，只支持纯色与透明。
        bool supported = q.Kind switch
        {
            WindowBackdropKind.None => true,
            WindowBackdropKind.Solid => true,
            WindowBackdropKind.Transparent => true,
            _ => false,
        };
        q.TrySetResult(supported);
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    // GTK4 把 GTK3 的 shape / input-shape API 全部移除了（TopMost / SkipTaskbar 同批
    // 被移除，见上方各空映射的注释），窗口几何在 CSD + 合成器协议下不可定制。
    // 异形观感走"逐像素透明 + 内容层画形状"那条路：Backdrop = Transparent + 内容
    // 自绘圆角 —— 那是应用层组合，不是本属性承诺的系统级能力，所以这里一律报 false，
    // 让调用方按能力协商降级（与 IsInputTransparent 在 GTK4 上的空实现同一决策）。
    // Wayland layer-shell 若将来落地，可在此重新评估。
    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(q.Kind == WindowShapeKind.InputRegion && GetWindow(h)?.GetDisplay().SupportsInputShapes() == true);
    }

    static void MapCanActivate(IWindowHandler handler, IWindow view)
    {
        if (handler is WindowHandler bridge && GetWindow(handler) is { } window && window.GetVisible() &&
            view is IWindowActivationPolicy policy)
            bridge._activationHints.UpdateInputPolicy(window, window.GetModal() || policy.CanActivate);
    }

    // —— 命令映射 ——
    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        if (GetWindow(h) is { } window && (window.GetModal() || v is not IWindowActivationPolicy { CanActivate: false }))
        {
            if (h is WindowHandler { _redirectTime: > 0 } target) window.PresentWithTime(target._redirectTime);
            else window.Present();
        }
    }
    static void MapClose(IWindowHandler h, IWindow v, object? _)
    {
        if (h is not WindowHandler handler || GetWindow(h) is not { } window) return;
        handler._closingFromCode = true;
        try { window.Close(); }
        finally { handler._closingFromCode = false; }
    }

    private readonly Gtk4ActivationHints _activationHints = new();

    // GTK4 删除了 gtk_widget_show_all：子控件默认可见，Show / Hide 只作用于窗口自身。
    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        MapOwner(h, v); // transient-for before mapping, so the compositor places and stacks it on its owner
        if (h is not WindowHandler handler || GetWindow(h) is not { } window || window.GetVisible()) return;
        ShowPrepared(window, v, activate: false, hints: handler._activationHints);
    }

    internal static void ShowPrepared(GtkWindow window, IWindow view, bool activate, Gtk4ActivationHints? hints = null)
    {
        WindowLayout.PrepareFirstShow(view);
        if ((view.Handler as ViewHandler)?.PlatformView is not { IsDisposed: false, View: GtkWindow current } ||
            !ReferenceEquals(current, window)) return;

        GObject.SignalHandler<Widget>? realized = null;
        if (OperatingSystem.IsLinux() && !window.GetRealized() && !view.IsPlatformInitialized && !view.IsVisible &&
            view.WindowState == WindowState.Normal &&
            view is IWindowSizeToContent { SizeToContent: SizeToContent.Height or SizeToContent.WidthAndHeight } &&
            view is IWindowSizeToContentFrame frame && view.Content is IWindowProvisionalContentMeasure &&
            window.GetDecorated() && window.GetChild() is { } client)
        {
            // The GTK title bar exists once GTK realizes the visible widget, before its first buffer.
            realized = (_, _) =>
            {
                window.Measure(Gtk.Orientation.Vertical, -1, out int outerHeight, out _, out _, out _);
                client.Measure(Gtk.Orientation.Vertical, -1, out int clientHeight, out _, out _, out _);
                if (outerHeight <= clientHeight) return;
                frame.SetInitialSizeToContentFrame(new Size(0, Dpi.ToDip(outerHeight - clientHeight, window)));
                WindowLayout.PrepareFirstShow(view);
            };
            window.OnRealize += realized;
        }
        GObject.SignalHandler<Widget>? setHints = null;
        Action? applyHints = null;
        if (hints is not null && view is IWindowActivationPolicy policy)
        {
            var modal = window.GetModal();
            if (modal && !policy.CanActivate)
                System.Diagnostics.Debug.WriteLine("A native modal dialog ignores Window.CanActivate.");
            var canActivate = modal || policy.CanActivate;
            var showActivated = modal || policy.ShowActivated;
            if (hints.NeedsX11Hints(canActivate, showActivated))
            {
                applyHints = () => hints.Prepare(window, window.GetModal() || policy.CanActivate, showActivated);
                if (window.GetRealized()) applyHints();
                else
                {
                    setHints = (_, _) => applyHints();
                    window.OnRealize += setHints;
                }
            }
        }
        try
        {
            if (activate) window.Present();
            else window.SetVisible(true);
            // GDK initializes WM_HINTS again when it maps an X11 surface.
            // User time is set before map; restore persistent input policy afterward.
            applyHints?.Invoke();
            if (applyHints is null && hints is not null && view is IWindowActivationPolicy currentPolicy)
                hints.UpdateInputPolicy(window, window.GetModal() || currentPolicy.CanActivate);
        }
        finally
        {
            if (setHints is not null) window.OnRealize -= setHints;
            if (realized is not null) window.OnRealize -= realized;
        }
    }

    // GTK transient-for: the window stays above its owner and is placed relative to it by the compositor.
    bool INativeWindowOwner.HasNativeOwner => PlatformWindow?.GetTransientFor() is not null;
    static void MapOwner(IWindowHandler handler, IWindow view)
    {
        if ((handler as ViewHandler)?.PlatformView?.View is not GtkWindow window) return;
        if (view.Owner is not null && NativeWindowOwnership.GetOwner(view) is null) return; // Invalid cycles remain a Core lifecycle concern.
        var owner = (view.Owner?.Handler as ViewHandler)?.PlatformView?.View as GtkWindow;
        if (ReferenceEquals(owner, window)) return;
        if (!ReferenceEquals(window.GetTransientFor(), owner)) window.SetTransientFor(owner);
    }
    static void MapHide(IWindowHandler h, IWindow v, object? _) => GetWindow(h)?.SetVisible(false);

    // —— 事件触发 ——
    /// <summary>
    /// 关闭请求。返回 true 表示"已处理"，阻止 close-request 的默认处理（销毁窗口）。
    /// 注意语义与 GTK3 的 <c>DeleteEventArgs.RetVal</c> 恰好相反，移植时最容易搞反。
    /// </summary>
    bool Window_CloseRequest(GtkWindow sender, EventArgs args)
    {
        if (!_closingFromCode && _blockedBy is { } dialog)
        {
            dialog.Activate();
            return true;
        }
        if (VirtualWindow is not { } virtualView) return false;

        var a = new WindowClosingEventArgs(isCancelable: true);
        virtualView.OnClosing(a);

        if (a.Cancel)
        {
            // 取消关闭：不再往下走默认处理，窗口保留。
            return true;
        }

        virtualView.OnClosed(EventArgs.Empty);
        Gtk4RetiredWidgets.Retire(sender);
        // GTK still needs the widgets during its default close handler. Explicit
        // disconnection consumes the same cleanup and cancels the queued source.
        IViewHandler bridge = this;
        if (ReferenceEquals(bridge.PlatformView?.View, sender) && _closeCleanupSource == 0)
        {
            _closingRenderSurfaces = _renderSurfaces?.ToArray();
            _closeCleanupSource = GLib.Functions.IdleAdd(200, () =>
            {
                _closeCleanupSource = 0;
                bridge.DisconnectHandler();
                return false;
            });
        }
        // 交给默认处理：应用随后移除该窗口，最后一个窗口被移除时主循环退出。
        return false;
    }

    void Window_Map(Widget sender, EventArgs args)
    {
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) && MxuiApplication.SharedApplication is { } app)
        {
            _captionTheme ??= new(app, 4, () => PlatformWindow?.GetSurface() is { } surface ? surface.Handle.DangerousGetHandle() : 0);
            _captionTheme.Refresh();
        }
        if (VirtualWindow is { } model) MapFullScreen(this, model);
        if (VirtualWindow is not { } virtualView) return;

        if (!_loadedRaised)
        {
            _loadedRaised = true;
            virtualView.OnLoaded();
        }

        virtualView.OnShown(EventArgs.Empty);

        // GTK4 没有通用的窗口位置变化信号。只比较原生当前屏幕身份，
        // 不用进程级显示器配置事件冒充窗口换屏，也不改变既有 DPI 布局策略。
        BindDisplayWatch();
        ApplyInputRegion();

        // 平台就绪（契约见 IPlatformInitialized）：窗口已 map ⇒ 全部子控件此时也都已 map，
        // 平台从此答得出固有尺寸。**放在 OnShown 之后** —— 契约承诺它比 Shown 更晚。
        ReportPlatformInitialized();
    }

    /// <summary>
    /// 上报一次「平台就绪」：**先让 Core 重测、再报** —— 顺序是契约的一半
    ///（<c>InvalidateMeasure()</c> 会当场跑完一整趟布局，所以处理器里读到的
    /// <c>DesiredSize</c> / <c>LayoutRect</c> 已是新值；先报后测等于事件白报）。
    /// 每窗口只报一次：<c>map</c> 在隐藏后再显示时会重复触发。
    /// </summary>
    void ReportPlatformInitialized()
    {
        if (_platformInitializedRaised) return;
        _platformInitializedRaised = true;

        VirtualWindow?.InvalidateMeasure();
        VirtualWindow?.OnPlatformInitialized();
    }

    void Window_Unmap(Widget sender, EventArgs args)
    {
        UnbindDisplayWatch();
        _captionTheme?.Dispose();
        _captionTheme = null;
        _inputSurface = 0; _inputApplied = false; _appliedInputRegion = null;
        if (VirtualWindow is not { } virtualView) return;
        virtualView.OnHidden(EventArgs.Empty);
    }

    // GirCore can cache disconnected delegates on the borrowed SurfaceHandle.
    // Retire their managed target before unbinding the native signals.
    private sealed class DisplaySignalCallbacks(WindowHandler owner)
    {
        private WindowHandler? _owner = owner;

        internal void OnEnterMonitor(Gdk.Surface sender, Gdk.Surface.EnterMonitorSignalArgs args)
            => _owner?._displayWatch?.Refresh();

        internal void OnLeaveMonitor(Gdk.Surface sender, Gdk.Surface.LeaveMonitorSignalArgs args)
            => _owner?._displayWatch?.Refresh();

        internal void OnLayout(Gdk.Surface sender, Gdk.Surface.LayoutSignalArgs args)
        {
            if (_owner is not { } handler) return;
            handler._displayWatch?.Refresh();
            _owner?.ApplyInputRegion();
        }

        internal void OnNotify(GObject.Object sender, GObject.Object.NotifySignalArgs args)
        {
            if (_owner is { } handler && args.Pspec?.GetName() is "scale" or "scale-factor")
                handler._displayWatch?.Refresh();
        }

        internal void Retire() => _owner = null;
    }

    // Defer presentation until the compositor has processed this focus change.
    private void RedirectFocus() => Gtk4MainLoopWork.Post(() =>
    {
        if (_blockedBy is not { } dialog || PlatformWindow is not { } window ||
            _displaySurface is not Gdk.Toplevel top || (top.GetState() & Gdk.ToplevelState.Focused) == 0) return;
        if (dialog.Handler is WindowHandler target)
        {
            target._redirectTime = Gtk4ActivationHints.ActivationTime(window);
            try { dialog.Activate(); }
            finally { target._redirectTime = 0; }
        }
        else dialog.Activate();
    });

    void BindDisplayWatch()
    {
        var surface = PlatformWindow?.GetSurface();
        if (surface is null) return;
        if (ReferenceEquals(surface, _displaySurface)) return;
        UnbindDisplayWatch();
        _displayWatch ??= new Gtk4WindowDisplayWatch(
            () => Displays.CurrentIdentity(PlatformWindow),
            () => VirtualWindow?.OnLocationChanged(EventArgs.Empty));
        _displaySurface = surface;
        var callbacks = _displaySignalCallbacks = new DisplaySignalCallbacks(this);
        _enterMonitor = callbacks.OnEnterMonitor;
        _leaveMonitor = callbacks.OnLeaveMonitor;
        _surfaceLayout = callbacks.OnLayout;
        _displaySurfaceNotify = callbacks.OnNotify;
        try
        {
            surface.OnEnterMonitor += _enterMonitor;
            surface.OnLeaveMonitor += _leaveMonitor;
            surface.OnLayout += _surfaceLayout;
            surface.OnNotify += _displaySurfaceNotify;
            _displayWatch.Start();
        }
        catch { UnbindDisplayWatch(); throw; }
    }

    void UnbindDisplayWatch()
    {
        _displaySignalCallbacks?.Retire();
        _displaySignalCallbacks = null;
        _displayWatch?.Stop();
        var surface = _displaySurface;
        _displaySurface = null;
        if (surface is null) return;
        // 保留并成对解除同一 GirCore 信号委托，不销毁窗口持有的 surface。
        var enter = _enterMonitor; var leave = _leaveMonitor;
        var layout = _surfaceLayout; var notify = _displaySurfaceNotify;
        _enterMonitor = null; _leaveMonitor = null; _surfaceLayout = null; _displaySurfaceNotify = null;
        List<Exception>? errors = null;
        void Detach(Action action)
        {
            try { action(); }
            catch (ObjectDisposedException) { /* 原生 surface 已先销毁，不再调用失效句柄。 */ }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (enter is not null) Detach(() => surface.OnEnterMonitor -= enter);
        if (leave is not null) Detach(() => surface.OnLeaveMonitor -= leave);
        if (layout is not null) Detach(() => surface.OnLayout -= layout);
        if (notify is not null) Detach(() => surface.OnNotify -= notify);
        if (errors is not null) throw new AggregateException("GTK4 window display listener cleanup failed.", errors);
    }

    /// <summary>
    /// GTK4 把 GTK3 的 ConfigureEvent / WindowStateEvent / FocusInEvent / FocusOutEvent /
    /// SizeAllocated 全部收敛成了 GObject 的 notify 信号，因此窗口的位置、尺寸、激活态、
    /// 最大化状态都在这一个回调里分派。
    /// </summary>
    /// <remarks>
    /// 已知缺口：<b>最小化无法回报</b>。GTK4 没有任何窗口级属性反映"已最小化"
    /// （状态只在 GdkToplevel 的 state 位里，且变化时不发 notify），所以平台侧最小化后
    /// VirtualView.WindowState 不会同步为 Minimized。
    /// </remarks>
    void Window_Notify(GObject.Object sender, GObject.Object.NotifySignalArgs args)
    {
        if (VirtualWindow is not { } virtualView) return;
        var window = PlatformWindow;
        if (window is null) return;

        switch (args.Pspec?.GetName())
        {
            case "fullscreened":
                FullScreenChanged(window.IsFullscreen(), virtualView);
                SyncTitleBarOverlay(window, virtualView); RefreshTitleBarGeometry();
                break;
            case "maximized":
                virtualView.WindowState = window.Maximized ? WindowState.Maximized : WindowState.Normal;
                break;

            // Gtk.Window:is-active 取代了 GTK3 的 FocusInEvent / FocusOutEvent。
            case "is-active":
                if (window.IsActive)
                {
                    if (_blockedBy is null) virtualView.OnActivated(EventArgs.Empty);
                    else RedirectFocus();
                }
                else
                {
                    // 失焦 = 本应用再也收不到 key-release：清掉跟踪态，
                    // 防止"按住某键切走"留下永远按着的幽灵键（与 GTK3 桥同一处置）。
                    KeyboardState.Clear();
                    virtualView.OnDeactivated(EventArgs.Empty);
                }
                break;

            // GTK4 中 default-width / default-height 会跟随用户拖拽更新。
            // 客户区尺寸由 Layout 的 allocation 回调读取。
            case "default-width":
            case "default-height":
                {
                    // Accessible.GetBounds 不是窗口桌面位置；GTK4 X/Y 仍如实不支持。
                    _displayWatch?.Refresh();
                    virtualView.OnSizeChanged();
                    break;
                }
        }
    }

    static void MapInputTransparent(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler) handler.ApplyInputRegion();
    }
    private nint _inputSurface;
    private WindowInputRegion? _appliedInputRegion;
    private bool _inputApplied, _appliedTransparent, _inputDecorated;
    private int _inputWidth, _inputHeight;
    private Rect _inputClient;
    void ApplyInputRegion()
    {
        if (PlatformWindow?.GetSurface() is not { } surface || VirtualWindow is not { } window) return;
        var handle = surface.Handle.DangerousGetHandle();
        var width = surface.GetWidth(); var height = surface.GetHeight();
        var client = new Rect(0, 0, width, height);
        if (_contentHost?.Widget is { } content && content.GetWidth() > 0 && content.GetHeight() > 0 &&
            content.TranslateCoordinates(PlatformWindow!, 0, 0, out var x, out var y))
        {
            PlatformWindow!.GetSurfaceTransform(out var tx, out var ty);
            client = new Rect(Math.Round(x - tx), Math.Round(y - ty), content.GetWidth(), content.GetHeight());
        }
        if (handle != _inputSurface) { _inputApplied = false; _inputSurface = handle; }
        if (!_inputApplied && WindowInputRegions.GetEffective(window) is null && !window.IsInputTransparent) return;
        var decorated = PlatformWindow!.Decorated || window.TitleBarContent is not null;
        if (_inputApplied && ReferenceEquals(WindowInputRegions.GetEffective(window), _appliedInputRegion) &&
            window.IsInputTransparent == _appliedTransparent && width == _inputWidth && height == _inputHeight && client.Equals(_inputClient) && _inputDecorated == decorated) return;
        Gtk4InputRegion.Apply(surface, WindowInputRegions.GetEffective(window), window.IsInputTransparent, client, decorated);
        _appliedInputRegion = WindowInputRegions.GetEffective(window); _appliedTransparent = window.IsInputTransparent;
        _inputWidth = width; _inputHeight = height; _inputClient = client; _inputDecorated = decorated;
        _inputApplied = WindowInputRegions.GetEffective(window) is not null || window.IsInputTransparent;
    }
    // —— 自定义标题栏（模型 B：标题带由 Core 布局，系统按钮保留）——
    //
    // 本平台的落地通路（CSD，全版本可用）。刻意<b>不走 GtkHeaderBar</b>：
    // 它的 title 槽（GtkCenterLayout）以"标题居中"为第一要务，宽度对称收缩 ——
    // custom title 永远拿不到从左缘到系统按钮之间的整条带宽，标题带布局会被掐头。
    // 所以自组标题栏，每个部件只承担一件事：
    //
    //   Gtk.WindowHandle          整条标题带的拖拽语义（gtk_window_handle_new）；
    //   └ Gtk.Box(横)             布局载体；
    //      ├ Layout.Widget        标题带宿主（GTK4 的帧宿主，SetHexpand 吃满
    //      │                      Box 里系统按钮之外的全部剩余宽度 —— gtkcenterlayout.c：
    //      │                      无 center 子元素时 start 侧 expand 子元素拿走全部余量）；
    //      └ Gtk.WindowControls   系统最小化/最大化/关闭按钮（End 侧），由 GTK 绘制与命中。
    //
    // 结构上不需要包裹层：GTK 的 titlebar 与 window.Child 是两条独立通道，内容根原地不动
    // （MapContent 照旧），而且 GTK4 自动把 window.Child 分配在 titlebar 之下 ——
    // 内容宿主（铺满窗口的 Layout）的 allocation 天然不含标题带，ClientWidth/Height 无需修正。
    // 高度：标题带由 WindowControls 的自然高度撑出，notify "allocated-height" 回写 Core。

    /// <summary>CSD 拖拽带（即标题栏根）。null = 自定义标题栏未启用。</summary>
    Gtk.WindowHandle? _titleBarHandle;

    /// <summary>标题栏根里的横向布局载体。</summary>
    Gtk.Box? _titleBarBox;

    /// <summary>系统按钮区（min / max / close）。</summary>
    Gtk.WindowControls? _titleBarControls;

    /// <summary>标题带宿主（GTK4 的帧宿主）。</summary>
    Layout? _titleBarHost;

    // 显式保存委托实例：GTK 的信号订阅需要成对退订，而方法组每转换一次都会产生新的委托，
    // 只写 `_titleBarBox.OnNotify -= ...` 是退订不掉的（与本文件顶部的 _onNotify 同一条理由）。
    GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _onTitleBarNotify;

    static void MapTitleBarOptions(IWindowHandler h, IWindow v)
    {
        MapWindowStyle(h, v);
        MapTitleBarContent(h, v);
        if (h is WindowHandler handler) { handler.RefreshTitleBarOptions(v); handler.RefreshTitleBarGeometry(); }
    }

    void RefreshTitleBarOptions(IWindow v)
    {
        if (_titleBarBox is { } box)
            box.SetSizeRequest(-1, v.TitleBarContent is not null && v.RequestedTitleBarHeight > 0 ? Dpi.ToGtkSize(v.RequestedTitleBarHeight, box) : -1);
        if (_titleBarControls is { } controls) ApplyTitleBarButtons(controls, v);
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
        // gtk_window_set_titlebar + WindowHandle + WindowControls 是 GTK4 的正式 CSD API。
        q.TrySetResult(true);
    }

    /// <summary>
    /// 装配自定义标题栏。幂等 —— 已装配时只做标题带内容的换绑。
    /// </summary>
    void ApplyTitleBar(GtkWindow w, IWindow v)
    {
        if (_titleBarHandle is null)
        {
            _clientTitleBar = w.GetRealized();
            var barHost = new Layout();
            barHost.Widget.SetHexpand(true);
            barHost.Widget.Valign = Gtk.Align.Fill;

            var controls = Gtk.WindowControls.New(Gtk.PackType.End);
            // 装配晚于 ControlBox 映射时补齐一次对齐（此后 MapControlBox 直接走 ApplyTitleBarButtons）。
            ApplyTitleBarButtons(controls, v);

            var box = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);
            box.Append(barHost.Widget);
            box.Append(controls);

            var handle = Gtk.WindowHandle.New();
            handle.Child = box;

            _titleBarHost = barHost;
            barHost.SizeAllocated = (_, _) => RefreshTitleBarGeometry();
            _titleBarControls = controls;
            _titleBarBox = box;
            _titleBarHandle = handle;

            // 标题带高度只能实测：它由 WindowControls 的自然高度撑出，随主题 / DPI 变。
            // GTK4 把尺寸变化收敛成 GObject notify（GTK3 的 SizeAllocated 已删除），
            // "allocated-height" 就是本平台"分配完成"的那条通知。
            _onTitleBarNotify = TitleBarBox_Notify;
            box.OnNotify += _onTitleBarNotify;

            // 设置 titlebar 即切换到 CSD：GTK4 自动把 window.Child 分配到标题栏之下。
            var slot = _titleBarSlot = Gtk.Box.New(Gtk.Orientation.Vertical, 0);
            slot.Append(handle); if (!_clientTitleBar) w.SetTitlebar(slot);
        }

        // 标题带内容挂到宿主上。它不在任何容器的 Children 里（是窗口的直属属性），
        // 所以由本 handler 负责挂载 —— 与 MapContent 挂 Content 是同一份职责。
        if (_defaultTitleLabel is { } defaultLabel)
        {
            _titleBarBox?.Remove(defaultLabel); defaultLabel.Dispose(); _defaultTitleLabel = null;
            if (_titleBarHost is { } restoredHost && restoredHost.Widget.Parent is null) _titleBarBox?.Prepend(restoredHost.Widget);
        }
        RefreshTitleBarOptions(v);
        SyncTitleBarOverlay(w, v);
        if (v.TitleBarContent?.Handler?.PlatformView?.View is Widget titleUi && _titleBarHost is { } host)
        {
            bool attached = host.Widget.GetFirstChild() == titleUi;
            if (!attached)
            {
                host.Clear();
                host.Add(titleUi, -1);
            }
        }
    }

    /// <summary>
    /// 把 Core 的"控制按钮区 + 最大化 + 最小化"落到 <see cref="Gtk.WindowControls"/> 的
    /// <b>装饰布局串</b>上。
    ///
    /// <para>
    /// <b>为什么不是 ShowTitleButtons</b>：那是 <c>Gtk.HeaderBar</c> 的属性，
    /// <c>Gtk.WindowControls</c> 没有它（本桥刻意不走 HeaderBar，见上面的通路说明）。
    /// WindowControls 表达"显示哪几枚按钮"的唯一入口是 <c>decoration-layout</c> ——
    /// 一个逗号分隔的按钮名串，空串即"一枚都不显示"。
    /// </para>
    ///
    /// <para>
    /// 顺序沿用 WindowControls 的默认观感：最小化在最左、关闭在最右。
    /// 只改右侧这一串（本桥的 controls 是 <c>PackType.End</c>）。
    /// </para>
    /// </summary>
    void ApplyTitleBarButtons(Gtk.WindowControls controls, IWindow v)
    {
        // 注意这里不用 _titleBarControls 做守卫：ApplyTitleBar 在装配中途（字段尚未赋值）
        // 就会调进来做首次对齐，以参数为准。

        var visible = WindowTitleBarPolicy.NativeVisible(v);
        var enabled = WindowTitleBarPolicy.Enabled(v);
        var parts = new List<string>();
        if ((visible & WindowCaptionButtons.Minimize) != 0) parts.Add("minimize");
        if ((visible & WindowCaptionButtons.Maximize) != 0) parts.Add("maximize");
        if ((visible & WindowCaptionButtons.Close) != 0) parts.Add("close");
        string layout = ":" + string.Join(",", parts);
        if (controls.GetDecorationLayout() != layout) controls.SetDecorationLayout(layout);
        void Visit(Widget widget)
        {
            if (widget is Gtk.Button button)
            {
                var role = button.HasCssClass("close") ? WindowCaptionButtons.Close :
                    button.HasCssClass("minimize") ? WindowCaptionButtons.Minimize :
                    button.HasCssClass("maximize") ? WindowCaptionButtons.Maximize : WindowCaptionButtons.None;
                if (role != WindowCaptionButtons.None) button.Sensitive = (enabled & role) != 0;
            }
            for (var child = widget.GetFirstChild(); child is not null; child = child.GetNextSibling()) Visit(child);
        }
        Visit(controls);
    }

    /// <summary>
    /// 摘下自定义内容并恢复原生标题与按钮，保留已显示窗口的 CSD 槽位。
    /// 标题带内容与内容根都属于用户的视图树，只摘引用、不销毁。
    /// </summary>
    void RemoveTitleBar(GtkWindow w, IWindow v)
    {
        if (_titleBarHandle is null) return;
        if (!_clientTitleBar) ReleaseTitleBarOverlay(w);

        if (_titleBarHost is { } host)
        {
            host.Clear();
            if (host.Widget.Parent == _titleBarBox) _titleBarBox?.Remove(host.Widget);
        }
        if (!_clientTitleBar && _titleBarHandle.Parent is null) _titleBarSlot?.Append(_titleBarHandle);
        if (_defaultTitleLabel is null)
        {
            var label = _defaultTitleLabel = Gtk.Label.New(v.Title ?? "");
            label.SetHexpand(true); _titleBarBox?.Prepend(label);
        }
        // Drawing caption buttons suppress native WindowControls. Returning to
        // the system title must immediately restore visibility and enabled state.
        RefreshTitleBarOptions(v);
        SyncTitleBarOverlay(w, v);
        _titleBarSlot?.SetVisible(!_clientTitleBar && WindowTitleBarPolicy.IsVisible(v));
        v.TitleBarHeight = 0d; v.TitleBarLayout = default;
    }

    /// <summary>
    /// 标题栏根的 notify 分派：allocated-height = 标题带实测高度（GTK widget 单位，
    /// 回写 Core 前经 DPI 换算）。高度一变，标题带与内容都要
    /// 按新约束重排 —— InvalidateMeasure 走 Core 的 MeasureOverride（TitleBarHeight
    /// 是标题带的高度约束量）。
    /// </summary>
    void TitleBarBox_Notify(GObject.Object sender, GObject.Object.NotifySignalArgs args)
    {
        if (args.Pspec?.GetName() is not ("allocated-height" or "allocated-width" or "width" or "height")) return;
        RefreshTitleBarGeometry();
    }
    void RefreshTitleBarGeometry()
    {
        if (VirtualWindow is not { } v || _titleBarBox is not { } box) return;
        if (v.TitleBarContent is null) { v.TitleBarHeight = 0; v.TitleBarLayout = default; return; }

        if (!WindowTitleBarPolicy.IsVisible(v)) { v.TitleBarHeight = 0; v.TitleBarLayout = default; return; }
        int height = box.GetAllocatedHeight();
        if (height <= 0) return;
        var logicalHeight = Dpi.ToDip(height, box);
        if (_titleBarHost is { } host)
        {
            host.Widget.TranslateCoordinates(box, 0, 0, out var x, out var y);
            var content = new Rect(Math.Max(0, Dpi.ToDip(x, box)), Math.Max(0, Dpi.ToDip(y, box)),
                Math.Max(0, Dpi.ToDip(host.Widget.GetAllocatedWidth(), box)), Math.Max(0, Dpi.ToDip(host.Widget.GetAllocatedHeight(), box)));
            var width = Dpi.ToDip(box.GetAllocatedWidth(), box);
            v.TitleBarLayout = new WindowTitleBarLayout(logicalHeight, content,
                content.Right < width ? new Rect(content.Right, 0, Math.Max(0, width - content.Right), logicalHeight) : Rect.Zero);
        }
        if (_titleBarControls is { } controls) ApplyTitleBarButtons(controls, v);
        if (Math.Abs(v.TitleBarHeight - logicalHeight) > 0.01d)
        {
            v.TitleBarHeight = logicalHeight;
            v.InvalidateMeasure();
        }
    }

    // —— 键盘（B 通道：窗口级按键 → Core 路由）——
    //
    // 职责边界与其它桥一致：桥只把原生按键原样译好上报，并按 Core 的裁决决定
    // 要不要让事件继续传播；焦点、冒泡、Tab 遍历都在 Core 里。

    /// <summary>
    /// 按键下行。返回 <c>true</c> = 事件已被消费，GTK4 不再继续传播、也不做默认处理
    /// （GirCore 的 <c>OnKeyPressed</c> 是"带返回值信号"，返回值就是 <c>RetVal</c>）。
    /// </summary>
    bool Window_KeyPressed(Gtk.EventControllerKey sender, Gtk.EventControllerKey.KeyPressedSignalArgs args)
        => RouteKeyPressed(VirtualWindow, args.Keyval, args.State);

    internal static bool RouteKeyPressed(IWindow? window, uint keyval, Gdk.ModifierType state)
    {
        // GTK 的自动重复是"再来一次 press"（不像 Win32 在消息里带重复位），
        // 所以 IsRepeat 恒 false —— 如实报"平台给不出"，不猜。
        var e = new KeyEventArgs(
            Gtk4KeyMap.ToKey(keyval),
            Gtk4KeyMap.ToModifiers(state),
            isRepeat: false);

        KeyboardState.Press(e.Key);
        window?.OnKeyDown(e);
        return e.Handled;
    }

    /// <summary>
    /// 按键抬起。GTK4 的 <c>key-released</c> 没有返回值（无法拦截）——
    /// 这没问题：拦截语义只对"按下"有意义，抬起时 Core 也只走通知路径。
    /// 参数与按下同形（<c>Keyval</c> / <c>Keycode</c> / <c>State</c>），所以能正常清理跟踪态。
    /// </summary>
    void Window_KeyReleased(Gtk.EventControllerKey sender, Gtk.EventControllerKey.KeyReleasedSignalArgs args)
        => RouteKeyReleased(VirtualWindow, args.Keyval, args.State);

    internal static void RouteKeyReleased(IWindow? window, uint keyval, Gdk.ModifierType state)
    {
        var e = new KeyEventArgs(
            Gtk4KeyMap.ToKey(keyval),
            Gtk4KeyMap.ToModifiers(state),
            isRepeat: false);

        KeyboardState.Release(e.Key);
        window?.OnKeyUp(e);
    }

}
