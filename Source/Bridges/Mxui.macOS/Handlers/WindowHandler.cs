using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<AppKit.NSWindow>>;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.macOS;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<NSWindow>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter, IScreenCoordinateMapper, INativeWindowOverlayHost, INativeWindowOwner
{
    private AppleApplicationAppearance? _appearance;

    internal static NSAppearance? AppearanceFor(bool? dark) => dark is null ? null :
        NSAppearance.GetAppearance(dark.Value ? NSAppearance.NameDarkAqua : NSAppearance.NameAqua);

    private MxuiWindowDelegate? _delegate;
    private MacWindowResize? _chromeResize;

    /// <summary>键盘（B 通道）的本地事件监视器句柄；null = 未挂。见 <see cref="ConnectHandler"/>。</summary>
    private NSObject? _keyMonitor;

    /// <summary>「平台就绪」是否已报过（只报一次，契约见 <c>IPlatformInitialized</c>）。</summary>
    private bool _platformInitializedRaised;

    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 AppKit 落地：<b>两个方向都是无操作</b>。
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
    /// <see cref="IScreenCoordinateMapper"/> 的 AppKit 落地：把 <c>Poll()</c> 报出的屏幕坐标
    /// （<b>左下原点</b>）换算成本窗口客户区的本地坐标（<b>左上原点、DIP</b>）。
    ///
    /// <para>
    /// <b>两步换算，两步都交给 AppKit</b>：
    /// <list type="number">
    /// <item><c>NSWindow.ConvertPointFromScreen</c> —— 屏幕坐标 → 窗口基坐标。
    /// 这一步把"窗口外框原点"的问题一并解决（<c>IWindow.X/Y</c> 是外框原点，与客户区差一条标题栏，
    /// 而这里直接得到窗口基坐标，不需要减任何东西）。</item>
    /// <item><c>NSView.ConvertPointFromView(…, null)</c> —— 窗口基坐标 → 目标视图本地坐标。
    /// 传 <c>null</c> 即"从窗口基坐标换算"，与本桥事件通道
    /// （<c>MxuiContainerView.MakeArgs</c> 里的 <c>ConvertPointFromView(e.LocationInWindow, null)</c>）
    /// <b>完全同一条路</b> —— 两条通道的坐标因此不会各说各话。</item>
    /// </list>
    /// 两步串联之所以成立，是因为 AppKit 这两个 API 吃的是<b>同一个</b>窗口基坐标系
    /// （接口注释里"桥天然知道两边同空间"那条约定在这里的具体形态）。
    /// </para>
    ///
    /// <para>
    /// <b>目标视图按"自定义标题栏是否启用"二选一 —— 这是本平台唯一真正的坑</b>：
    /// <list type="bullet">
    /// <item><b>未启用</b>：内容是 <c>NSWindow.ContentView</c> 的直接子视图，
    /// 而 ContentView 是<b>普通 NSView</b>（<c>IsFlipped = false</c>，Y 向上），
    /// 所以拿到的 Y 要按 <c>Bounds.Height</c> 翻一次。</item>
    /// <item><b>已启用</b>：内容挂在 chrome 结构的<b>内容宿主</b>上（<c>MxuiContainerView</c>，
    /// <c>IsFlipped = true</c>，Y 向下），且它的起点正好是"标题带下方" ——
    /// 与 <c>OnDidResize</c> 回写的 <c>ClientHeight</c>（表面高 − 标题带高）同口径，
    /// 于是<b>不需要</b>再补标题带高度，翻转也<b>不需要</b>做。</item>
    /// </list>
    /// 下面按 <c>IsFlipped</c> 统一判一次，而不是按"走了哪条分支"写死 ——
    /// 将来多一种宿主类型也不会漏掉翻转。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：AppKit 的 point 与 Core 的 DIP 同系（都是与物理像素无关的逻辑单位），
    /// 所以这里<b>不做</b>任何缩放换算 —— 与 WinForms（物理像素，必须除 DPI）截然不同。
    /// </para>
    ///
    /// <para>
    /// 窗口还没创建 / 客户区还没建立时返回 <c>null</c>（不抛、不用 (0,0) 冒充）。
    /// </para>
    /// </summary>
    public Point? ScreenToLocal(double screenX, double screenY)
    {
        var window = PlatformView?.View;
        if (window is null) return null;

        // 自定义标题栏启用时，内容是挂在内容宿主上的（见 ApplyTitleBar）：
        // 那时"客户区原点"= 内容宿主原点；否则就是 ContentView 原点。
        var target = _contentHost ?? window.ContentView;
        if (target is null) return null;

        // ① 屏幕坐标（左下原点）→ 窗口基坐标。
        var windowPoint = window.ConvertPointFromScreen(
            new CGPoint((nfloat)screenX, (nfloat)screenY));

        // ② 窗口基坐标 → 目标视图本地坐标。
        var local = target.ConvertPointFromView(windowPoint, null);

        // ③ 未翻转的宿主给的是左下原点，Core 要的是左上原点。
        double y = target.IsFlipped ? (double)local.Y : (double)(target.Bounds.Height - local.Y);

        return new Point((double)local.X, y);
    }

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.Title)] = MapTitle,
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
        // 桌面挂件骨架 ①：输入命中
        [nameof(IWindow.IsInputTransparent)] = MapInputTransparent,
        [nameof(IWindow.InputRegion)] = MapInputRegion,
        // 窗口形状 ①：圆角。内容视图层裁剪（本平台没有合成器圆角开关，AppKit 走 layer）
        [nameof(IWindow.CornerRadius)] = MapCornerRadius,
        // 自定义标题栏（模型 B）。排在 Content 之后：装配时要搬运已挂载的内容根。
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
        [WindowMoveRequest.Command] = MapBeginMove,
        [TrayCommands.RefreshMenu] = MapRefreshNativeMenu,
        [WindowPresentationRecoveryRequest.Command] = static (h, _, args) =>
        {
            if (args is WindowPresentationRecoveryRequest request && h is WindowHandler handler && h.PlatformView?.View is { } window)
            { handler.ConfigureInputRegion(); handler.OnDidResize(window); request.TrySetResult(true); }
        },
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [WindowChromeRequest.Command] = MapWindowChrome,
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        // 屏幕：只剩这一条跟窗口有关 —— 枚举 / 点查询 / 变化通知都是操作系统级能力，
        // 挂在 MxuiApplication.SharedApplication.Displays 上（由 DisplayProvider 注册），
        // 不经这条通道。落地细节（翻 Y、工作区）见 Displays.cs。
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = static (_, window, args) => WindowEnvironmentRequest.MapContent(window, args),
        [nameof(IWindow.Activate)] = MapActivate,
        [WindowInputBlockRequest.Command] = MapInputBlock,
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
            WindowFeatures.SystemMenu | WindowFeatures.WholeWindowInputTransparency | WindowFeatures.InputRegion | WindowFeatures.CaptionButtonPlacement;
        if (v.IsBackdropSupported(WindowBackdropKind.Transparent)) features |= WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces;
        if (v.IsShapeSupported(WindowShapeKind.Region)) features |= WindowFeatures.ShapeRegion;
        if (v.IsShapeSupported(WindowShapeKind.RoundedCorners)) features |= WindowFeatures.RoundedCorners;
        request.TrySetResult(new("macOS", features, WindowCaptionButtons.All,
            transparencyRequiresBorderless: false, inputRegionRequiresGpu: false, inputRegionRequiresTransparency: false,
            notes: "Input regions use AppKit mouse monitoring; atomic touch/pen pass-through is unavailable."));
    }

    static void MapBeginMove(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowMoveRequest request || request.Pointer.NativeEvent is not NSEvent pointer || h.PlatformView?.View is not NSWindow window) return;
        request.TrySetResult(true);
        window.PerformWindowDrag(pointer);
    }
    static void MapWindowChrome(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowChromeRequest request || h is not WindowHandler owner || h.PlatformView?.View is not NSWindow window) return;
        if (request.Action == WindowChromeAction.Settings)
        { request.DoubleClickMilliseconds = NSEvent.DoubleClickInterval * 1000; request.TrySetResult(true); return; }
        if (request.Pointer.NativeEvent is not NSEvent pointer) return;
        if (request.Action == WindowChromeAction.DoubleClick)
        {
            var action = NSUserDefaults.StandardUserDefaults.StringForKey("AppleActionOnDoubleClick");
            if (string.Equals(action, "Minimize", StringComparison.OrdinalIgnoreCase))
            { if ((WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Minimize) != 0) v.WindowState = WindowState.Minimized; }
            else if (!string.Equals(action, "None", StringComparison.OrdinalIgnoreCase) && (WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Maximize) != 0) v.WindowState = v.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            request.TrySetResult(true); return;
        }
        if (request.Action == WindowChromeAction.Resize)
        { owner._chromeResize?.Dispose(); owner._chromeResize = new(window, request.Role); request.TrySetResult(true); return; }
        if (window.ContentView is not { } view) return;
        using var menu = new NSMenu();
        var enabled = WindowTitleBarPolicy.Enabled(v);
        menu.AutoEnablesItems = false;
        menu.AddItem(new NSMenuItem("Minimize", "", (_, _) => window.PerformMiniaturize(null)) { Enabled = (enabled & WindowCaptionButtons.Minimize) != 0 });
        menu.AddItem(new NSMenuItem("Zoom", "", (_, _) => window.Zoom(null)) { Enabled = (enabled & WindowCaptionButtons.Maximize) != 0 });
        menu.AddItem(new NSMenuItem("Close", "", (_, _) => window.PerformClose(null)) { Enabled = (enabled & WindowCaptionButtons.Close) != 0 });
        NSMenu.PopUpContextMenu(menu, pointer, view); request.TrySetResult(true);
    }

    protected override PlatformView<NSWindow> CreatePlatformElement()
    {
        NSWindow window = VirtualView is IWindowActivationPolicy { CanActivate: false }
            ? new MxuiNonactivatingPanel()
            : new MxuiWindow();
        return new PlatformView<NSWindow>(window, window.Handle, window.Dispose);
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<NSWindow> platformView)
    {
        if (virtualView is null || platformView is null) return;
        var window = platformView.View;
        if (window is null) return;

        _appearance = new AppleApplicationAppearance(dark => window.Appearance = AppearanceFor(dark));
        ApplyWindowFill();

        // 统一交给自定义 Delegate（含可取消的关闭请求）。
        //
        // 注意：这里不能再写 window.DidResize += ... 这类事件订阅。
        // NSWindow 的这些事件由它内嵌的私有 NSWindow._NSWindowDelegate 承载，
        // 而上一行已经把 WeakDelegate 换成了 MxuiWindowDelegate，
        // 再注册事件会命中 AppKit 的 EnsureEventAndDelegateAreNotMismatched，
        // 抛 InvalidOperationException（"Event registration is overwriting existing delegate"）。
        // 因此所有窗口回调改为覆写 NSWindowDelegate 的 virtual 方法，见文件末尾。
        _delegate = new MxuiWindowDelegate(this);
        window.Delegate = _delegate;

        WatchInputRegionVisibility(window);
    }

    private void StartKeyMonitor()
    {
        // 键盘（B 通道）：本地事件监视器。
        //
        // 为什么用监视器而不是子类化 NSWindow 覆写 KeyDown:：
        // NSWindow 由 CreatePlatformElement 直接 new 出来，改成子类会牵动整条
        // 平台视图链（PlatformView<NSWindow> 的类型参数、Dispose 的所有权…），
        // 只为收按键不值当。本地监视器在事件被派发给窗口/第一响应者**之前**回调，
        // 返回 null 就是消费掉 —— 语义上正好是"窗口级捕获"，与 GTK4 桥的
        // Gtk.PropagationPhase.Capture、WinUI 桥的 Preview 事件同一条思路。
        // 也正因为它在派发之前，Tab / Cmd+Tab 之外的组合键都在我们手里，
        // 不取决于焦点落在哪个原生控件上。
        //
        // 监视器是**进程级**注册的（AppKit 的 AddLocalMonitor 没有"只监听某个窗口"的参数），
        // 所以回调里必须按 ev.Window 筛出属于本窗口的事件 —— 与 WinForms 桥的消息过滤器
        // 必须按 HWND 筛选是同一型问题。
        _keyMonitor ??= NSEvent.AddLocalMonitorForEventsMatchingMask(
            NSEventMask.KeyDown | NSEventMask.KeyUp,
            OnLocalKeyEvent);
    }

    private void StopKeyMonitor()
    {
        if (_keyMonitor is { } monitor)
        {
            _keyMonitor = null;
            NSEvent.RemoveMonitor(monitor);
        }
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<NSWindow> platformView)
    {
        if (platformView?.View is IModalHost modal) modal.BlockedBy = null;
        _appearance?.Dispose();
        _appearance = null;
        _closeRequest.Reset();
        _chromeResize?.Dispose(); _chromeResize = null;
        StopKeyMonitor();

        _captionButtons?.Dispose(); _captionButtons = null;
        _fullScreenTransition = _notifyingFullScreen = _titleBarFullScreen = false;
        _fullScreenOperation?.Dispose(); _fullScreenOperation = null;
        _windowedCollectionBehavior = null;
        StopInputRegion();
        RemoveInputRegionVisibility();
        _platformInitializedRaised = false;

        if (virtualView is null || platformView is null) return;
        var window = platformView.View;
        if (window is null) return;

        // 先摘掉 Delegate，避免销毁过程中仍有回调进入（事件订阅已不存在，无需 -=）
        window.Delegate = null;
        _delegate?.Dispose();
        _delegate = null;

        // 拖放目的地：摘掉路由出口（注册的类型留在视图上无害，见 MxuiContainerView）。
        _dropContainer?.DisableDropDestination();
        _dropContainer = null;

        // 自定义标题栏的 chrome 一并拆除：handler 可能被复用（SetVirtualView 到新窗口），
        // 留着旧 chrome 会让下一次 MapContent 走进已废弃的内容宿主。
        // 用户视图先摘下来 —— chrome 的 Dispose 会连带子视图，而它们属于用户的视图树。
        if (_titleBarHost is { } bar)
        {
            foreach (var sub in bar.Subviews) sub.RemoveFromSuperview();
            _titleBarHost = null;
        }
        if (_contentHost is { } host)
        {
            foreach (var sub in host.Subviews) sub.RemoveFromSuperview();
            _contentHost = null;
        }
        if (_chromeRoot is { } chromeRoot)
        {
            chromeRoot.RemoveFromSuperview();
            chromeRoot.Dispose();
            _chromeRoot = null;
        }

        // 填充视图由 Handler 创建、挂在客户区上，窗口被回收前要摘掉，否则留下悬挂引用。
        RemoveFillView();
        _background = null;
    }

    // —— 属性映射（均添加赋值前相等性检查，避免触发平台事件导致冗余往返）——
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var title = v.Title ?? string.Empty;
        if (w.Title != title) w.Title = title;
    }
    static void MapX(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var frame = w.Frame;
        nfloat x = (nfloat)v.X;
        if (frame.X != x)
        {
            w.SetFrame(new CGRect(x, frame.Y, frame.Width, frame.Height), true);
        }
    }
    static void MapY(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var frame = w.Frame;
        nfloat y = (nfloat)v.Y;
        if (frame.Y != y)
        {
            w.SetFrame(new CGRect(frame.X, y, frame.Width, frame.Height), true);
        }
    }
    static void MapWidth(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var frame = w.Frame;
        nfloat width = (nfloat)v.Width;
        if (frame.Width != width)
        {
            w.SetFrame(new CGRect(frame.X, frame.Y, width, frame.Height), true);
        }
    }
    static void MapHeight(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var frame = w.Frame;
        nfloat height = (nfloat)v.Height;
        if (frame.Height != height)
        {
            w.SetFrame(new CGRect(frame.X, frame.Y, frame.Width, height), true);
        }
    }
    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || h is null) return;
        var w = h.PlatformView?.View;
        if (w is null) return;
        var contentView = w.ContentView;
        if (contentView is null) return;

        if (v.Content?.Handler?.PlatformView?.View is not NSView view) return;

        // 自定义标题栏启用时内容根挂"内容宿主"（chrome 结构，见 TitleBarChromeView）：
        // 那个宿主的坐标系起点就是"标题带下方"，Core 的布局原样落入。
        // 注意不能走下面的"移除其他子视图"—— chrome 根与填充视图都是 contentView
        // 的合法子视图，各有自己的生命周期，这里只收拾内容宿主里的旧内容。
        if (h is WindowHandler chromeAware && chromeAware._contentHost is { } contentHost)
        {
            if (ReferenceEquals(view.Superview, contentHost)) return;
            foreach (var sub in contentHost.Subviews)
                sub.RemoveFromSuperview();
            contentHost.AddSubview(view);
            chromeAware.WireDropDestination(view, v);
            return;
        }

        // NSWindow.ContentView 的 setter 虽在绑定中存在但标记为隐藏/不建议使用，
        // 且 WinForms/GTK 都是把内容作为子控件挂载，这里保持一致：
        // 用 contentView.AddSubview 挂载，更新时先移除旧的子视图再挂新的。
        if (ReferenceEquals(view.Superview, contentView)) return;

        // 先快照再移除，避免遍历时修改 Subviews 集合。
        var existing = contentView.Subviews;
        foreach (var sub in existing)
        {
            if (!ReferenceEquals(sub, view)) sub.RemoveFromSuperview();
        }

        contentView.AddSubview(view);
        (h as WindowHandler)?.WireDropDestination(view, v);
    }
    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;

        // 2026-09-15 修：原来取的是 NSScreen.MainScreen —— 那是**主屏**。
        // 窗口被拖到另一块缩放比不同的显示器上时（典型：内建 Retina 2.0 + 外接 1080p 1.0），
        // 返回的是主屏的值而不是窗口所在屏的值，于是"密度"与实际渲染不符。
        // 改为取窗口自己所在的屏（NSWindow.Screen）；窗口尚未上屏时 Screen 为 null，退回主屏。
        var w = h?.PlatformView?.View;
        var screen = w?.Screen ?? NSScreen.MainScreen;
        r.TrySetResult((float)(screen?.BackingScaleFactor ?? 1.0));
    }

    /// <summary>
    /// 本窗口所在的那块屏。用 <c>NSWindow.Screen</c>（与 <see cref="MapGetDisplayDensity"/> 同源），
    /// 而不是"枚举全部再求交"。
    ///
    /// <para>
    /// <b>允许"没有"</b>（<c>TrySetResult</c> 而非必须写）：窗口尚未上屏时
    /// <c>Screen</c> 就是 <c>null</c>，那是正常状态不是缺陷 ——
    /// 与 <c>GetDisplayDensity</c> 那条"必须写出 Result"刻意不同。
    /// </para>
    /// </summary>
    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        r.TrySetResult(Displays.Current(h?.PlatformView?.View));
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        switch (v.WindowState)
        {
            case WindowState.Normal:
                if (w.IsMiniaturized) w.Deminiaturize(null);
                // NSWindow.Zoom(null) 是 toggle 语义，不是"设为最大化"——之前这里只处理
                // 取消最小化，从未处理取消最大化，导致从 Maximized 设回 Normal 时窗口
                // 一直停在放大状态，Core 却已经认为是 Normal，两边永久脱节。
                if (!w.IsMiniaturized && IsZoomed(w)) w.Zoom(null);
                break;
            case WindowState.Minimized:
                if (!w.IsMiniaturized) w.Miniaturize(null);
                break;
            case WindowState.Maximized:
                if (!w.IsMiniaturized && !IsZoomed(w)) w.Zoom(null);
                break;
        }
    }
    static bool IsZoomed(NSWindow w)
    {
        var screen = w.Screen ?? NSScreen.MainScreen;
        if (screen is null) return false;
        return w.Frame.Size == screen.VisibleFrame.Size;
    }
    static void MapTopMost(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var level = v.TopMost ? NSWindowLevel.Floating : NSWindowLevel.Normal;
        if (w.Level != level) w.Level = level;
    }
    static void MapShowInTaskbar(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        // macOS 无直接 ShowInTaskbar，通过 ActivationPolicy 近似（应用级）
        // 这里保持默认，不做窗口级处理
    }
    static void MapIcon(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var src = v.Icon;
        if (src is null) return;

        // 解码统一交给 ImageDecoder，它自己不抛 —— 所以这里不再需要那层
        // `catch { /* 保持原 Icon */ }`。那层 catch 原来是必要的，因为这条分支里
        // 用的是 `new NSImage(path)`（路径不存在时抛 System.Exception，不是返回 null），
        // 而"三处各写一遍解码"正是这次托盘崩溃的来源。合并之后只剩一个来源。
        var image = ImageDecoder.TryDecode(src);
        if (image is null) return;

        // ⚠️ **这是一个"预留出口"，当前不产生任何视觉效果** ——
        // NSWindow 没有 Icon 属性，macOS 的应用图标由 Info.plist / Asset Catalog 决定。
        // 上面三种来源都解出来了，但解出来之后**刻意什么都不做**：
        // 之所以仍然解码，是为了保持"ImageSource 三种形态都被消费"的调用契约与
        // 其余七家一致（免得日后有人把这里当成"macOS 漏了 Bytes/Stream"再查一轮）。
        // 若将来要落到"Dock 图标"，出口在这里（NSApplication.SharedApplication.ApplicationIconImage）。
        _ = image;
    }
    static void MapMinSize(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        nfloat minW = v.MinWidth > 0 ? (nfloat)v.MinWidth : 0;
        nfloat minH = v.MinHeight > 0 ? (nfloat)v.MinHeight : 0;
        var size = new CGSize(minW, minH);
        if (w.ContentMinSize != size) w.ContentMinSize = size;
    }
    static void MapMaxSize(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        nfloat maxW = v.MaxWidth > 0 ? (nfloat)v.MaxWidth : 0;
        nfloat maxH = v.MaxHeight > 0 ? (nfloat)v.MaxHeight : 0;
        if (maxW == 0 && maxH == 0) return;
        var size = new CGSize(
            maxW == 0 ? (nfloat)float.MaxValue : maxW,
            maxH == 0 ? (nfloat)float.MaxValue : maxH);
        if (w.ContentMaxSize != size) w.ContentMaxSize = size;
    }

    // —— P1 外观 / 尺寸 / 启动位置 ——
    static void MapResizeMode(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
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
        if (w.StyleMask.HasFlag(NSWindowStyle.Resizable) != resizable)
        {
            var mask = w.StyleMask;
            if (resizable) mask |= NSWindowStyle.Resizable;
            else mask &= ~NSWindowStyle.Resizable;
            if (!WindowTitleBarPolicy.IsVisible(v)) mask &= ~NSWindowStyle.Titled;
        else if (WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible) mask |= NSWindowStyle.Titled;
        w.StyleMask = w is MxuiNonactivatingPanel ? mask | NSWindowStyle.NonactivatingPanel : mask;
        }
        if (h is WindowHandler handler) handler.RefreshCaptionButtons(w, v);
    }
    static void MapWindowStyle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var mask = w.StyleMask;
        switch (v.WindowStyle)
        {
            case WindowStyle.None:
                mask = NSWindowStyle.Borderless;
                break;
            case WindowStyle.ToolWindow:
                mask = NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable;
                break;
            case WindowStyle.Dialog:
                mask = NSWindowStyle.Titled | NSWindowStyle.Closable;
                break;
            default:
                mask = NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable;
                break;
        }
        // 上面的 switch 全量重建 mask，不知道自定义标题栏的存在 ——
        // 它活着时必须保住 FullSizeContentView 位（那是"内容铺满整个窗口表面"的前提），
        // 丢了它内容根会被塞回标题栏下方，标题带悬空盖在系统标题栏下面。
        if (h is WindowHandler chromeAware && chromeAware._chromeRoot is not null)
            mask |= NSWindowStyle.FullSizeContentView;
        if (!WindowTitleBarPolicy.IsVisible(v)) mask &= ~NSWindowStyle.Titled;
        else if (WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible) mask |= NSWindowStyle.Titled;
        w.StyleMask = w is MxuiNonactivatingPanel ? mask | NSWindowStyle.NonactivatingPanel : mask;
    }
    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        nfloat op = (nfloat)v.Opacity;
        if (op < 0) op = 0;
        if (op > 1) op = 1;
        if (Math.Abs((double)(w.AlphaValue - op)) > 1e-6) w.AlphaValue = op;
    }
    static void MapStartPosition(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        switch (v.StartPosition)
        {
            case StartPosition.CenterScreen:
            case StartPosition.CenterParent:
                w.Center();
                if (h is WindowHandler handler)
                    handler._mappedCenter = w.Frame.Location;
                break;
            case StartPosition.Manual:
            default:
                // 位置已由 MapX/MapY 处理
                break;
        }
    }

    // —— P2 Core：控制按钮 + 近似属性 ——
    static void MapControlBox(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (h is WindowHandler handler) handler.RefreshCaptionButtons(w, v);
    }
    static void MapMaximizeBox(IWindowHandler h, IWindow v) => MapControlBox(h, v);
    static void MapMinimizeBox(IWindowHandler h, IWindow v) => MapControlBox(h, v);
    void RefreshCaptionButtons(NSWindow window, IWindow model)
    {
        _captionButtons ??= new();
        if (_chromeRoot is not null) SyncChromeGeometry(window);
        else _captionButtons.Apply(window, model, null, 0);
    }

    // —— 命令映射 ——
    static void MapInputBlock(IWindowHandler h, IWindow v, object? args)
    {
        if (args is WindowInputBlockRequest request && h.PlatformView?.View is IModalHost host)
            host.BlockedBy = request.BlockedBy;
    }

    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        if (h.PlatformView?.View is not { } window || window is MxuiNonactivatingPanel ||
            v is IWindowActivationPolicy { CanActivate: false }) return;
        window.MakeKeyAndOrderFront(null);
        ReportVisibility(window, v);
    }

    static void MapClose(IWindowHandler h, IWindow v, object? _)
    {
        if (h is WindowHandler handler && h.PlatformView?.View is { } window)
            handler.RequestWindowClose(window, v);
    }

    internal static void PrepareFirstShow(NSWindow window, IWindow view)
    {
        WindowLayout.PrepareFirstShow(view);
        if (window.Handle == IntPtr.Zero || view.Handler is not WindowHandler handler ||
            handler._placedOnFirstShow || !ReferenceEquals(((ViewHandler)handler).PlatformView?.View, window)) return;
        handler._placedOnFirstShow = true;
        // A position assigned after the initial Center() wins. Resizing alone keeps
        // the origin, so recompute placement only once, with the final frame.
        if (view.StartPosition == StartPosition.Manual ||
            (handler._mappedCenter is { } mapped && !mapped.Equals(window.Frame.Location))) return;
        if (view.StartPosition == StartPosition.CenterParent &&
            (view.Owner?.Handler as ViewHandler)?.PlatformView?.View is NSWindow { IsVisible: true } parent &&
            !ReferenceEquals(parent, window))
        {
            var owner = parent.Frame;
            var size = window.Frame.Size;
            window.SetFrameOrigin(new CGPoint(owner.X + (owner.Width - size.Width) / 2, owner.Y + (owner.Height - size.Height) / 2));
        }
        else if (view.StartPosition is StartPosition.CenterParent or StartPosition.CenterScreen)
            window.Center();
    }

    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        if (h.PlatformView?.View is not { } window) return;
        if (h is WindowHandler { _placedOnFirstShow: false } initial && !window.IsVisible &&
            window is not MxuiNonactivatingPanel && v is IWindowActivationPolicy { CanActivate: false })
        {
            // Model properties are initialized after the initial handler attaches.
            // The unmapped placeholder has no native owner or key-window state.
            ((IViewHandler)initial).DisconnectHandler();
            initial.SetVirtualView(v);
            if (h.PlatformView?.View is not { } panel) return;
            window = panel;
        }
        PrepareFirstShow(window, v);
        if (!ReferenceEquals(h.PlatformView?.View, window) || window.Handle == IntPtr.Zero) return;
        if (h is WindowHandler closeHandler) closeHandler._closeRequest.Reopen();
        if (window is MxuiNonactivatingPanel || v is IWindowActivationPolicy { CanActivate: false } ||
            (!window.IsVisible && v is IWindowActivationPolicy { ShowActivated: false }))
            window.OrderFrontRegardless();
        else
            window.MakeKeyAndOrderFront(null);
        MapOwner(h, v); // attach once on screen (AppKit orders a child window in when it is attached)
        if (h is WindowHandler handler)
        {
            handler.ConfigureInputRegion();
            MapFullScreen(h, v);
        }
        ReportVisibility(window, v);
    }

    // AppKit child window: stays above its owner and moves with it. Attached only while both windows are
    // on screen, since addChildWindow orders the child in; detached before the child is hidden or closed.
    bool INativeWindowOwner.HasNativeOwner => ((ViewHandler)this).PlatformView?.View is NSWindow { ParentWindow: not null };
    static void MapOwner(IWindowHandler handler, IWindow view)
    {
        if ((handler as ViewHandler)?.PlatformView?.View is not NSWindow window) return;
        if (view.Owner is not null && NativeWindowOwnership.GetOwner(view) is null) return; // Invalid cycles remain a Core lifecycle concern.
        var owner = (view.Owner?.Handler as ViewHandler)?.PlatformView?.View as NSWindow;
        if (ReferenceEquals(owner, window)) return;
        if (owner is not null && (!window.IsVisible || !owner.IsVisible)) owner = null;
        if (ReferenceEquals(window.ParentWindow, owner)) return;
        DetachFromOwner(window);
        owner?.AddChildWindow(window, NSWindowOrderingMode.Above);
    }
    static void DetachFromOwner(NSWindow window) => window.ParentWindow?.RemoveChildWindow(window);
    CGPoint? _mappedCenter;
    bool _placedOnFirstShow;

    static void MapHide(IWindowHandler h, IWindow v, object? _)
    {
        if (h.PlatformView?.View is not { } window) return;
        if (h is WindowHandler handler) handler.StopInputRegion();
        DetachFromOwner(window);
        window.OrderOut(null);
        ReportVisibility(window, v);
    }

    internal static void ReportVisibility(NSWindow window, IWindow view)
    {
        var visible = window.IsVisible;
        if (visible == view.IsVisible) return;
        if (visible) view.OnShown(EventArgs.Empty);
        else view.OnHidden(EventArgs.Empty);
    }

    // —— 键盘（B 通道）：窗口级按键 → Core 路由 ——
    //
    // 职责边界（与八个桥一致）：桥只做两件事 —— ①把原生按键**原样**报给
    // IView.OnKeyDown / OnKeyUp（不解析焦点、不做快捷键匹配）；
    // ②按 Core 的裁决处理后续（e.Handled 为 true 就吞掉这个原生事件）。
    // 焦点视图 → 冒泡 → 窗口级、Tab 遍历，全部在 Core 里完成。
    //
    // 为什么挂本地监视器而不是覆写 NSWindow.KeyDown:，见 StartKeyMonitor 里的说明。

    /// <summary>
    /// <see cref="NSEvent.AddLocalMonitorForEventsMatchingMask"/> 的回调。
    /// 返回 <c>null</c> = 消费掉这个事件（不再派发给窗口与第一响应者）。
    /// </summary>
    NSEvent OnLocalKeyEvent(NSEvent e)
    {
        var window = PlatformView?.View;
        var virtualView = VirtualView;

        // 监视器是**进程级**的：一个 handler 会收到本进程所有窗口的按键。
        // 只处理属于本窗口的事件，否则多窗口时 A 窗口的按键会同时进 B 窗口的路由
        // （与 WinForms 桥消息过滤器按 HWND 筛、WinUI 桥按根元素挂是同一条纪律）。
        // e.Window 为 null 的是"不属于任何窗口"的事件（如全局热键探针），一律放过。
        if (window is null || virtualView is null || !ReferenceEquals(e.Window, window)) return e;
        if (window is IModalHost { BlockedBy: not null }) return e;

        var key = MacKeyMap.ToKey(e.KeyCode);
        // 框架没建模的键（JIS 专有键、厂商自定义键…）：既不报给 Core（不猜），
        // 也不拦截（系统按原样处理）—— 与 KeyEventArgs.Key 的"译不出报 None"同一条立场。
        if (key == Input.Key.None) return e;

        var isDown = e.Type == NSEventType.KeyDown;
        // 自动重复：AppKit 用 IsARepeat 表达（首次按下为 false），与 Core 的 IsRepeat 一一对应。
        var args = new KeyEventArgs(key, MacKeyMap.ToModifiers(e.ModifierFlags), isDown && e.IsARepeat);
        args.IsComposing = window.FirstResponder is NSTextView { HasMarkedText: true };
        if (isDown) virtualView.OnKeyDown(args);
        else virtualView.OnKeyUp(args);
        if (isDown && args.IsLeftToPlatform && !args.Handled && virtualView.FocusedView is ITextBox textBox &&
            textBox.Handler is TextBoxHandler handler && handler.PlatformView?.View?.CurrentEditor is NSTextView active &&
            active == window.FirstResponder && handler.PerformMenuCommand(args)) return null!;

        // 置 null = 这次按键到此为止：AppKit 不再把它派发给窗口/第一响应者，
        // 因此不会再有"控件默认处理"或系统蜂鸣。这正是 KeyEventArgs.Handled 的语义。
        //
        // 用 null! 压制可空性告警：绑定把本地监视器回调的返回类型标注为非空 NSEvent，
        // 而"返回 null 表示消费"恰恰是这个 API 的约定（AppKit 文档原文
        // "return nil to stop the event from being dispatched"）。
        return args.Handled ? null! : e;
    }

    // —— 事件触发（由 MxuiWindowDelegate 回调；不再使用 NSWindow 的 C# 事件）——
    internal void OnDidResize(NSWindow w)
    {
        if (VirtualView is null) return;
        VirtualView.OnSizeChanged();
        double cw = (double)(w.ContentView?.Frame.Width ?? w.Frame.Width);
        double ch = (double)(w.ContentView?.Frame.Height ?? w.Frame.Height);
        if (_chromeRoot is not null)
        {
            // FullSizeContentView 下内容表面含标题带行：客户区 = 表面 − 标题带。
            // chrome 内两个宿主的几何也在这里同步（见 TitleBarChromeView 的分工说明）。
            SyncChromeGeometry(w);
            ch -= WindowTitleBarPolicy.ContentInset(VirtualView, VirtualView.TitleBarHeight);
        }
        using (WindowLayout.BeginUpdate(VirtualView))
        {
            VirtualView.ClientWidth = cw;
            VirtualView.ClientHeight = ch;
        }
        VirtualView.InvalidateWindowEnvironment();
        RefreshInputRegion();
    }
    internal void OnDidMove(NSWindow w)
    {
        if (VirtualView is null) return;
        VirtualView.X = (double)w.Frame.X;
        VirtualView.Y = (double)w.Frame.Y;
        VirtualView.OnLocationChanged(EventArgs.Empty);
    }
    internal void OnDidMiniaturize()
    {
        if (VirtualView is null) return;
        VirtualView.WindowState = WindowState.Minimized;
        ConfigureInputRegion();
    }
    internal void OnDidDeminiaturize()
    {
        if (VirtualView is null) return;
        VirtualView.WindowState = WindowState.Normal;
        ConfigureInputRegion();
    }
    internal void OnDidBecomeKey()
    {
        StartKeyMonitor();
        ConfigureInputRegion();
        InstallNativeMenu();
        VirtualView?.OnActivated(EventArgs.Empty);

        // 平台就绪（契约见 IPlatformInitialized）。
        //
        // AppKit 在窗口成为 Key 时通知初次激活。平台就绪仍在 Activated 后上报。
        ReportPlatformInitialized();
    }

    /// <summary>
    /// 上报一次「平台就绪」：**先让 Core 重测、再报** —— 顺序是契约的一半
    ///（<c>InvalidateMeasure()</c> 会当场跑完一整趟布局，所以处理器里读到的
    /// <c>DesiredSize</c> / <c>LayoutRect</c> 已是新值；先报后测等于事件白报）。
    /// 只报一次：DidBecomeKey 每次窗口重新取得焦点都会重复触发。
    /// </summary>
    void ReportPlatformInitialized()
    {
        if (_platformInitializedRaised) return;
        _platformInitializedRaised = true;

        VirtualView?.InvalidateMeasure();
        VirtualView?.OnPlatformInitialized();
    }
    internal void OnDidResignKey()
    { _inputSequence.Cancel(); RefreshInputRegion(); VirtualView?.OnDeactivated(EventArgs.Empty); }
    internal void OnWillClose(NSWindow window)
    {
        if (!ReferenceEquals(((IWindowHandler)this).PlatformView?.View, window) || !_closeRequest.Complete())
            return;
        // The process-wide monitor retains this handler until it is removed.
        StopKeyMonitor();
        if (VirtualView is null) return;
        // WillClose 触发时窗口已无法取消关闭，此处仅触发 OnClosed
        _chromeResize?.Dispose(); _chromeResize = null;
        _captionButtons?.Dispose(); _captionButtons = null;
        StopInputRegion();
        RemoveInputRegionVisibility();
        VirtualView.OnClosed(EventArgs.Empty);
    }
    // —— 窗口表面：Background（填充语义）与 Backdrop（合成语义）的唯一出口 ——
    //
    // 背景已收敛到 IView.Background，由框架侧 ViewMapper 统一分发，这里实现能力接口即可。
    // Backdrop 仍是窗口专属的"材质"意图，单独保留映射。
    //
    // 本平台支持哪些形态：
    //   SolidColorBrush      → NSWindow.BackgroundColor + 跟随明暗的 NSAppearance
    //   LinearGradientBrush  → 客户区最底层插一个 BackgroundFillView（内含 CAGradientLayer）
    //   RadialGradientBrush  → 同一个 BackgroundFillView，图层切成 Radial 模式
    //   ImageBrush           → 同一个 BackgroundFillView，子层换成带 Contents 的普通 CALayer
    //   其余                 → 降级为不干预
    //
    // 两个平台专属的注意点：
    //   ① 渐变<b>不走</b> NSWindow.BackgroundColor —— 它只收一个颜色。用 <c>NSGradient</c> 重写
    //      <c>DrawRect</c> 是另一条路，但那要脱离 layer 体系；子图层方案能与容器那条路保持同一套坐标前提
    //      （见 BackgroundFillView 的注释：为什么必须自带一个翻转宿主）。
    //   ② 未指定填充时恢复 AppKit 的动态系统窗口底色。
    //      透明表面由 Backdrop = Transparent 或显式带 alpha 的画刷表达。

    /// <summary>
    /// 框架最近一次下发的填充。<c>null</c> = 不干预。
    /// 缓存它是因为 Backdrop 变更时也要重算窗口表面，需要回读这个值。
    /// </summary>
    Brush? _background;

    // 承载窗口背景（渐变或贴图）的自伸缩填充视图，插在客户区最底层。由 Handler 持有，
    // 因为它必须能随 Brush 的变化被换掉、被摘掉。
    BackgroundFillView? _fillView;

    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyWindowFill();
    }

    /// <summary>
    /// 窗口表面的唯一出口 —— 显式填充与窗口材质在这里汇合。
    ///
    /// <para>
    /// <b>为什么合并成一个出口</b>：这两件事最终都只回答同一个问题
    /// 「窗口表面要不要画底色、画什么」。分成两处写会互相覆盖 ——
    /// 典型坏情况是先设了渐变、随后设 <c>Backdrop = Transparent</c> 时把渐变抹掉。
    /// </para>
    ///
    /// <para>
    /// <b>优先级</b>与另外七个平台保持一致：显式 <see cref="IView.Background"/>
    /// 压过 <see cref="IWindow.Backdrop"/> 的透明意图。
    /// 注意 <c>_background is null</c> 这个前置条件：用户显式设过填充时，
    /// 哪怕那份填充本平台画不出来，也不能掉头去执行材质的透明意图。
    /// </para>
    /// </summary>
    void ApplyWindowFill()
    {
        if (PlatformView?.View is not { } w) return;

        if (_background is LinearGradientBrush gradient)
        {
            if (w.ContentView is not { } contentView) return;

            var fill = _fillView ?? CreateFillView(contentView);
            fill.Apply(gradient);

            // 底色清成 Clear（而不是留着系统默认色）—— 与 CSS 平台的
            // background-color: transparent 同义：让带 alpha 的色标与下层合成，
            // 而不是跟窗口自己的默认底色叠在一起。
            w.BackgroundColor = NSColor.Clear;

            // 窗口要不要真的透明，取决于这份渐变有没有半透明色标 ——
            // 全不透明的渐变没必要付出"窗口变透明"的代价（多一个合成层，还可能影响阴影与性能）。
            w.IsOpaque = !GradientLayers.HasTransparency(gradient);

            // 显式填充决定了这块画布是深还是浅，窗口外观必须跟着它走，
            // 否则子控件的文字色由「系统外观」决定，与背景撞色后不可见（详见纯色分支的注释）。
            // 渐变取色标的平均色近似 —— 比"完全不干预"准，也比逐像素分析便宜得多。
            _appearance?.SetBackgroundDark(!IsLightColor(AverageColor(gradient.GradientStops)));
            return;
        }

        if (_background is RadialGradientBrush radial)
        {
            // 与线性那条路完全对称：同一个填充视图、同样的窗口表面收口逻辑，
            // 只有图层模式与几何映射不同（见 GradientLayers）。
            if (w.ContentView is not { } contentView) return;

            var fill = _fillView ?? CreateFillView(contentView);
            fill.Apply(radial);

            w.BackgroundColor = NSColor.Clear;
            w.IsOpaque = !GradientLayers.HasTransparency(radial);

            // 外观推断走同一套平均色逻辑 —— 径向渐变同样只有"中心偏亮/偏暗"的区别，
            // 平均色足以决定文字该用深色还是浅色。
            _appearance?.SetBackgroundDark(!IsLightColor(AverageColor(radial.GradientStops)));
            return;
        }

        if (_background is ImageBrush image)
        {
            // 与两条渐变路完全对称 —— 复用同一个填充视图，只换内部子层的形态
            // （BackgroundFillView.EnsureFillLayer 按形态决定是 CAGradientLayer 还是普通 CALayer）。
            if (w.ContentView is not { } contentView) return;

            var fill = _fillView ?? CreateFillView(contentView);
            fill.Apply(image);

            // 底色清成 Clear，理由与渐变一致：贴图可能带 alpha（要跟下层混色），
            // 也可能因为 Uniform 而留白（留白处该露出下层，而不是跟系统默认色叠）。
            w.BackgroundColor = NSColor.Clear;

            // ⚠️ 与渐变不同：这里**不推断** IsOpaque / Appearance。这两条是"有意不做"，不是漏了：
            //   · IsOpaque —— 渐变只需看几个色标的 A 通道，而贴图要判断"是否完全不透明"
            //     得读一遍全屏图的像素，不是一个量级。保守取 false：带 alpha 的贴图能正确
            //     与下层合成，代价是不透明的贴图也多一层合成。正确性优先，代价确定且有限。
            //   · Appearance —— 渐变的明暗可以用色标平均色廉价算出，一张图的明暗不能。
            //     这里撤掉上一次的背景推断，继承应用或系统外观。
            //     换言之：**用贴图做窗口背景时，子控件的前景色应由使用者显式指定**。
            w.IsOpaque = false;
            _appearance?.SetBackgroundDark(null);
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：撤下填充视图，回到"窗口底色"这一条路。
        RemoveFillView();

        // Backdrop = Transparent 的透明意图。注意它只在"没有显式填充"时才生效。
        if (_background is null && VirtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            w.IsOpaque = false;
            w.BackgroundColor = NSColor.Clear;
            _appearance?.SetBackgroundDark(null);
            return;
        }

        w.IsOpaque = true;

        if (!_background.TryGetSolid(out var c))
        {
            // null（不干预）与"本平台画不了的形态"收敛到同一个动作：撤下框架设过的颜色与外观干预。
            // 两者在行为上没有任何区别，所以这里不必区分 —— 见 BrushExtensions.TryGetSolid。
            // 本分支只保证"框架不再占着这个背景不放"。
            // A normal window without an explicit fill keeps AppKit's opaque system surface.
            // Clear is reserved for an explicit transparent backdrop or alpha-bearing brush.
            w.BackgroundColor = NSColor.WindowBackground;
            _appearance?.SetBackgroundDark(null);
            return;
        }

        // 颜色走 sRGB（见 MacColors），与容器底色及软件绘制保持一致，避免同一份 Brush 出现色差。
        w.IsOpaque = c.A == byte.MaxValue;
        w.BackgroundColor = c.ToNSColor();

        // 显式背景色决定了这块画布是深还是浅，窗口外观必须跟着它走。
        //
        // 否则子控件的文字色由「系统外观」决定，与背景撞色后不可见：
        // 典型场景 = 系统处于深色模式（NSButton 标签用白色）而这里设置了浅色背景
        // （示例里是 Colors.White），白字画在白底上，按钮看起来"消失了"。
        // 这里按背景亮度把窗口外观显式对齐，保证任何背景色下控件都保持可读。
        _appearance?.SetBackgroundDark(!IsLightColor(c));
    }

    /// <summary>
    /// 建背景填充视图并插到客户区最底层。
    ///
    /// <para>
    /// <c>relativeTo</c> 传 <c>null</c> + <c>Below</c> = 插到最底
    /// （AppKit 的 <c>addSubview:positioned:relativeTo:</c> 语义）。
    /// 内容子视图都在它之上，正是"背景"该在的位置。
    /// </para>
    /// </summary>
    BackgroundFillView CreateFillView(NSView contentView)
    {
        var view = new BackgroundFillView { Frame = contentView.Bounds };
        contentView.AddSubview(view, NSWindowOrderingMode.Below, null);
        _fillView = view;
        return view;
    }

    void RemoveFillView()
    {
        var view = _fillView;
        if (view is null) return;

        _fillView = null;
        view.RemoveFromSuperview();
        view.Dispose();
    }

    /// <summary>
    /// 色标的算术平均色（含 alpha 分量以外的 RGB）。用于近似判断渐变整体是深还是浅。
    ///
    /// <para>
    /// 收 <see cref="IReadOnlyList{T}"/> 而不是具体的 Brush 类型：线性与径向两种渐变都是
    /// "一串色标"而已，平均色的算法与渐变形态无关，没必要为径向再抄一份。
    /// </para>
    /// </summary>
    static Color AverageColor(IReadOnlyList<GradientStop> stops)
    {
        int r = 0, g = 0, b = 0;
        for (int i = 0; i < stops.Count; i++)
        {
            var c = stops[i].Color;
            r += c.R; g += c.G; b += c.B;
        }

        return Color.FromRgb((byte)(r / stops.Count), (byte)(g / stops.Count), (byte)(b / stops.Count));
    }

    // 按人眼感知加权的相对亮度（sRGB 近似），阈值 0.5 区分深/浅背景。
    static bool IsLightColor(Color c)
    {
        double luminance = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        return luminance >= 0.5;
    }

    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyWindowFill();
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        bool supported = q.Kind switch
        {
            WindowBackdropKind.None => true,
            WindowBackdropKind.Solid => true,
            WindowBackdropKind.Transparent => true,
            _ => false
        };
        q.TrySetResult(supported);
    }

    // —— 输入命中（桌面挂件骨架 ①）——

    /// <summary>
    /// 点击穿透：AppKit 直接给了 <c>NSWindow.IgnoresMouseEvents</c> 这个开关，
    /// 是各平台里落点最干净的一个 —— 不需要改样式位、不需要自己管句柄重建。
    ///
    /// <para>
    /// <b>语义提醒</b>：它是<b>整窗</b>的，打开后窗口内所有视图都收不到鼠标事件，
    /// 与 WinForms 的 <c>WS_EX_TRANSPARENT</c> 同义。AppKit 也<b>没有</b>提供
    /// "alpha 透明处自动穿透"的默认行为 —— 那需要另行组合输入区域能力。
    /// 注意它只管鼠标，<b>不管键盘</b>（键盘仍走 first responder 链路）。
    /// </para>
    /// </summary>
    static void MapInputTransparent(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler) handler.ConfigureInputRegion();
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    /// <summary>
    /// 圆角 → 内容视图 layer 裁剪（<c>Layer.CornerRadius + MasksToBounds</c>）。
    /// AppKit 没有合成器圆角开关，layer 裁剪是本平台半径<b>精确</b>的路线 ——
    /// 区别于 Windows 上 DWM 的系统档位量化。
    ///
    /// <para>
    /// <b>被裁的角落透什么</b>：本属性只负责"裁"（见 IWindow.CornerRadius 的分工注释）。
    /// 裁掉后露出的是窗口自身表面 —— 想让角落真正透出桌面，是
    /// <c>Backdrop = Transparent</c>（IsOpaque = false + Clear 底色）的职责，
    /// 两者正交、可独立使用；不透明窗口上圆角处会显示窗口底色。
    /// </para>
    ///
    /// <para>
    /// <b>命中区域不跟随</b>：layer 裁剪是纯视觉的，窗口的鼠标命中仍是矩形
    /// （AppKit 没有"按内容形状命中"的开关）。这与 GTK3（region 连输入一起裁）、
    /// WASM（border-radius 影响命中）不同，也与其余平台"输入区域不跟随"的现状一致 ——
    /// per-geometry 输入区域是另一件能力（见 IWindow.IsInputTransparent 的预留注释）。
    /// </para>
    /// </summary>
    static void MapCornerRadius(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var content = w.ContentView;
        if (content is null) return;

        // 圆角由内容视图的 backing layer 裁。WantsLayer 要先开：layer 是懒创建的，
        // 不开的话 Layer 属性读出来是 null，写不进去。
        content.WantsLayer = true;
        if (content.Layer is not { } layer) return;

        layer.CornerRadius = (nfloat)v.CornerRadius;
        // 半径归零时把裁剪一起撤掉：留着 MasksToBounds 会把内容超出客户区的部分
        //（例如自绘阴影）也一并裁没，那不是本属性的语义。
        layer.MasksToBounds = v.CornerRadius > 0;
    }

    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(q.Kind switch
        {
            // layer 裁剪全版本可用，半径精确；但输入区域不跟随（见 MapCornerRadius）。
            WindowShapeKind.RoundedCorners => true,
            WindowShapeKind.InputRegion => true,
            // Region 档位：本平台没有 region API，"异形"走逐像素透明（Backdrop = Transparent
            // + 内容自绘形状），那是另一条路线。
            _ => false,
        });
    }

    // —— 自定义标题栏（模型 B：标题带由 Core 布局，系统按钮保留）——
    //
    // 本平台的落地通路：
    //   StyleMask |= FullSizeContentView      内容表面铺满整个窗口（含原标题栏行）；
    //   TitlebarAppearsTransparent + Hidden   系统标题栏退到只剩红绿灯按钮（浮在内容上层）；
    //   TitleBarChromeView                    翻转坐标根 + 标题带/内容双宿主（见该文件）。
    //
    // 客户区口径：ClientHeight = 表面高 − 标题带高（OnDidResize 扣减）；
    // 内容宿主的坐标系起点即"标题带下方"，Core 的布局原样落入，无需任何补偿。

    // macOS 标准标题栏高度（逻辑点，与 DPI 无关）。FullSizeContentView 下它同时就是
    // 系统按钮行的视觉高度 —— 红绿灯在该行垂直居中，标题带与它对齐。
    private MacTitleBarButtons? _captionButtons;
    private bool _titleBarFullScreen;

    // 红绿灯三按钮（关/最小/缩放）的标准占位宽度（逻辑点）。标题带宿主从它右侧开始，
    // 用户内容不会与按钮叠印；按钮本身由系统绘制与命中，框架不触碰。
    private static double NaturalTitleBarHeight(NSWindow window)
        => Math.Max(0, (double)(window.ContentView?.Bounds.Height ?? 0) - (double)window.ContentLayoutRect.Height);

    /// <summary>chrome 根（翻转坐标）。null = 自定义标题栏未启用。</summary>
    TitleBarChromeView? _chromeRoot;

    /// <summary>标题带宿主（含拖拽语义）。</summary>
    TitleBarDragAreaView? _titleBarHost;

    // ————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————

    /// <summary>已启用拖放目的地的内容根容器（<see cref="MxuiContainerView"/>）。
    /// <c>null</c> = 宿主未注册 UseDragDrop，或内容根不是容器视图（如实不接）。</summary>
    MxuiContainerView? _dropContainer;

    /// <summary>
    /// 在内容根上启用 OS 级拖放目的地（宿主注册了 <see cref="IDragDropProvider"/> 才生效）。
    ///
    /// <para>
    /// 目的地 = 内容根的容器视图：它的本地坐标就是 <see cref="DragDrop"/> 表面路由要的
    /// <b>根视图本地坐标</b>（<c>IsFlipped = true</c>，Y 已向下）—— 内容根占满宿主 /
    /// ContentView，两者原点重合，所以 <c>ConvertPointFromView(DraggingLocation, null)</c>
    /// 的结果与 <see cref="ScreenToLocal"/> 同一套根布局空间。子视图都不是目的地，
    /// 拖放到内容区任何位置都会落到根上。
    /// </para>
    ///
    /// <para>
    /// 内容根被换掉时本方法会重跑（幂等覆盖路由出口）；handler 复用到新窗口时
    /// <see cref="DisconnectHandler"/> 先清 <see cref="_dropContainer"/>。
    /// </para>
    /// </summary>
    void WireDropDestination(NSView view, IWindow virtualView)
    {
        if (!(MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)) return;
        if (view is not MxuiContainerView container) return;

        _dropContainer = container;
        container.EnableDropDestination((phase, x, y, text, files, data, modifiers, allowed) =>
            DragDrop.RouteSurface(phase, virtualView, x, y, text, files, data, modifiers, allowed));
    }

    /// <summary>内容宿主 —— 坐标系起点即"标题带下方"。</summary>
    NSView? _contentHost;

    static void MapTitleBarOptions(IWindowHandler h, IWindow v)
    {
        MapTitleBarContent(h, v);
        MapWindowStyle(h, v);
        if (h is WindowHandler handler && handler.PlatformView?.View is { } window)
        {
            handler.RefreshCaptionButtons(window, v);
            handler.OnDidResize(window);
        }
    }

    static void MapTitleBarContent(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler) return;
        if (handler.PlatformView?.View is null || v is null) return;

        if (v.TitleBarContent is null && WindowTitleBarPolicy.Visibility(v) != WindowTitleBarVisibility.Hidden) handler.RemoveTitleBar(v);
        else handler.ApplyTitleBar(v);
    }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not TitleBarSupportRequest q) return;
        // FullSizeContentView + titlebar 透明化是 AppKit 的正式能力，全版本可用。
        q.TrySetResult(true);
    }

    /// <summary>
    /// 装配自定义标题栏。幂等 —— 已装配时只做标题带内容换绑与几何刷新。
    /// </summary>
    void ApplyTitleBar(IWindow v)
    {
        if (PlatformView?.View?.ContentView is not { } contentView) return;

        if (_chromeRoot is null)
        {
            var chrome = new TitleBarChromeView { Frame = contentView.Bounds };
            var contentHost = new MxuiContainerView();
            var titleHost = new TitleBarDragAreaView();

            // 内容宿主先挂（画在下），标题带宿主后挂（画在上）—— 区域不重叠，
            // 顺序是防御性的：内容万一溢出到标题带区域，也是标题带盖住内容，
            // 与"chrome 在内容之上"的通用 z 序直觉一致。
            chrome.AddSubview(contentHost);
            chrome.AddSubview(titleHost);
            contentView.AddSubview(chrome);

            _chromeRoot = chrome;
            _contentHost = contentHost;
            _titleBarHost = titleHost;

            // 先在已 realize 的表面上开 FullSize，再搬内容 —— 顺序反了会闪一帧
            // "内容被塞回标题栏下方"的中间态。
            var w = PlatformView!.View!;
            w.StyleMask |= NSWindowStyle.FullSizeContentView;
            w.TitlebarAppearsTransparent = true;
            w.TitleVisibility = NSWindowTitleVisibility.Hidden;

            // 已挂载的内容根搬进内容宿主（Content 键在 TitleBarContent 之前跑，
            // 此刻它还在 contentView 上）。
            if (v.Content?.Handler?.PlatformView?.View is NSView contentRoot)
            {
                contentRoot.RemoveFromSuperview();
                contentHost.AddSubview(contentRoot);
            }
        }

        // 标题带内容挂到宿主上（它不在任何容器的 Children 里，由本 handler 负责挂载）。
        if (v.TitleBarContent?.Handler?.PlatformView?.View is NSView titleUi && _titleBarHost is { } bar)
        {
            foreach (var sub in bar.Subviews)
                if (!ReferenceEquals(sub, titleUi)) sub.RemoveFromSuperview();
            if (titleUi.Superview != bar) bar.AddSubview(titleUi);
        }
        else if (v.TitleBarContent is null && _titleBarHost is { } emptyHost)
            foreach (var child in emptyHost.Subviews) child.RemoveFromSuperview();

        SyncChromeGeometry(PlatformView!.View!);

    }

    /// <summary>
    /// 拆除自定义标题栏：摘下用户视图、还原系统标题栏、恢复客户区口径。
    /// 重放 WindowStyle 让 mask 按当前样式重建（这次的 switch 分支里没有
    /// FullSizeContentView，正好还原），重放 Content 让内容根走回 contentView 的原路径。
    /// </summary>
    void RemoveTitleBar(IWindow v)
    {
        var w = PlatformView?.View;
        if (w is null || _chromeRoot is not { } chrome) return;

        // 先把用户视图全部摘下来再销毁 chrome —— NSView 的 Dispose 会连带子视图，
        // 而标题带内容/内容根属于用户的视图树，用户可能还要复用它们。
        if (_titleBarHost is { } bar)
            foreach (var sub in bar.Subviews) sub.RemoveFromSuperview();
        if (_contentHost is { } host)
            foreach (var sub in host.Subviews) sub.RemoveFromSuperview();

        _captionButtons?.RestorePlacement();
        chrome.RemoveFromSuperview();
        _chromeRoot = null;
        _titleBarHost?.Dispose();
        _titleBarHost = null;
        _contentHost?.Dispose();
        _contentHost = null;
        chrome.Dispose();

        w.TitleVisibility = NSWindowTitleVisibility.Visible;
        w.TitlebarAppearsTransparent = false;
        v.TitleBarHeight = 0d; v.TitleBarLayout = default;

        UpdateValue(nameof(IWindow.WindowStyle));
        UpdateValue(nameof(IWindow.Content));
        _captionButtons?.Apply(w, v, null, 0);
        OnDidResize(w);
    }

    /// <summary>
    /// chrome 内两个宿主的几何同步。窗口 DidResize 与标题栏装配时各跑一次；
    /// 显式写 Frame 与 autoresizing 双保险（与 PanelHandler 同步渐变图层同一条理由）。
    /// </summary>
    void SyncChromeGeometry(NSWindow w)
    {
        if (_chromeRoot is not { } chrome) return;
        var bounds = w.ContentView?.Bounds ?? CGRect.Empty;

        if (chrome.Frame != bounds) chrome.Frame = bounds;

        if (VirtualView is not { } model) return;
        double natural = NaturalTitleBarHeight(w);
        if (natural <= 0) natural = Math.Max(1, (double)(w.StandardWindowButton(NSWindowButton.CloseButton)?.Frame.Height ?? 0) + 12);
        double height = _titleBarFullScreen ? 0 : WindowTitleBarPolicy.Height(model, natural);
        double buttonHeight = new[] { NSWindowButton.CloseButton, NSWindowButton.MiniaturizeButton, NSWindowButton.ZoomButton }
            .Select(kind => (double)(w.StandardWindowButton(kind)?.Frame.Height ?? 0)).DefaultIfEmpty(0).Max();
        if (!_titleBarFullScreen && WindowTitleBarPolicy.NativeVisible(model) != WindowCaptionButtons.None)
        {
            height = Math.Max(height, buttonHeight + model.CaptionButtonsMargin.Vertical);
            if (model.CaptionButtonsArea is { } area) height = Math.Max(height, Math.Max(area.Bottom, area.Y + buttonHeight + model.CaptionButtonsMargin.Vertical));
        }
        _captionButtons ??= new();
        var buttons = _captionButtons.Apply(w, model, _titleBarFullScreen ? null : chrome, height);
        double reserve = buttons.IsEmpty ? 0 : Math.Min((double)bounds.Width,
            Math.Max(buttons.Right + model.CaptionButtonsMargin.Right, model.CaptionButtonsArea?.Right ?? 0));
        var content = new Rect(reserve, 0, Math.Max(0, (double)bounds.Width - reserve), height);
        if (_titleBarHost is { } bar)
        {
            bar.Hidden = height <= 0;
            bar.Frame = new CGRect(content.X, content.Y, content.Width, content.Height);
        }
        if (_contentHost is { } host)
            host.Frame = new CGRect(0, WindowTitleBarPolicy.ContentInset(model, height), bounds.Width, Math.Max(0, (double)bounds.Height - WindowTitleBarPolicy.ContentInset(model, height)));
        model.TitleBarLayout = new WindowTitleBarLayout(height, content, buttons, supportsCaptionButtonPlacement: true);
        if (Math.Abs(model.TitleBarHeight - height) > .01) model.TitleBarHeight = height;
    }


    // —— 自定义 Delegate ——
    // 必须继承公共的 NSWindowDelegate 并覆写其 virtual 方法，而不是订阅 NSWindow 上的
    // DidResize / WillClose 等 C# 事件：那些事件由 NSWindow 内嵌的私有 NSWindow._NSWindowDelegate
    // 承载，WeakDelegate 一旦被换成自定义类型，注册事件就会抛 InvalidOperationException。
    private sealed class MxuiWindowDelegate : NSWindowDelegate
    {
        private readonly WindowHandler _handler;

        public MxuiWindowDelegate(WindowHandler handler) => _handler = handler;

        // windowShouldClose: 返回 false 即阻止关闭
        public override bool WindowShouldClose(NSObject sender) =>
            sender is NSWindow window && _handler.OnWindowShouldClose(window);

        public override void WillEnterFullScreen(NSNotification notification)
        {
            if (!_handler._fullScreenTransition) _handler.NotifyFullScreen(true);
            _handler._titleBarFullScreen = true;
            _handler._captionButtons?.RestorePlacement();
            if (notification.Object is NSWindow window) _handler.OnDidResize(window);
        }
        public override void DidEnterFullScreen(NSNotification notification)
        { if (notification.Object is NSWindow window) _handler.FullScreenCompleted(true, window); }
        public override void WillExitFullScreen(NSNotification notification)
        { if (!_handler._fullScreenTransition) _handler.NotifyFullScreen(false); }
        public override void DidExitFullScreen(NSNotification notification)
        {
            if (notification.Object is NSWindow window) _handler.FullScreenCompleted(false, window);
        }
        public override void DidFailToEnterFullScreen(NSWindow window)
        {
            _handler.FullScreenCompleted(false, window, failed: true);
        }
        public override void DidFailToExitFullScreen(NSWindow window)
        {
            _handler.FullScreenCompleted(true, window, failed: true);
        }

        public override void DidResize(NSNotification notification)
        {
            if (notification.Object is NSWindow w) _handler.OnDidResize(w);
        }

        public override void DidMove(NSNotification notification)
        {
            if (notification.Object is NSWindow w) _handler.OnDidMove(w);
        }

        public override void DidMiniaturize(NSNotification notification) => _handler.OnDidMiniaturize();

        public override void DidDeminiaturize(NSNotification notification) => _handler.OnDidDeminiaturize();

        public override void DidBecomeKey(NSNotification notification) => _handler.OnDidBecomeKey();

        public override void DidResignKey(NSNotification notification) => _handler.OnDidResignKey();

        public override void WillClose(NSNotification notification)
        {
            if (notification.Object is NSWindow window) _handler.OnWillClose(window);
        }
    }
}
