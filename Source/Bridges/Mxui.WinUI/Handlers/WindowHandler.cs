using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using MicroSugar.Mxui.WinUI.Extensions;
using WinRT.Interop;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Window>>;

using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.WinUI;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<Window>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter, IScreenCoordinateMapper, INativeWindowOverlayHost, INativeWindowOwner
{
    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }
    IWindow? VirtualWindow => ((ViewHandler)this).VirtualView as IWindow;
    PlatformView<Window>? WindowPlatformView => ((ViewHandler)this).PlatformView as PlatformView<Window>;
    AppWindow? _connectedAppWindow;
    FrameworkElement? _connectedContent;
    bool _windowClosed;
    private WinUiGpuWindowPresentation? _inputRegion;
    private WindowCaptionTheme? _captionTheme;
    private nint _ordinaryInputWindow, _ordinaryInputBits;
    private PlatformPreferences.NativeApplicationThemeSession? _theme;
    private FrameworkElement? _themeRoot;
    private ElementTheme _originalTheme, _appliedTheme;
    private void DetachApplicationTheme(bool restore = true)
    {
        _theme?.Dispose(); _theme = null;
        var root = _themeRoot; _themeRoot = null;
        if (restore && root is not null && root.RequestedTheme == _appliedTheme) root.RequestedTheme = _originalTheme;
    }
    private void AttachApplicationTheme(FrameworkElement root)
    {
        if (ReferenceEquals(_themeRoot, root)) return;
        DetachApplicationTheme(); _themeRoot = root;
        _originalTheme = _appliedTheme = root.RequestedTheme;
        if (MxuiApplication.SharedApplication is { } app)
            _theme = new(app, variant =>
            {
                if (_windowClosed || !ReferenceEquals(_themeRoot, root)) return;
                root.RequestedTheme = _appliedTheme = Equals(app.RequestedThemeVariant, ThemeVariant.Default) ? _originalTheme :
                    Equals(variant, ThemeVariant.Dark) ? ElementTheme.Dark : ElementTheme.Light;
                _captionTheme?.Apply(variant);
            });
    }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 WinUI 落地：<b>两个方向都是无操作</b>。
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
    /// <see cref="IScreenCoordinateMapper"/> 的 WinUI 3 落地：把 <c>Poll()</c> 报出的
    /// <b>物理像素</b>屏幕坐标换算成本窗口客户区的本地坐标（左上原点、DIP）。
    ///
    /// <para>
    /// <b>为什么回退到 Win32 的 <c>ScreenToClient</c></b>：WinUI 3 的窗口 API
    /// （<c>AppWindow</c>）只给得出<b>外框</b>位置 <c>AppWindow.Position</c>，
    /// 而"外框 → 客户区"的那条偏移（标题栏 + 边框）它不暴露，且随主题 / DPI /
    /// 是否 <c>ExtendsContentIntoTitleBar</c> 而变。
    /// <c>ScreenToClient</c> 一步给到客户区，不需要知道任何一项。
    /// 这与本桥既有的点击穿透（<see cref="User32Interop"/>）是同一种"平台没给托管 API
    /// 时用互操作补齐"的姿态，落点仍是唯一的原生真相源。
    /// </para>
    ///
    /// <para>
    /// <b>三步，每一步都不能省</b>：
    /// <list type="number">
    /// <item><c>WindowNative.GetWindowHandle</c> 拿 HWND —— 与本类其它 Win32 调用同一个来源；</item>
    /// <item><see cref="User32Interop.TryScreenToClient"/> —— 物理像素屏幕坐标 → 物理像素客户区坐标；</item>
    /// <item>除以 <see cref="DpiScale"/> —— 物理 → 逻辑（DIP）。</item>
    /// </list>
    /// 第 ③ 步用的是本类<b>同一个</b> <see cref="DpiScale"/>：
    /// <c>MapX</c> / <c>MapY</c> / <c>MapWidth</c> / <c>MapHeight</c> 全部用它做 DIP → 物理，
    /// 所以"窗口摆到哪儿"与"指针读到哪儿"不会各用一套换算 ——
    /// 这正是本桥早先那个"X/Y 是裸值、Width/Height 乘了 scale"缺陷的同型防线。
    /// </para>
    ///
    /// <para>
    /// <b>单位链路对得上，这是本方法成立的前提</b>：<c>PointerMonitorProvider.Poll</c>
    /// 走的是 <c>GetCursorPos</c>（物理像素，虚拟桌面左上原点），
    /// 与本函数的入参同口径；<c>AppWindow.ClientSize</c>（回写 <c>ClientWidth/ClientHeight</c> 用的）
    /// 也是物理像素，所以"客户区"这两个字在三条路上指的是同一个矩形。
    /// </para>
    ///
    /// <para>
    /// 窗口未创建 / 句柄拿不到 / 换算失败时返回 <c>null</c>（不抛、不用 (0,0) 冒充）。
    /// </para>
    /// </summary>
    public Point? ScreenToLocal(double screenX, double screenY)
    {
        var window = WindowPlatformView?.View;
        if (window is null || _windowClosed) return null;

        var hwnd = WindowNative.GetWindowHandle(window);
        if (hwnd == 0) return null;

        // 物理像素的屏幕坐标 → 客户区坐标（同样物理像素）。
        // 入参直接取整即可 —— Poll() 给的本来就是整数像素，这里只是把 double 收敛回去。
        if (!User32Interop.TryScreenToClient(
                hwnd,
                (int)Math.Round(screenX, MidpointRounding.AwayFromZero),
                (int)Math.Round(screenY, MidpointRounding.AwayFromZero),
                out var clientX,
                out var clientY))
        {
            return null;
        }

        // 物理 → 逻辑。scale 理论上不会 <= 0（DpiScale 里已经兜过 96 的默认），
        // 这里再守一道纯粹是防"除零得到 Infinity 流进布局"——那比返回 null 难查得多。
        double scale = DpiScale(window);
        if (scale <= 0d) return null;

        return new Point(clientX / scale, clientY / scale);
    }

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindow.X)] = MapX,
        [nameof(IWindow.Y)] = MapY,
        [nameof(IWindow.Width)] = MapWidth,
        [nameof(IWindow.Height)] = MapHeight,
        [nameof(IWindow.Content)] = MapContent,
        // P0
        [nameof(IWindow.WindowState)] = MapWindowState,
        [nameof(IWindow.TopMost)] = MapTopMost,
        [nameof(IWindowActivationPolicy.CanActivate)] = MapCanActivate,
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
        // 桌面挂件骨架 ①：输入命中（无托管 API，回退 Win32 扩展样式）
        [nameof(IWindow.IsInputTransparent)] = MapInputTransparent,
        [nameof(IWindow.InputRegion)] = MapInputTransparent,
        // 窗口形状 ①：圆角（无托管 API，回退 DWM 互操作，见 DwmApiInterop 的说明）
        [nameof(IWindow.CornerRadius)] = MapCornerRadius,
        ["CornerPreference"] = MapCornerRadius, // IWindowCornerPreference
        // 窗口形状 ②：自由形状（GDI region 并集 → SetWindowRgn，视觉与输入一起裁）
        [nameof(IWindow.Shape)] = MapShape,
        // 自定义标题栏（模型 B）。键的位置刻意排在 Content 之后：
        // 装配时要拿"当前 window.Content"（用户根元素）搬进包裹层，前提是它已经挂好。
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
            if (args is WindowPresentationRecoveryRequest request && h is WindowHandler handler)
            { handler._inputRegion?.Dispose(); handler._inputRegion = null; handler.UpdateGpuInputRegion(); request.TrySetResult(true); }
        },
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [WindowChromeRequest.Command] = static (handler, view, args) =>
        {
            if (args is WindowChromeRequest request && handler is WindowHandler owner && owner.WindowPlatformView?.View is { } window)
                PlatformInput.WindowsWindowChrome.Handle(WinRT.Interop.WindowNative.GetWindowHandle(window), view, request, DpiScale(window));
        },
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        // 屏幕：**只剩这一条** —— 枚举 / 点查询 / 变化通知都是操作系统级能力，
        // 挂在 Display 的静态面上（由 DisplayProvider 注册），不经这条通道。
        // 落地细节（单位换算、"工作区两套坐标系"）见 Displays.cs。
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = MapInputPaneEnvironment,
        [WindowInputBlockRequest.Command] = MapInputBlock,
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
            WindowFeatures.SystemMenu | WindowFeatures.WholeWindowInputTransparency | WindowFeatures.InputRegion | WindowFeatures.AtomicInputRegion | WindowFeatures.TouchPenInputRegion;
        if (v.IsBackdropSupported(WindowBackdropKind.Transparent)) features |= WindowFeatures.PerPixelTransparency | WindowFeatures.MultipleTransparentSurfaces;
        if (v.IsShapeSupported(WindowShapeKind.Region)) features |= WindowFeatures.ShapeRegion;
        if (v.IsShapeSupported(WindowShapeKind.RoundedCorners)) features |= WindowFeatures.RoundedCorners;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) features |= WindowFeatures.SnapLayouts;
        request.TrySetResult(new("WinUI", features, WindowCaptionButtons.Minimize | WindowCaptionButtons.Maximize,
            transparencyRequiresBorderless: true, inputRegionRequiresGpu: false, inputRegionRequiresTransparency: true,
            notes: "Native close-button visibility is not independently configurable."));
    }

    static void MapBeginMove(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowMoveRequest request || h is not WindowHandler handler || handler.WindowPlatformView?.Handle is not nint hwnd || hwnd == 0) return;
        request.TrySetResult(true);
        GdiRegionInterop.BeginMove(hwnd);
    }

    protected override PlatformView<Window> CreatePlatformElement()
    {
        Window window = new Window();
        var handle = WindowNative.GetWindowHandle(window);
        _captionTheme = new(window.AppWindow, handle);
        _captionTheme.Apply(MxuiApplication.SharedApplication?.ActualThemeVariant ??
            (new PlatformPreferences.WindowsSystemThemeProvider().GetCurrentTheme() == SystemTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light));
        var nativeClosed = false;
        // The closure holds the window, so a handler that stays attached would keep a closed window alive.
        void Closed(object sender, WindowEventArgs e) { nativeClosed = true; window.Closed -= Closed; }
        window.Closed += Closed;
        // Disposing a window that was never closed (for example hidden, then disposed) releases
        // the native window, as WinForms' Form.Dispose does. Otherwise the HWND and its render
        // surfaces outlive the disposed view. Surfaces retire first, as on a native close.
        return new PlatformView<Window>(window, handle, () =>
        {
            if (nativeClosed) return;
            if (window.Content is FrameworkElement root) WinUIWindowSurfaceLifetime.Retire(root);
            window.Close();
        });
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<Window> platformView)
    {
        if (virtualView is null || platformView is null) return;
        var window = platformView.View;
        if (window is null) return;

        _windowClosed = false;
        _closeRequest.Reset();
        window.Activated += Window_Activated;
        window.SizeChanged += Window_SizeChanged;
        window.Closed += Window_Closed;
        _connectedAppWindow = window.AppWindow;
        if (_connectedAppWindow is { } appWindow)
        {
            appWindow.Changed += AppWindow_Changed;
            appWindow.Closing += AppWindow_Closing;
        }
        // Install both slots before user content is mounted. Replacing a live
        // XAML root unloads the drawing surface even when it is reparented.
        var root = new Microsoft.UI.Xaml.Controls.Grid();
        root.RowDefinitions.Add(new Microsoft.UI.Xaml.Controls.RowDefinition { Height = new Microsoft.UI.Xaml.GridLength(0) });
        root.RowDefinitions.Add(new Microsoft.UI.Xaml.Controls.RowDefinition { Height = new Microsoft.UI.Xaml.GridLength(1, Microsoft.UI.Xaml.GridUnitType.Star) });
        _titleBarRoot = root;
        _connectedContent = root;
        root.SizeChanged += Content_SizeChanged;
        window.Content = root;
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<Window> platformView)
    {
        RestoreActivation();
        var closingRoot = _windowClosed ? _titleBarRoot : null;
        _inputPaneEnvironment?.Dispose(); _inputPaneEnvironment = null;
        _fullScreenTransition?.Dispose(); _fullScreenTransition = null;
        _windowedPresenter = null; _changingFullScreen = false; _windowedBounds = default;
        _captionInteraction?.Dispose(); _captionInteraction = null;
        _inputRegion?.Dispose(); _inputRegion = null;
        _captionTheme = null;
        RestoreOrdinaryInput();
        DetachApplicationTheme(restore: false);
        _windowClosed = true;
        // Unsubscribe using the original source. Closed windows can no longer
        // supply AppWindow, and the base handler has already cleared both views.
        DetachAppWindowEvents();
        _inputBlock.Detach();
        var content = _connectedContent;
        _connectedContent = null;
        if (content is not null) content.SizeChanged -= Content_SizeChanged;
        // 键盘路由先摘，且**放在守卫之前** —— 它只持有原生元素引用（不碰 handler 的
        // 平台视图字段），"平台视图取不到"不该把撤销一起带走：留着会让被复用的 handler
        // 在两个窗口的根元素上都挂着回调。
        DetachKeyRouting();
        DetachDragRouting();
        DetachPlatformInitialization();

        // "就绪已报过"跟着窗口一起清掉：handler 会被复用（SetVirtualView 到另一个窗口），
        // 留着会让**新窗口**永远等不到 PlatformInitialized。注意复位的粒度是"换窗口"而不是"换内容根" ——
        // 同一窗口里挂/换标题栏也会重走 AttachPlatformInitialization，那不是新窗口，不能重报。
        // （Core 侧 OnPlatformInitialized 的幂等兜的是"同一个视图重复报"；这一段管的是"handler 换了视图"，
        //   两者互补 —— 见 IPlatformInitialized 的说明。）
        _initializedRaised = false;

        // "首次激活已报过"同理：它是**每个窗口**的一次性状态（见字段处的说明）。不复位的话，
        // 被复用去挂新窗口的 handler 会让新窗口永远等不到 Loaded —— 那正是本字段从前写成
        // static 时所犯的错，只是换了个触发路径。GTK3 / GTK4 也在断开处复位同一个守卫。
        _loadedFired = false;

        if (virtualView is null || platformView is null) return;
        var window = platformView.View;
        if (window is null) return;

        window.Activated -= Window_Activated;
        window.SizeChanged -= Window_SizeChanged;
        window.Closed -= Window_Closed;

        // 自定义标题栏的包裹状态一并清空：handler 可能被复用（SetVirtualView 到新窗口），
        // 留着会让下一次 MapContent 误把内容塞进已废弃的包裹根。
        _titleBarRoot = null;
        _titleBarHost = null;
        _row1Content = null;

        if (closingRoot is not null)
            WinUIWindowSurfaceLifetime.Retire(closingRoot);
    }

    // 注：屏幕变化（插拔 / 分辨率 / 缩放）**不在窗口这一层订阅** ——
    // 那是进程级事件（挂在 IMxuiApplication.Displays 上），由 DisplayProvider 统一持有
    // DisplayAreaWatcher。旧版把观察器挂在窗口的 Connect/Disconnect 上，
    // 结果是"有几个窗口就有几个观察器、也就有几份重复通知"。

    // —— 已有属性映射（均添加赋值前相等性检查，避免触发平台事件导致冗余往返）——
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var title = v.Title ?? string.Empty;
        if (w.Title != title) w.Title = title;
        if (w.AppWindow is not null && w.AppWindow.Title != title) w.AppWindow.Title = title;
    }
    // 位置与尺寸必须用**同一个**换算：AppWindow.Position 与 AppWindow.Size 都是物理像素，
    // 而 Core 的 X/Y/Width/Height 都是逻辑像素。本轮审计发现这里原先 X/Y 是裸值、
    // Width/Height 乘了 DpiScale —— 同一条通道上两种单位，在 150% 屏上表现为
    // "窗口尺寸对了、位置偏了"（与 skill 第七节 Android 陷阱 2 完全同型）。
    static void MapX(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null || v is null) return;
        double scale = DpiScale(w);
        var p = w.AppWindow.Position;
        int x = (int)Math.Round(v.X * scale);
        if (p.X != x)
        {
            p.X = x;
            w.AppWindow.Move(p);
        }
    }
    static void MapY(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null || v is null) return;
        double scale = DpiScale(w);
        var p = w.AppWindow.Position;
        int y = (int)Math.Round(v.Y * scale);
        if (p.Y != y)
        {
            p.Y = y;
            w.AppWindow.Move(p);
        }
    }
    // Window.Width / Height 是逻辑像素（DIP）—— 布局约束、GridLength、Cell 坐标全按 DIP 算；
    // 而 AppWindow 的 Size / ClientSize / Position 收的是物理像素。不换算的话，在 150% 缩放的
    // 显示器上窗口只会开出请求值的 2/3 大，布局却仍按 1000 DIP 排，右侧/底部内容第一次打开
    // 就被裁掉（拉大窗口后 ClientWidth 补上才正常 —— 用户报的正是这个现象）。
    static double DpiScale(Window window)
    {
        int dpi = window.Dpi;   // 扩展属性 → GetDpiForWindow(hwnd)，96 = 100%
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    static void MapWidth(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null || v is null) return;
        var s = w.AppWindow.Size;
        int width = (int)Math.Round(v.Width * DpiScale(w));
        if (s.Width != width)
        {
            s.Width = width;
            w.AppWindow.Resize(s);
        }
    }
    static void MapHeight(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null || v is null) return;
        var s = w.AppWindow.Size;
        int height = (int)Math.Round(v.Height * DpiScale(w));
        if (s.Height != height)
        {
            s.Height = height;
            w.AppWindow.Resize(s);
        }
    }
    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler { _titleBarRoot: { } root } handler || v is null) return;
        var content = v.Content;
        var ui = content?.Handler?.PlatformView?.View as FrameworkElement;
        if (content is not null && ui is null) return;

        if (handler._menuRoot is not null)
            handler.SetMenuContent(ui);
        else
        {
            if (ReferenceEquals(handler._row1Content, ui)) return;
            if (handler._row1Content is not null) root.Children.Remove(handler._row1Content);
            if (ui is not null)
            {
                Microsoft.UI.Xaml.Controls.Grid.SetRow(ui, 1);
                root.Children.Add(ui);
            }
            handler._row1Content = ui;
        }
        handler.AttachContentRoot(root);
        if (ui is not null) WinUIWindowSurfaceLifetime.Mounted(ui);
        MapOpacity(h, v);
    }
    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;
        r.TrySetResult((float)DpiScale((h?.PlatformView?.View)!));
    }

    // —— 屏幕 ——
    // 只剩"本窗口在哪块屏"这一条（枚举 / 点查询 / 变化通知在 Display 的静态面上，不走这里）。
    // 换算与"工作区两套坐标系"的修正都在 Displays.cs；这里只管通道与写 Result。
    // 允许"没有"（TrySetResult 而非必须写），与 GetDisplayDensity 那条"必须写出 Result"不同 ——
    // 因为这个平台可能真的报不出窗口所在的那块屏。

    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null) { r.TrySetResult(null); return; }
        r.TrySetResult(Displays.Current(w.AppWindow.Id));
    }
    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow?.Presenter is not OverlappedPresenter p || v is null) return;
        var current = p.State;
        switch (v.WindowState)
        {
            case WindowState.Normal:
                if (current != OverlappedPresenterState.Restored) p.Restore();
                break;
            case WindowState.Minimized:
                if (current != OverlappedPresenterState.Minimized) p.Minimize();
                break;
            case WindowState.Maximized:
                if (current != OverlappedPresenterState.Maximized) p.Maximize();
                break;
        }
    }
    static void MapTopMost(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow?.Presenter is OverlappedPresenter p && v is not null)
            if (p.IsAlwaysOnTop != v.TopMost)
                // Leaving the topmost band must not demote sibling windows that still request it.
                PlatformInput.WindowsTopMostBand.Set(h is WindowHandler handler ? handler.WindowPlatformView?.Handle ?? 0 : 0,
                    v.TopMost, () => p.IsAlwaysOnTop = v.TopMost);
    }
    // Takes effect immediately on a shown window: later clicks follow the current value
    // A hidden window picks it up on its next show.
    static void MapCanActivate(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _windowClosed: false, _connectedAppWindow.IsVisible: true } handler &&
            v is IWindowActivationPolicy policy)
            handler.PrepareActivation(handler.WindowPlatformView?.Handle ?? 0, policy.CanActivate);
    }
    static void MapShowInTaskbar(IWindowHandler h, IWindow v)
    {
        // AppWindow 的"出现在任务栏 / Alt+Tab"开关（与本桥浮层窗口用的是同一个）。
        if (h is not WindowHandler { _windowClosed: false } || h.PlatformView?.View?.AppWindow is not { } appWindow || v is null) return;
        if (appWindow.IsShownInSwitchers != v.ShowInTaskbar) SetShownInSwitchers(appWindow, v.ShowInTaskbar);
    }

    private static void SetShownInSwitchers(AppWindow appWindow, bool shown)
    {
        const int E_NOTIMPL = unchecked((int)0x80004001);
        try { appWindow.IsShownInSwitchers = shown; }
        catch (Exception error) when (error.HResult == E_NOTIMPL)
        {
            // Private desktops may not implement the taskbar switcher. Keep the system default.
        }
    }
    static void MapIcon(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null || v is null) return;
        if (v.Icon?.ToLocalFilePath() is { } iconPath)
        {
            // Icon 路径无法高效比较当前值，直接调用
            try { w.AppWindow.SetIcon(iconPath); } catch { /* ignore */ }
        }
    }
    // MinWidth / MinHeight / MaxWidth / MaxHeight 在 WinUI 上**没有可直接写入的原生入口**
    //（2026-09 本仓的结论：AppWindow 不暴露可写的尺寸边界），所以这四个键在这里是
    // **如实声明的空实现** —— 不是漏实现。
    //
    // ⚠️ 判能力请看方法体，别数 `nameof(...)` 的命中次数：这四个键在 WindowMapper 里都注册了，
    //    只 grep 键名会把"注册了"当成"支持了"。
    //
    // 已有的近似手段是 WindowExtensions.SoftSetMinMaxSize：它监听 Window.SizeChanged、
    // 发现越界就强行 Resize 回去。**刻意不把它接进这条映射** —— 那会让"拖到最小尺寸以下被弹回来"
    // 成为"设一个属性"就悄悄生效的副作用，而这个手感取舍该由使用者自己决定。
    //
    // 需要"内容不要被压扁"时不必依赖平台：Core 的 IView.MinWidth / MinHeight 是纯 Core 布局，
    // 八个平台一致生效（见 IView.MinWidth 的说明）。本类这两个空实现只影响
    // "用户拖不拖得小"，与布局无关。
    static void MapMinSize(IWindowHandler h, IWindow v) { }
    static void MapMaxSize(IWindowHandler h, IWindow v) { }

    // —— P1 外观 / 尺寸 / 启动位置 ——
    static void MapResizeMode(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow?.Presenter is not OverlappedPresenter p || v is null) return;
        bool resizable, maximizable, minimizable;
        switch (v.ResizeMode)
        {
            case ResizeMode.NoResize:
                resizable = false; maximizable = false; minimizable = false;
                break;
            case ResizeMode.CanMinimize:
                resizable = false; maximizable = false; minimizable = true;
                break;
            default:
                resizable = true; maximizable = true; minimizable = true;
                break;
        }
        if (p.IsResizable != resizable) p.IsResizable = resizable;
        if (p.IsMaximizable != maximizable) p.IsMaximizable = maximizable;
        if (p.IsMinimizable != minimizable) p.IsMinimizable = minimizable;
        if (h is WindowHandler { _titleBarHost: not null }) ApplyCaptionState(h, v);
    }
    static void MapWindowStyle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow?.Presenter is not OverlappedPresenter p || v is null) return;
        switch (WindowTitleBarPolicy.Visibility(v) == WindowTitleBarVisibility.Visible && v.WindowStyle == WindowStyle.None ? WindowStyle.Single : v.WindowStyle)
        {
            case WindowStyle.None:
                if (!w.ExtendsContentIntoTitleBar) w.ExtendsContentIntoTitleBar = true;
                if (p.IsResizable) p.IsResizable = false;
                if (p.IsMinimizable) p.IsMinimizable = false;
                if (p.IsMaximizable) p.IsMaximizable = false;
                break;
            case WindowStyle.Dialog:
                if (p.IsResizable) p.IsResizable = false;
                if (p.IsMaximizable) p.IsMaximizable = false;
                if (!p.IsMinimizable) p.IsMinimizable = true;
                break;
            case WindowStyle.ToolWindow:
                if (p.IsResizable) p.IsResizable = false;
                if (p.IsMaximizable) p.IsMaximizable = false;
                if (!p.IsMinimizable) p.IsMinimizable = true;
                if (p.IsAlwaysOnTop) p.IsAlwaysOnTop = false;
                break;
            case WindowStyle.Single:
            default:
                // 自定义标题栏活着时不能关 ExtendsContentIntoTitleBar —— 那是它的前提。
                //（WindowStyle 与标题栏是两个正交开关，标题栏侧负责自己的开关状态。）
                if (h is not WindowHandler titleBarAware || titleBarAware._titleBarHost is null)
                    if (w.ExtendsContentIntoTitleBar) w.ExtendsContentIntoTitleBar = false;
                if (!p.IsResizable) p.IsResizable = true;
                if (!p.IsMaximizable) p.IsMaximizable = true;
                if (!p.IsMinimizable) p.IsMinimizable = true;
                break;
        }
        if (h is WindowHandler handler) handler.ApplyTitleBarFrame(w, v);
    }
    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        // XAML's composition subtree includes CanvasRenderTarget and ANGLE content.
        // Do not turn this HWND into a layered bitmap window.
        if (h.PlatformView?.View?.Content is UIElement root) root.Opacity = Math.Clamp(v.Opacity, 0, 1);
    }
    static void MapStartPosition(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w?.AppWindow is null || v is null) return;
        switch (v.StartPosition)
        {
            case StartPosition.Manual: return;
            default: CenterOnWorkArea(w, v); break;
        }
    }
    static void CenterOnWorkArea(Window window, IWindow virtualView)
    {
        try
        {
            var displayArea = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary);
            if (displayArea is null) return;

            // 两处修正，都是 2026-09-16 审计发现的 —— 在主屏 / 100% 缩放下恰好被掩盖，
            // 只有多屏或高缩放才暴露，而且不会报错、只会安静地放错位置：
            // ① WorkArea 的 X/Y 是**相对该 DisplayArea 左上角**的偏移（MS 文档明确），
            //    而 AppWindow.Move 收的是**屏幕坐标** —— 必须加上起点。主屏上两者同为
            //    (0,0) 所以看不出来，副屏上窗口会被放到主屏的对应位置去。
            double scale = DpiScale(window);
            var wa = Displays.AbsoluteWorkArea(displayArea);

            // CenterScreen needs the final native outer size, including chrome and native size limits.
            // Keep the existing fallback for CenterParent when no visible owner is available.
            var size = virtualView.StartPosition == StartPosition.CenterScreen
                ? window.AppWindow.Size
                : new Windows.Graphics.SizeInt32(
                    virtualView.Width > 0 ? (int)Math.Round(virtualView.Width * scale) : wa.Width / 2,
                    virtualView.Height > 0 ? (int)Math.Round(virtualView.Height * scale) : wa.Height / 2);
            int x = wa.X + ((wa.Width - size.Width) / 2);
            int y = wa.Y + ((wa.Height - size.Height) / 2);

            window.AppWindow.Move(new Windows.Graphics.PointInt32(x, y));
            virtualView.X = x / scale;
            virtualView.Y = y / scale;
        }
        catch { /* 回退为 Manual */ }
    }

    // —— P2 Core：控制按钮近似映射 + 客户区回写 ——
    static void MapControlBox(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (h is WindowHandler { _titleBarHost: not null })
        {
            ApplyCaptionState(h, v);
            return;
        }
        if (v.ControlBox == false)
        {
            if (!w.ExtendsContentIntoTitleBar) w.ExtendsContentIntoTitleBar = true;
        }
        // true 时不反向恢复（由 WindowStyle.Single 等其他映射控制）
    }
    static void MapMaximizeBox(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _titleBarHost: not null }) { ApplyCaptionState(h, v); return; }
        var w = h?.PlatformView?.View;
        if (w?.AppWindow?.Presenter is OverlappedPresenter p && v is not null)
            if (p.IsMaximizable != ((WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Maximize) != 0)) p.IsMaximizable = (WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Maximize) != 0;
    }
    static void MapMinimizeBox(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler { _titleBarHost: not null }) { ApplyCaptionState(h, v); return; }
        var w = h?.PlatformView?.View;
        if (w?.AppWindow?.Presenter is OverlappedPresenter p && v is not null)
            if (p.IsMinimizable != ((WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Minimize) != 0)) p.IsMinimizable = (WindowTitleBarPolicy.Enabled(v) & WindowCaptionButtons.Minimize) != 0;
    }

    // —— 命令映射 ——
    private readonly PlatformInput.WindowsInputBlock _inputBlock = new();

    static void MapInputBlock(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowInputBlockRequest request || h is not WindowHandler handler) return;
        var hwnd = !handler._windowClosed && handler.WindowPlatformView?.View is { } window ? WindowNative.GetWindowHandle(window) : 0;
        handler._inputBlock.Apply(hwnd, request.BlockedBy);
    }

    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        if (v is IWindowActivationPolicy { CanActivate: false } ||
            h?.PlatformView?.View is not { } window) return;
        WindowLayout.PrepareFirstShow(v);
        if (!ReferenceEquals(h.PlatformView?.View, window)) return;
        if (h is WindowHandler handler) handler.CenterScreenBeforeActivation(window, v);
        window.Activate();
    }

    internal void CenterScreenBeforeActivation(Window window, IWindow view)
    {
        if (_windowClosed || _placedOnFirstShow || view.StartPosition != StartPosition.CenterScreen ||
            window.AppWindow is not { IsVisible: false }) return;
        _placedOnFirstShow = true;
        CenterOnWorkArea(window, view);
    }

    static void MapClose(IWindowHandler h, IWindow v, object? _)
    {
        if (h?.PlatformView?.View is not { } window) return;
        if (h is WindowHandler handler) handler.RequestWindowClose(window, v);
        else window.Close();
    }
    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        if (h is not WindowHandler handler) return;
        WindowLayout.PrepareFirstShow(v);
        if (handler._windowClosed) return;
        MapOwner(h, v); // the owner may have got its native window after this window was mapped
        if (!handler._placedOnFirstShow && !handler._windowClosed)
        {
            // StartPosition is an initial placement: apply it with the size the window has when it first
            // appears (mapping time only knew the initial size). CenterParent centres on the owner window.
            handler._placedOnFirstShow = true;
            if (handler.WindowPlatformView?.View is { AppWindow: not null } window && v.StartPosition != StartPosition.Manual &&
                !(v.StartPosition == StartPosition.CenterParent && CenterOnOwner(window, v)))
                CenterOnWorkArea(window, v);
        }
        if (v is IWindowActivationPolicy policy && handler._connectedAppWindow is { IsVisible: false })
            handler.PrepareActivation(handler.WindowPlatformView?.Handle ?? 0, policy.CanActivate);
        handler.SetWindowVisibility(true, activate: v is not IWindowActivationPolicy policyToShow ||
            (policyToShow.CanActivate && policyToShow.ShowActivated));
    }
    bool _placedOnFirstShow;

    static bool CenterOnOwner(Window window, IWindow virtualView)
    {
        if (virtualView.Owner?.Handler is not WindowHandler { _windowClosed: false } ownerHandler ||
            ownerHandler.WindowPlatformView?.View?.AppWindow is not { IsVisible: true } owner) return false;
        try
        {
            var size = window.AppWindow.Size;
            var position = owner.Position; var ownerSize = owner.Size;
            int x = position.X + (ownerSize.Width - size.Width) / 2;
            int y = position.Y + (ownerSize.Height - size.Height) / 2;
            if (DisplayArea.GetFromWindowId(owner.Id, DisplayAreaFallback.Nearest) is { } displayArea)
            {
                var wa = Displays.AbsoluteWorkArea(displayArea); // keep the title bar on the owner's screen
                x = Math.Max(wa.X, Math.Min(x, wa.X + wa.Width - size.Width));
                y = Math.Max(wa.Y, Math.Min(y, wa.Y + wa.Height - size.Height));
            }
            window.AppWindow.Move(new Windows.Graphics.PointInt32(x, y));
            double scale = DpiScale(window);
            virtualView.X = x / scale;
            virtualView.Y = y / scale;
            return true;
        }
        catch { return false; }
    }

    // Win32 owned window (GWLP_HWNDPARENT, not WS_CHILD): stays above its owner, minimises and hides with it.
    const int GWLP_HWNDPARENT = -8;
    bool INativeWindowOwner.HasNativeOwner =>
        !_windowClosed && WindowPlatformView?.View is { } window &&
        User32Interop.GetWindowLongPtr(WindowNative.GetWindowHandle(window), GWLP_HWNDPARENT) != 0;
    static void MapOwner(IWindowHandler handler, IWindow view)
    {
        if (handler is not WindowHandler { _windowClosed: false } self || self.WindowPlatformView?.View is not { } window) return;
        if (view.Owner is not null && NativeWindowOwnership.GetOwner(view) is null) return; // Invalid cycles remain a Core lifecycle concern.
        var owner = view.Owner?.Handler is WindowHandler { _windowClosed: false } ownerHandler && ownerHandler.WindowPlatformView?.View is { } ownerWindow
            ? WindowNative.GetWindowHandle(ownerWindow) : 0;
        var hwnd = WindowNative.GetWindowHandle(window);
        if (hwnd == 0 || owner == hwnd) return;
        if (User32Interop.GetWindowLongPtr(hwnd, GWLP_HWNDPARENT) != owner) User32Interop.SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, owner);
    }
    static void MapHide(IWindowHandler h, IWindow v, object? _) => (h as WindowHandler)?.SetWindowVisibility(false);

    private const int NoActivateStyle = 0x08000000;
    private PlatformInput.WindowsSubclass? _noActivateSubclass;

    private void PrepareActivation(nint hwnd, bool canActivate)
    {
        if (canActivate)
        {
            RestoreActivation();
            return;
        }
        if (hwnd == 0) return;

        _noActivateSubclass ??= new PlatformInput.WindowsSubclass(hwnd, static (ref PlatformInput.WindowsSubclass.Message message) =>
        {
            if (message.Msg == 0x21) message.Result = 3; // WM_MOUSEACTIVATE / MA_NOACTIVATE
            else message.Forward();
        });
        var style = User32Interop.GetWindowLongPtr(hwnd, User32Interop.GWL_EXSTYLE);
        if ((style & NoActivateStyle) == 0)
            User32Interop.SetWindowLongPtr(hwnd, User32Interop.GWL_EXSTYLE, style | NoActivateStyle);
    }

    private void RestoreActivation()
    {
        if (_noActivateSubclass is not { } subclass) return;
        _noActivateSubclass = null;

        // The handler clears PlatformView before disconnecting. The subclass owns
        // the original handle and clears it on WM_NCDESTROY.
        var hwnd = subclass.Handle;
        subclass.Dispose();
        if (hwnd == 0) return;
        var style = User32Interop.GetWindowLongPtr(hwnd, User32Interop.GWL_EXSTYLE);
        if ((style & NoActivateStyle) != 0)
            User32Interop.SetWindowLongPtr(hwnd, User32Interop.GWL_EXSTYLE, style & ~NoActivateStyle);
    }

    void SetWindowVisibility(bool visible, bool activate = true)
    {
        if (_windowClosed || _connectedAppWindow is not { } appWindow) return;
        if (appWindow.IsVisible != visible)
        {
            if (!visible) appWindow.Hide();
            else if (activate) appWindow.Show();
            else appWindow.Show(false);
        }

        // Tray commands may read IWindow.IsVisible before the queued AppWindow.Changed arrives.
        SyncWindowVisibility(appWindow);
    }

    // —— 键盘（B 通道）：窗口级按键 → Core 路由 ——
    //
    // 职责边界（与八个桥一致）：桥只做两件事 —— ①把原生按键**原样**报给
    // IView.OnKeyDown / OnKeyUp（不解析焦点、不做快捷键匹配）；
    // ②按 Core 的裁决处理后续（e.Handled 为 true 就把这次按键标成已处理）。
    // 焦点视图 → 冒泡 → 窗口级、Tab 遍历，全部在 Core 里完成。
    //
    // 挂点为什么是"作为 window.Content 的那个根元素"：WinUI 3 的
    // Microsoft.UI.Xaml.Window **不是** UIElement，压根没有路由事件可挂；
    // 而 XAML 的路由键事件必须落在可视树里的元素上。挂点在 MapContent /
    // ApplyTitleBar 中跟着首次"内容根换人"走，后续标题栏开关保持根不变。
    //
    // 为什么挂 Preview（隧穿）而不是 KeyDown（冒泡）：
    // 冒泡事件只有在"某个元素真的拿到焦点"时才会产生，而且 Tab / 方向键 / Enter
    // 这类键会被 XAML 自己的焦点导航**在到达根之前**消费掉 —— 于是"窗口能看到哪些键"
    // 退化成"取决于焦点落在哪类控件上"的猜谜（与 WinForms 桥放弃 KeyPreview、
    // 改用消息过滤器是同一型问题）。Preview 是自根向下的隧穿阶段，在焦点元素处理
    // 之前到达我们手里，Tab 也在其中 —— 与 GTK4 桥用 Gtk.PropagationPhase.Capture 同思路。
    // handledEventsToo: true 的用处是"就算中间层也 preview 过并标了 Handled，我们照样看得到"。

    /// <summary>当前挂着键盘路由的根元素（null = 尚未挂）。</summary>
    FrameworkElement? _keyRoot;

    /// <summary>
    /// 把键盘路由挂到 <paramref name="root"/> 上。同一实例重复调用幂等；
    /// 换了实例会先把旧的摘干净；传 <c>null</c> = 只摘不挂。
    /// </summary>
    void AttachKeyRouting(FrameworkElement? root)
    {
        if (ReferenceEquals(_keyRoot, root)) return;
        DetachKeyRouting();
        if (root is null) return;
        _keyRoot = root;
        root.AddHandler(UIElement.PreviewKeyDownEvent, (KeyEventHandler)Root_KeyDown, handledEventsToo: true);
        root.AddHandler(UIElement.PreviewKeyUpEvent, (KeyEventHandler)Root_KeyUp, handledEventsToo: true);
    }

    void DetachKeyRouting()
    {
        if (_keyRoot is not { } root) return;
        // 先清字段再解绑（DisconnectHandler 的既有姿势）：解绑若抛，字段已归位，
        // 下一次 Attach 不会误以为"还挂着"而跳过。
        _keyRoot = null;
        root.RemoveHandler(UIElement.PreviewKeyDownEvent, (KeyEventHandler)Root_KeyDown);
        root.RemoveHandler(UIElement.PreviewKeyUpEvent, (KeyEventHandler)Root_KeyUp);
    }

    // ————————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————————
    // 接线点在 MapContent 的"内容根"上（与 AttachKeyRouting 同一个出口、同一条幂等语义）：
    // 根元素可能是标题栏包裹层（chrome 模式）或用户根 —— 两者的本地坐标都等于窗口客户区
    // 坐标，与本类 ScreenToLocal 的返回值同口径，因此 GetPosition(root) 可直接进 RouteSurface*。
    //
    // Enter / Over 阶段只给坐标、text / files 为 null；载荷在 Drop 里异步读完再路由（拿 Deferral
    // 把会话挂住）—— 与 GTK3 的"GetData → DragDataReceived"相同的"坐标先行、载荷后到"形状。

    FrameworkElement? _dragRoot;

    /// <summary>把拖放目的地挂到内容根上。同一实例幂等；换了实例先摘旧的。</summary>
    void AttachDragRouting(FrameworkElement? root)
    {
        if (ReferenceEquals(_dragRoot, root)) return;
        DetachDragRouting();
        if (root is null) return;
        // 宿主没注册 UseDragDrop ⇒ 完全不碰（应用内拖拽是纯 Core 合成，不经过这里）。
        if (!(MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)) return;

        _dragRoot = root;
        root.AllowDrop = true;   // WinUI 只给 AllowDrop = true 的元素派发拖放事件
        root.DragEnter += Root_DragEnter;
        root.DragOver += Root_DragOver;
        root.DragLeave += Root_DragLeave;
        root.Drop += Root_Drop;
    }

    void DetachDragRouting()
    {
        _dataDropVersion++;
        if (_dragRoot is not { } root) return;
        // 先清字段再解绑（DisconnectHandler 的既有姿势）：解绑若抛，字段已归位，
        // 下一次 Attach 不会误以为"还挂着"而跳过。
        _dragRoot = null;
        root.DragEnter -= Root_DragEnter;
        root.DragOver -= Root_DragOver;
        root.DragLeave -= Root_DragLeave;
        root.Drop -= Root_Drop;
    }

    void Root_DragEnter(object sender, Microsoft.UI.Xaml.DragEventArgs e) => RouteDrag(e, enter: true);

    void Root_DragOver(object sender, Microsoft.UI.Xaml.DragEventArgs e) => RouteDrag(e, enter: false);

    void RouteDrag(Microsoft.UI.Xaml.DragEventArgs e, bool enter)
    {
        var virtualView = VirtualWindow;
        var root = _dragRoot;
        if (virtualView is null || root is null || _windowClosed)
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
            return;
        }
        var p = e.GetPosition(root);
        var effect = DragDrop.RouteSurface(enter ? Input.DragPhase.Enter : Input.DragPhase.Over, virtualView, p.X, p.Y, null, null, null, DragModifiers(e), AllowedEffects(e));
        // The data can only be read after the drop, so a target that asks for it cannot answer yet; refusing here would prevent the drop.
        e.AcceptedOperation = effect == Input.DragEffect.None ? Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy
            : (Windows.ApplicationModel.DataTransfer.DataPackageOperation)(int)effect;
    }

    // The values of Copy, Move and Link are the same in both enumerations.
    static Input.DragEffect AllowedEffects(Microsoft.UI.Xaml.DragEventArgs e)
        => (Input.DragEffect)(int)e.AllowedOperations & (Input.DragEffect.Copy | Input.DragEffect.Move | Input.DragEffect.Link);

    static Input.ModifierKeys DragModifiers(Microsoft.UI.Xaml.DragEventArgs e)
    {
        var keys = e.Modifiers;
        return ((keys & Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Shift) != 0 ? Input.ModifierKeys.Shift : 0)
            | ((keys & Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control) != 0 ? Input.ModifierKeys.Ctrl : 0)
            | ((keys & Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Alt) != 0 ? Input.ModifierKeys.Alt : 0);
    }

    void Root_DragLeave(object sender, Microsoft.UI.Xaml.DragEventArgs e)
    {
        if (VirtualWindow is not { } virtualView || _windowClosed) return;
        DragDrop.RouteSurfaceLeave(virtualView);
    }

    long _dataDropVersion;
    async void Root_Drop(object sender, Microsoft.UI.Xaml.DragEventArgs e)
    {
        var virtualView = VirtualWindow;
        var root = _dragRoot;
        if (virtualView is null || root is null || _windowClosed)
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
            return;
        }

        // 载荷读取是异步的：Deferral 把 Drop 会话挂住，读完再路由、再 Complete ——
        // 不拿 Deferral 的话事件返回即视为完成，异步路由会落在会话结束之后。
        var version = ++_dataDropVersion;
        var deferral = e.GetDeferral();
        try
        {
            var p = e.GetPosition(root); var keys = DragModifiers(e); var allowed = AllowedEffects(e);
            string? text = null;
            if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
                text = await e.DataView.GetTextAsync();
            // 文件与文本可以同时在场（拖一批文本文件）；各读各的，互不遮蔽。
            using var imports = await ClipboardPlatform.ReadFileImportsAsync(e.DataView);
            var files = imports.Files.Select(file => new Input.DragFile(file)).ToArray();
            if (version != _dataDropVersion || _windowClosed || !ReferenceEquals(VirtualWindow, virtualView)
                || !ReferenceEquals(_dragRoot, root)) return;
            var transferFormats = e.DataView.AvailableFormats.Select(name => name == Windows.ApplicationModel.DataTransfer.StandardDataFormats.Html ? DataTransferPackage.Html : name == Windows.ApplicationModel.DataTransfer.StandardDataFormats.Rtf ? DataTransferPackage.Rtf : name == Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text ? DataTransferPackage.Text : name).Where(name => name.Contains('/')).Take(DataTransferPackage.MaximumFormats).ToArray();
            var transfer = await ClipboardPlatform.ReadDataAsync(e.DataView, transferFormats);
            if (version != _dataDropVersion || _windowClosed || !ReferenceEquals(VirtualWindow, virtualView) || !ReferenceEquals(_dragRoot, root)) return;
            e.AcceptedOperation = (Windows.ApplicationModel.DataTransfer.DataPackageOperation)(int)DragDrop.RouteSurface(Input.DragPhase.Drop, virtualView, p.X, p.Y, text, files, transfer, keys, allowed);
        }
        catch { e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None; }
        finally
        {
            deferral.Complete();
        }
    }

    // ————————— 「平台就绪」：补一次失效 + 报一次 PlatformInitialized（首屏 0×0 的收敛点） —————————
    //
    // 背景：Core 的**首次测量**发生在 XAML 根
    // 就绪**之前** —— 那一刻 `XamlRoot` 还是 null，于是任何"必须问原生控件才能量自己"的控件
    // （`Button` 的 `IIntrinsicSizeReporter`）只能答"答不出"，Core 按缺省 0 落帧。
    //
    // **客户区尺寸那条既有通道救不回来**：`Window.ClientWidth/ClientHeight` 变化确实会让
    // Core 重排（见 Window.OnBindablePropertyValueChanged），但实测那一趟也早于 XamlRoot ——
    // 探针读数（真页面 ButtonWindow，一次运行内）：
    //
    //   时刻                     XamlRoot   ClientWidth   ①a.DesiredSize
    //   Shown（窗口刚上屏）        null       845.333      0×0
    //   Shown + 下一趟消息         null       845.333      0×0
    //   ★ 内容根 Loaded            有         845.333      0×0 → 失效后 52.667×32
    //
    // 也就是：那次重排量到的仍是 0；而此后客户区不再变化，`SetValue` 的相等短路会把
    // 后续失效吃掉 ⇒ 那个 0 被一直留着。**关键差别就在 ClientWidth 与 XamlRoot 谁先到。**
    //
    // XAML 自己知道"根什么时候真的活了"：内容根的 `Loaded`。实测该时刻 `XamlRoot` 已经是"有"，
    // 因此它是这条链上**唯一**可用的就绪信号（这也是候选 (a) 的触发点从"Activated 首次"
    // 改到"内容根 Loaded"的原因 —— Activated 已被实测证明太早）。
    //
    // 位置与语义都和 `AttachKeyRouting` / `AttachDragRouting` 一致：同一个"内容根换人"出口、
    // 同一份幂等语义、同样在 Disconnect 时摘掉。**不做树遍历、不看具体控件** ——
    // 补的是"平台从此能回答测量了"这一件事，任何受此影响的自测量控件都一并受益。
    //
    // 就绪这一刻有**两件事**要做，都落在 `ReportPlatformInitialized()` 里（顺序见那里的说明）：
    //   ① 对布局根 `InvalidateMeasure()` —— 让此前量不到的控件重测一次（修首屏 0×0）；
    //   ② 报一次 `IPlatformInitialized.PlatformInitialized` —— 让应用能在"平台已经能回答测量"之后再读一次。
    //      事件定义在 IPlatformInitialized（由 View 实现 ⇒ 窗口与原生控件共用同一个），
    //      不挂在 IView 上是因为自绘控件也继承 IView 却根本没有这个时刻。
    // 缺 ② 时的症状：画面已经对了（控件撑开了），而**应用自己读出来的数字还是 0**
    //（样品页 `ButtonWindow` 首屏读数就是这个）。

    /// <summary>当前挂着"就绪失效"的内容根（null = 尚未挂）。</summary>
    FrameworkElement? _initializedRoot;

    /// <summary>
    /// "平台就绪"是否已经报过（<see cref="IPlatformInitialized.PlatformInitialized"/> 是**一次性**的，
    /// 去重责任在桥这一侧）。换窗口时在 <c>DisconnectHandler</c> 里复位 —— 见那里的说明。
    /// </summary>
    bool _initializedRaised;

    /// <summary>
    /// 把"就绪失效"挂到内容根上。同一实例重复调用幂等；换了实例先摘旧的。
    /// 传入时若该根<b>已经</b> Loaded（内容根换人时的常态），立刻补一次而不是干等一个
    /// 不会再来的 `Loaded`。
    /// </summary>
    void AttachPlatformInitialization(FrameworkElement? root)
    {
        if (ReferenceEquals(_initializedRoot, root)) return;
        DetachPlatformInitialization();
        if (root is null) return;
        _initializedRoot = root;

        if (root.IsLoaded)
        {
            ReportPlatformInitialized();
            return;
        }
        root.Loaded += Root_Loaded;
    }

    void DetachPlatformInitialization()
    {
        if (_initializedRoot is { } root) root.Loaded -= Root_Loaded;
        _initializedRoot = null;
    }

    void Root_Loaded(object sender, RoutedEventArgs e)
    {
        // 一次性：这件事只与"这个根首次活过来"有关，Loaded 之后再没有新信息。
        // 不摘也能跑（Loaded 不会因布局而重复触发），但留着会让内容根换人时多挂一份回调。
        if (sender is FrameworkElement fe) fe.Loaded -= Root_Loaded;
        if (!ReferenceEquals(sender, _initializedRoot)) return;
        ReportPlatformInitialized();
    }

    /// <summary>
    /// 平台就绪：先在布局根上补一次失效，再报一次
    /// <see cref="IPlatformInitialized.PlatformInitialized"/>。
    ///
    /// <para>
    /// <b>两步的顺序不能反</b>：<c>InvalidateMeasure()</c> 会<b>当场</b>跑完一趟完整布局
    ///（先 Measure 再 Arrange，见 <c>View.PerformLayout</c>），所以 <c>PlatformInitialized</c> 的处理器里
    /// 读到的 <c>DesiredSize</c> / <c>LayoutRect</c> 已经是重测后的值。应用（样品页读数就是）
    /// 挂这个事件的全部目的就是"首次真实布局之后再读一次"，先报后测等于让它们读到旧值。
    /// 这条顺序是 <see cref="IPlatformInitialized"/> 契约的一部分，不只是本桥的实现细节。
    /// </para>
    ///
    /// <para>
    /// 幂等、无循环：布局本身不改变视觉树，所以不会反过来再触发一次 <c>Loaded</c>；
    /// <c>PlatformInitialized</c> 是一次性的，这里用 <c>_initializedRaised</c> 挡住重复上报
    ///（内容根换人时会再走一遍本方法，那时不能再报第二次）—— Core 侧
    /// <see cref="IPlatformInitialized.OnPlatformInitialized"/> 另有幂等兜底，两层是刻意的，
    /// 与 <c>WebView</c> 的 <c>Initialized</c> 同一条约定（那里也写明了"桥侧去重 + 实现里再兜"）。
    /// </para>
    /// </summary>
    void ReportPlatformInitialized()
    {
        if (VirtualWindow is not { } virtualView || _windowClosed) return;
        virtualView.InvalidateMeasure();

        if (_initializedRaised || !ReferenceEquals(VirtualWindow, virtualView)) return;
        _initializedRaised = true;
        virtualView.OnPlatformInitialized();
    }

    void Root_KeyDown(object sender, KeyRoutedEventArgs e) => RouteKey(e, isDown: true);

    void Root_KeyUp(object sender, KeyRoutedEventArgs e) => RouteKey(e, isDown: false);

    void RouteKey(KeyRoutedEventArgs e, bool isDown)
    {
        var virtualView = VirtualWindow;
        if (virtualView is null || _windowClosed || _keyRoot is not { } root ||
            !WinUIKeyRouting.OwnsOrigin(root, e.OriginalSource)) return;
        WinUIKeyRouting.Route(e, isDown, virtualView);
    }

    // —— 事件触发 ——

    /// <summary>
    /// "首次激活"是否已经上报过 —— 把 <c>Loaded</c> / <c>Shown</c> / 首次客户区同步压成**每窗口一次**。
    ///
    /// <para>
    /// ★ <b>必须是实例字段，不能是 <c>static</c></b>：一个 handler 管一个原生 <c>Window</c>，
    /// 而 <c>static</c> 是**进程级**的 —— 同一进程里<b>第二个窗口永远等不到</b>
    /// <see cref="IView.Loaded"/>。
    /// </para>
    ///
    /// <para>
    /// 另外三个桥的同名守卫都是**每窗口**的，只有这里曾是进程级：GTK3 / GTK4 是实例字段
    /// <c>_loadedRaised</c>，WinForms 走原生 <c>Form.Load</c>（每窗体各触发一次，连守卫都不需要）。
    /// </para>
    ///
    /// <para>
    /// 与 <c>_initializedRaised</c> 同一套复用语义：handler 会被 <c>SetVirtualView</c> 挂到另一个窗口上，
    /// 所以跟着窗口一起在 <c>DisconnectHandler</c> 里复位（那里的说明同适用于本字段）。
    /// </para>
    /// </summary>
    bool _loadedFired;

    void Window_Activated(object sender, WindowActivatedEventArgs e)
    {
        if (VirtualWindow is not { } virtualView || _windowClosed || !ReferenceEquals(sender, WindowPlatformView?.View)) return;
        switch (e.WindowActivationState)
        {
            case WindowActivationState.CodeActivated:
            case WindowActivationState.PointerActivated:
                virtualView.OnActivated(EventArgs.Empty);
                if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
                if (!_loadedFired)
                {
                    _loadedFired = true;
                    virtualView.OnLoaded();
                    if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
                    if (_connectedAppWindow is { } appWindow) SyncWindowVisibility(appWindow);
                    UpdateClientSizeFromWindow();
                }
                break;
            case WindowActivationState.Deactivated:
                try { WinUIPointerInput.CancelWindow((sender as Window)?.Content); }
                finally { virtualView.OnDeactivated(EventArgs.Empty); }
                break;
        }
    }
    void Window_SizeChanged(object sender, WindowSizeChangedEventArgs e)
    {
        if (VirtualWindow is not { } virtualView || _windowClosed || !ReferenceEquals(sender, WindowPlatformView?.View)) return;
        SyncWindowStateFromPresenter();
        if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
        virtualView.OnSizeChanged();
        UpdateClientSizeFromWindow();

        // 窗口 region 不随窗口缩放，尺寸一变必须按新尺寸重建 —— 与 WinForms/GTK3
        // 的 resize 重放同一条规则。没设 Shape 时 ApplyWindowShape 零成本返回。
        ApplyWindowShape();
    }
    void Window_Closed(object sender, WindowEventArgs e)
    {
        _windowedPresenter = null;
        _captionInteraction?.Dispose(); _captionInteraction = null;
        if (VirtualWindow is not { } virtualView || _windowClosed || !ReferenceEquals(sender, WindowPlatformView?.View)) return;
        _inputRegion?.Dispose(); _inputRegion = null;
        _captionTheme = null;
        RestoreOrdinaryInput();
        _windowClosed = true;
        _inputBlock.Detach();
        DetachAppWindowEvents();
        try
        {
            // Native destruction can bypass both close requests (for example, teardown).
            if (!_closeRequest.IsApproved)
                virtualView.OnClosing(new WindowClosingEventArgs(isCancelable: false));
            virtualView.OnClosed(EventArgs.Empty);
            if (ReferenceEquals(VirtualWindow, virtualView)) virtualView.OnUnloaded();
        }
        finally
        {
            // Native references can outlive Closed. Disconnect the retired
            // bridge after notifying the virtual window, unless a callback
            // already disconnected or replaced it.
            if (ReferenceEquals(VirtualWindow, virtualView))
                ((IViewHandler)this).DisconnectHandler();
        }
    }
    void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_windowClosed || !ReferenceEquals(sender, _connectedAppWindow) || VirtualWindow is not { } virtualView) return;
        // 平台端窗口位置变化回写到 VirtualView
        if (args.DidPositionChange)
        {
            // ⚠️ AppWindow.Position 是**物理**像素（Win32 屏幕坐标），
            // 而 Core 的 X/Y 是**逻辑**像素 —— 必须除以缩放，与 MapX / MapY 的
            // "× scale" 严格互逆。不换算会形成正反馈环：
            //   位置变化 → 物理值写进逻辑属性 → MapX 再乘一次 scale → Move 到 scale 倍远
            //   → 又触发一次位置变化 …… 每来一个事件窗口就往外跳 scale 倍。
            // 100% 缩放下 scale = 1 恰好无害（这正是它长期没被发现的原因），
            // 一旦缩放 > 1（用户报的正是这种），窗口会在几次拖动内飞出屏幕外找不回来。
            // 这与 WinForms 桥 Form_LocationChanged 的 Dpi.ToLogical 是同一条规则。
            var pos = sender.Position;
            var window = WindowPlatformView?.View;
            double scale = window is null ? 1.0 : DpiScale(window);
            virtualView.X = pos.X / scale;
            if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
            virtualView.Y = pos.Y / scale;
            if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
            virtualView.OnLocationChanged(EventArgs.Empty);
        }
        // 平台端窗口状态变化（最大化/最小化/还原）回写到 VirtualView
        if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
        if (args.DidPresenterChange)
        {
            if (!_changingFullScreen && WindowPlatformView?.View is { } currentWindow)
                _fullScreenTransition?.Observe(currentWindow.AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen);
            SyncWindowStateFromPresenter();
        }
        if (args.DidSizeChange && ReferenceEquals(VirtualWindow, virtualView) && !_windowClosed)
        { virtualView.OnSizeChanged(); UpdateClientSizeFromWindow(); }
        if (args.DidVisibilityChange) SyncWindowVisibility(sender);
    }
    void SyncWindowVisibility(AppWindow appWindow)
    {
        if (_windowClosed || !ReferenceEquals(appWindow, _connectedAppWindow) || VirtualWindow is not { } virtualView) return;
        bool visible = appWindow.IsVisible;
        if (visible == virtualView.IsVisible) return;
        if (visible) virtualView.OnShown(EventArgs.Empty);
        else virtualView.OnHidden(EventArgs.Empty);
    }
    void Content_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateClientSizeFromWindow();
    }

    // 从平台 OverlappedPresenter 读取窗口状态并回写
    void SyncWindowStateFromPresenter()
    {
        if (VirtualWindow is not { } virtualView || _windowClosed || virtualView.IsFullScreen || _changingFullScreen) return;
        var window = WindowPlatformView?.View;
        if (window?.AppWindow?.Presenter is not OverlappedPresenter p) return;
        virtualView.WindowState = p.State switch
        {
            OverlappedPresenterState.Maximized => WindowState.Maximized,
            OverlappedPresenterState.Minimized => WindowState.Minimized,
            _ => WindowState.Normal
        };
    }

    // 客户区尺寸回写：必须取窗口真实的客户区（AppWindow.ClientSize 是物理像素，按 DPI 换回 DIP），
    // 不能读 Content 的 ActualWidth —— 那个 Canvas 的 Width/Height 正是布局自己写上去的结果，
    // 读回来会形成自反馈：布局算多大，客户区就报多大，窗口再伸缩也纠正不回来。
    // 这里也是"首次打开内容被裁"的收敛点：第一趟布局只能拿 Window.Width/Height 兜底，
    // 客户区一到就重排一次；之后 SetValue 的值相等检查会自然止住循环。
    void UpdateClientSizeFromWindow()
    {
        if (VirtualWindow is not { } virtualView || _windowClosed) return;
        var window = WindowPlatformView?.View;
        if (window?.AppWindow is null) return;
        double scale = DpiScale(window);
        var cs = window.AppWindow.ClientSize;
        using (WindowLayout.BeginUpdate(virtualView))
        {
            if (_titleBarHost is not null) RefreshTitleBarMetrics(virtualView);
            virtualView.ClientWidth = cs.Width / scale;
            if (!ReferenceEquals(VirtualWindow, virtualView) || _windowClosed) return;
            virtualView.ClientHeight = Math.Max(0, cs.Height / scale - (_titleBarHost is null ? 0 : WindowTitleBarPolicy.ContentInset(virtualView, virtualView.TitleBarHeight)) - MenuBandHeight());
        }
        if (ReferenceEquals(VirtualWindow, virtualView) && !_windowClosed)
            virtualView.InvalidateWindowEnvironment();

    }

    void EmptyDispose() { }

    // —— 窗口材质（Backdrop）：WinUI 用 Window.SystemBackdrop 属性分配 Mica/DesktopAcrylic 等 SystemBackdrop 对象
    //
    // 背景色已收敛到 IView.Background，由框架侧 ViewMapper 统一分发，这里实现能力接口即可。
    //
    // 曾经的实现是空方法，注释写着"不修改 Window.Content 根元素的 Background，
    // 避免覆盖用户在 XAML 中自定义的背景"。那个顾虑在收敛到 IView.Background 之后自然消失了：
    // 框架只在 Background 被<b>显式设过</b>时才写（默认 null = 不干预），
    // 所以"用户自己设"与"框架帮用户设"不会再冲突 —— 用户不设，框架就不碰。
    // 本平台支持哪些形态：
    //   SolidColorBrush      → 内容根元素的 Background
    //   LinearGradientBrush  → 内容根元素的原生渐变（复用 PanelHandler.CreateGradientBrush，零换算）
    //   RadialGradientBrush  → 内容根元素的原生径向渐变（复用 PanelHandler.CreateRadialGradientBrush，零换算）
    //   ImageBrush           → 内容根元素的原生 ImageBrush（复用 PanelHandler.ToWinUIFillBrush，零换算）
    //   其余                 → 降级为不干预
    //
    // 窗口的填充出口与 Backdrop（SystemBackdrop 的 Mica/Acrylic）共用同一个"客户区表面"，
    // 但两者在这套 API 里<b>不冲突</b>：SystemBackdrop 是窗口合成层，root.Background 是内容根元素，
    // 不透明的填充天然把材质整个盖住 —— 这本身就是"显式填充压过材质"的直观表现，
    // 不需要额外的优先级判断（对照：Wasm / iOS 等平台两件事写在同一个属性上，必须显式收口）。
    //
    // 参数类型写全名：本文件 using 了 Microsoft.UI.Xaml.Media，那里也有一个 Brush，
    // 与 MicroSugar.Mxui.Media.Brush 构成 CS0104 二义。
    // 而这个 using 不能省 —— TryGetSolid 是 MicroSugar.Mxui.Media 下的扩展方法。
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        // WinUI 的 Window 类本身没有 Background 属性，只能画在它的内容根元素上。
        if (_windowClosed || WindowPlatformView?.View?.Content is not Microsoft.UI.Xaml.Controls.Panel root) return;

        switch (brush)
        {
            case MicroSugar.Mxui.Media.LinearGradientBrush gradient:
                // 零换算：XAML 的 MappingMode 默认就是 RelativeToBoundingBox，
                // 起止点与色标的含义与 Mxui 完全一致，连 LinearGradientProjection 都用不上。
                // 也因此不需要在 SetFrame 里重算 —— 相对坐标由 XAML 在布局时自己解析。
                root.Background = PanelHandler.CreateGradientBrush(gradient);
                return;

            case MicroSugar.Mxui.Media.RadialGradientBrush radial:
                // 同样是零换算：RadialGradientBrush 的 Center / RadiusX / RadiusY /
                // GradientOrigin 都收 0~1 相对值，与 Mxui 的属性一一对应。
                root.Background = PanelHandler.CreateRadialGradientBrush(radial);
                return;

            case MicroSugar.Mxui.Media.SolidColorBrush solid:
                // 全名限定：本文件同时 using 了 Microsoft.UI.Xaml.Media，
                // 那里也有一个 SolidColorBrush，裸写会 CS0104 二义。
                root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                    Windows.UI.Color.FromArgb(solid.Color.A, solid.Color.R, solid.Color.G, solid.Color.B));
                return;

            case MicroSugar.Mxui.Media.ImageBrush image:
                // 贴图复用面板侧那一个转换出口（含 ImageStretch → WinUI Stretch 的映射，零换算），
                // 窗口与容器走同一条路 —— 不留第二份实现，避免又出现"一边支持一边不支持"。
                root.Background = PanelHandler.ToWinUIFillBrush(image);
                return;

            default:
                // 不干预（null）与"本平台画不了的形态"收敛到同一个动作：
                // 撤下框架设过的画刷，交还给主题默认（ThemeResource 决定）。
                // 两者在行为上没有任何区别，所以这里不必区分 —— 见 BrushExtensions.TryGetSolid。
                root.ClearValue(Microsoft.UI.Xaml.Controls.Panel.BackgroundProperty);
                return;
        }
    }

    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (!IsBackdropSupportedOnSystem(v.Backdrop))
        {
            // 系统不支持材质：退化为 None/Solid/Transparent 兜底
            if (w.SystemBackdrop is not null) w.SystemBackdrop = null;
            if (h is WindowHandler unsupportedHandler) unsupportedHandler.UpdateGpuInputRegion();
            return;
        }
        // 通过类型比较避免重复构造和赋值
        var currentType = w.SystemBackdrop?.GetType();
        switch (v.Backdrop)
        {
            case WindowBackdropKind.Mica:
                if (currentType != typeof(MicaBackdrop))
                    w.SystemBackdrop = new MicaBackdrop();
                else if (w.SystemBackdrop is MicaBackdrop mica && mica.Kind != MicaKind.Base)
                    mica.Kind = MicaKind.Base;
                break;
            case WindowBackdropKind.MicaAlt:
                if (currentType != typeof(MicaBackdrop))
                    w.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                else if (w.SystemBackdrop is MicaBackdrop micaAlt && micaAlt.Kind != MicaKind.BaseAlt)
                    micaAlt.Kind = MicaKind.BaseAlt;
                break;
            case WindowBackdropKind.Acrylic:
            case WindowBackdropKind.AcrylicThin:
                if (currentType != typeof(DesktopAcrylicBackdrop))
                    w.SystemBackdrop = new DesktopAcrylicBackdrop();
                break;
            case WindowBackdropKind.Transparent:
                if (w.SystemBackdrop is not TransparentWindowBackdrop)
                    w.SystemBackdrop = new TransparentWindowBackdrop(WindowNative.GetWindowHandle(w));
                break;
            case WindowBackdropKind.Solid:
                if (w.SystemBackdrop is not null) w.SystemBackdrop = null;
                break;
        }
        if (h is WindowHandler handler) handler.UpdateGpuInputRegion();
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        q.TrySetResult(IsBackdropSupportedOnSystem(q.Kind));
    }

    /// <summary>
    /// 本系统是否支持该材质（Mica / 亚克力要 Windows 11，即 build 22000 起）。
    /// <c>internal</c> 是为了让 <see cref="PopupHandler"/> 复用同一个门槛 ——
    /// 窗口与浮层的系统要求必须是同一个，不能各写一份然后慢慢走偏。
    /// </summary>
    internal static bool IsBackdropSupportedOnSystem(WindowBackdropKind kind)
    {
        switch (kind)
        {
            case WindowBackdropKind.None:
            case WindowBackdropKind.Solid:
            case WindowBackdropKind.Transparent:
                return true;
            case WindowBackdropKind.Mica:
            case WindowBackdropKind.MicaAlt:
            case WindowBackdropKind.Acrylic:
            case WindowBackdropKind.AcrylicThin:
                return OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
            default:
                return false;
        }
    }

    // —— 输入命中（桌面挂件骨架 ①）——

    /// <summary>
    /// GPU 窗口输入区域与整窗穿透共用 Windows 输入桥；单独写
    /// WS_EX_TRANSPARENT 不足以提供跨进程命中穿透。
    ///
    /// <para>
    /// <b>句柄从哪来</b>：<c>PlatformView.Handle</c> 就是
    /// <c>CreatePlatformElement</c> 里 <c>WindowNative.GetWindowHandle</c> 的结果。
    /// 与 WinForms 不同，WinUI 的窗口句柄不会被"重建"（没有 <c>RecreateHandle</c>
    /// 这类机制），所以不需要 <c>CreateParams</c> 那种兜底，直接改样式位即可。
    /// </para>
    ///
    /// <para>
    /// <b>值缓存</b>：样式位可读，所以这里先读再比对，避免每次映射都无谓地写一次
    /// 并触发 <c>SetWindowPos</c> 带来的框架刷新。
    /// </para>
    /// </summary>
    static void MapInputTransparent(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler) handler.UpdateGpuInputRegion();
    }

    private void UpdateGpuInputRegion()
    {
        var hwnd = WindowPlatformView?.Handle ?? 0;
        var v = VirtualWindow;
        if (hwnd == 0 || _windowClosed || v is null) return;
        if (v.Backdrop == WindowBackdropKind.Transparent && WindowPlatformView?.View?.Content is FrameworkElement root)
        {
            RestoreOrdinaryInput();
            if (_inputRegion is not null && !_inputRegion.HasRoot(root)) { _inputRegion.Dispose(); _inputRegion = null; }
            _inputRegion ??= new(hwnd, root);
            _inputRegion.Configure(WindowInputRegions.InNativeClient(v), v.IsInputTransparent, v.Shape);
        }
        else
        {
            if (_inputRegion is not null)
            {
                _inputRegion.Dispose(); _inputRegion = null;
                // Leaving transparent composition must replay the ordinary visual
                // shape even when the Shape property itself has not changed.
                if (v.Backdrop != WindowBackdropKind.Transparent) ApplyWindowShape();
            }
            // Whole-window transparency remains available to ordinary windows.
            // Regional input requires the transparent GPU presentation plane.
            if (!v.IsInputTransparent) { RestoreOrdinaryInput(); return; }
            var style = User32Interop.GetWindowLongPtr(hwnd, -20);
            if (_ordinaryInputWindow == 0) { _ordinaryInputWindow = hwnd; _ordinaryInputBits = style & 0x80020; }
            if ((style & 0x80020) != 0x80020)
            {
                User32Interop.SetWindowLongPtr(hwnd, -20, style | 0x80020);
                User32Interop.RefreshFrame(hwnd);
            }
        }
    }

    private void RestoreOrdinaryInput()
    {
        if (_ordinaryInputWindow == 0) return;
        var window = _ordinaryInputWindow; _ordinaryInputWindow = 0;
        var style = User32Interop.GetWindowLongPtr(window, -20);
        User32Interop.SetWindowLongPtr(window, -20, (style & ~0x80020) | _ordinaryInputBits);
        User32Interop.RefreshFrame(window);
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    /// <summary>
    /// 圆角 → <c>DWMWA_WINDOW_CORNER_PREFERENCE</c>（见 <see cref="DwmApiInterop"/>）。
    ///
    /// <para>
    /// <b>半径被量化</b>：DWM 只认系统定义的圆角档位，任意大于 0 的 CornerRadius
    /// 在本平台都得到同一个系统圆角 —— Win11 的能力上限，不是参数被丢弃。
    /// 设 0 显式写 DoNotRound，让"圆 → 方"切换能真正还原
    /// （Win11 对无边框 Presenter 的默认就是方角，但明确写回才不依赖默认值）。
    /// </para>
    ///
    /// <para>
    /// <b>句柄从哪来</b>：与 <see cref="MapInputTransparent"/> 同源 ——
    /// <c>PlatformView.Handle</c> 是 <c>CreatePlatformElement</c> 里
    /// <c>WindowNative.GetWindowHandle</c> 的结果，WinUI 的句柄不会被重建，
    /// 一次性下发即可。Win10 上写入失败，静默降级（方角）。
    /// </para>
    /// </summary>
    static void MapCornerRadius(IWindowHandler h, IWindow v)
    {
        var hwnd = h?.PlatformView?.Handle ?? 0;
        if (hwnd == 0 || v is null) return;

        // Shape 压过 CornerRadius（IWindow.Shape 的关系注释）：自由形状接管轮廓时
        // 不再圆化 —— DWM 圆角按窗口矩形裁，叠在 region 上会把轮廓的角再削一次。
        // Standard WindowCornerPreference: an explicit preference wins over the rounding CornerRadius implies.
        var pref = v.Shape is null && v is IWindowCornerPreference { CornerPreference: not WindowCornerPreference.Default } explicitCorner
            ? (DwmApiInterop.WindowCornerPreference)(int)explicitCorner.CornerPreference
            : v.CornerRadius > 0 && v.Shape is null
            ? DwmApiInterop.WindowCornerPreference.Round
            : DwmApiInterop.WindowCornerPreference.DoNotRound;
        DwmApiInterop.SetWindowCornerPreference(hwnd, pref);
    }

    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(q.Kind switch
        {
            // 圆角走 DWM，Win11 才有；Win10 降级为内容级方案（应用层组合）。
            WindowShapeKind.RoundedCorners => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000),
            // Region 档位：SetWindowRgn 全版本可用，并集轮廓经 GDI region
            // （CreateXxxRgn + CombineRgn(RGN_OR)）挂到 hwnd，命中由系统跟随轮廓。
            WindowShapeKind.Region => true,
            WindowShapeKind.InputRegion => v.Backdrop == WindowBackdropKind.Transparent,
            _ => false,
        });
    }

    // —— 窗口形状（异形窗口 ②：自由形状）——

    // 是否已给当前句柄挂过 region（Shape → null / 全退化时精准撤下，避免空转）。
    bool _regionApplied;

    /// <summary>
    /// 自由形状 → GDI region 并集 → <c>SetWindowRgn</c>。<b>视觉与输入一起裁</b>，
    /// 轮廓来源的优先级（Shape 压过 CornerRadius）、硬边无 AA 的代价与 WinForms 侧
    /// 的 MapShape 完全同构（详见那边的注释）。区别只在两处：
    /// ① 本平台无 System.Drawing 依赖，几何走纯 GDI（<see cref="GdiRegionInterop"/>）；
    /// ② WinUI 句柄不重建，resize 重放挂在 Window_SizeChanged 即可（无 HandleCreated 钩子）。
    /// 坐标：相对客户区 → 按窗口客户区尺寸投影 → 加客户区相对窗口原点的边框偏移。
    /// </summary>
    static void MapShape(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || v is null) return;
        handler.ApplyWindowShape();

        // Shape 增删改变"谁拥有轮廓"：撤下 Shape 时 DWM 圆角要回来 —— 与
        // MapCornerRadius 里同一条优先级判断（Shape 压过 CornerRadius）。
        var hwnd = handler.PlatformView?.Handle ?? 0;
        if (hwnd == 0) return;
        var pref = v.CornerRadius > 0 && v.Shape is null
            ? DwmApiInterop.WindowCornerPreference.Round
            : DwmApiInterop.WindowCornerPreference.DoNotRound;
        DwmApiInterop.SetWindowCornerPreference(hwnd, pref);
    }

    void ApplyWindowShape()
    {
        var hwnd = WindowPlatformView?.Handle ?? 0;
        if (hwnd == 0) return;
        var v = VirtualWindow;

        if (v?.Backdrop == WindowBackdropKind.Transparent)
        {
            UpdateGpuInputRegion();
            _regionApplied = false;
            return;
        }

        if (v?.Shape is not { } shape)
        {
            ClearWindowRegion(hwnd);
            return;
        }

        // 客户区尺寸与客户区相对窗口原点的偏移（无边框窗口恒为 0,0）。
        if (!GdiRegionInterop.GetWindowRect(hwnd, out var windowRect)) return;
        var clientOrigin = new GdiRegionInterop.POINT(0, 0);
        if (!GdiRegionInterop.ClientToScreen(hwnd, ref clientOrigin)) return;
        int offX = clientOrigin.X - windowRect.Left;
        int offY = clientOrigin.Y - windowRect.Top;
        int width = windowRect.Right - windowRect.Left - 2 * offX;
        int height = windowRect.Bottom - windowRect.Top - 2 * offY;
        if (width <= 0 || height <= 0) return;

        nint union = 0;
        try
        {
            foreach (var primitive in shape.Primitives)
            {
                nint part = PrimitiveRegion(primitive, width, height, offX, offY);
                if (part == 0) continue;

                if (union == 0)
                {
                    union = part;
                    continue;
                }

                // CombineRgn 的 dst 不能与 src 相同（原地改写语义未定义），
                // 用"新 dst + 旧并集 + 新部件"三段式，随后删旧。
                nint combined = GdiRegionInterop.CreateRectRgn(0, 0, 0, 0);
                if (GdiRegionInterop.CombineRgn(combined, union, part, GdiRegionInterop.RGN_OR) == 0)
                {
                    GdiRegionInterop.DeleteObject(combined);
                }
                else
                {
                    GdiRegionInterop.DeleteObject(union);
                    union = combined;
                }
                GdiRegionInterop.DeleteObject(part);
            }

            if (union == 0)
            {
                // 全部基本形状退化：宁可矩形，不要空 region 裁没整个窗口。
                ClearWindowRegion(hwnd);
                return;
            }

            // 成功：句柄归系统，绝不能 DeleteObject（见 GdiRegionInterop 的 remarks）。
            if (GdiRegionInterop.SetWindowRgn(hwnd, union, redraw: true))
            {
                _regionApplied = true;
                union = 0;   // 所有权已移交，finally 不再回收
            }
        }
        finally
        {
            if (union != 0) GdiRegionInterop.DeleteObject(union);
        }
    }

    void ClearWindowRegion(nint hwnd)
    {
        if (!_regionApplied) return;
        GdiRegionInterop.SetWindowRgn(hwnd, 0, redraw: true);
        _regionApplied = false;
    }

    /// <summary>单个基本形状 → GDI region（相对坐标投影 + 窗口原点偏移）。0 = 退化。</summary>
    static nint PrimitiveRegion(WindowShapePrimitive primitive, int width, int height, int offX, int offY)
    {
        switch (primitive)
        {
            case WindowShapeRectangle rect:
            {
                int x0 = offX + (int)Math.Round(rect.Bounds.X * width);
                int y0 = offY + (int)Math.Round(rect.Bounds.Y * height);
                int x1 = offX + (int)Math.Round(rect.Bounds.Right * width);
                int y1 = offY + (int)Math.Round(rect.Bounds.Bottom * height);
                return x1 > x0 && y1 > y0 ? GdiRegionInterop.CreateRectRgn(x0, y0, x1, y1) : 0;
            }

            case WindowShapeEllipse ellipse:
            {
                double cx = ellipse.Center.X * width, cy = ellipse.Center.Y * height;
                double rx = ellipse.RadiusX * width, ry = ellipse.RadiusY * height;
                if (rx <= 0 || ry <= 0) return 0;
                int x0 = offX + (int)Math.Round(cx - rx), y0 = offY + (int)Math.Round(cy - ry);
                int x1 = offX + (int)Math.Round(cx + rx), y1 = offY + (int)Math.Round(cy + ry);
                return GdiRegionInterop.CreateEllipticRgn(x0, y0, x1, y1);
            }

            case WindowShapePolygon polygon:
            {
                var points = new GdiRegionInterop.POINT[polygon.Points.Count];
                for (int i = 0; i < points.Length; i++)
                {
                    points[i] = new GdiRegionInterop.POINT(
                        offX + (int)Math.Round(polygon.Points[i].X * width),
                        offY + (int)Math.Round(polygon.Points[i].Y * height));
                }
                // ALTERNATE（even-odd）：不依赖缠绕方向 —— 与 GTK3 扫描线的选型同理。
                return GdiRegionInterop.CreatePolygonRgn(points, points.Length, GdiRegionInterop.ALTERNATE);
            }

            default:
                return 0;   // 认不出的形状（新版本 Core）按退化处理，不抛
        }
    }

    // —— 自定义标题栏（模型 B：标题带由 Core 布局，系统按钮保留）——
    //
    // 本平台的落地通路：
    //   ExtendsContentIntoTitleBar = true   内容根铺满整个窗口（含原标题栏行）；
    //   SetTitleBar(host)                  透明 Canvas 成为拖拽/命中带，其子交互元素仍收点击；
    //   DWMWA_CAPTION_BUTTON_BOUNDS        系统按钮区矩形 → 标题带高度 + 宿主右侧让位。
    //
    // Two rows share a stable XAML root: the title band above the user content.
    // Changing the title band leaves the body surface mounted.

    // 窗口未 realize（DWM 查不到按钮区）时的经验值，逻辑像素。
    // 32 是标准 caption 高度；138 ≈ 三枚按钮 @100% 缩放的宽度。
    const double FallbackTitleBarHeight = 32d;
    const double FallbackTitleBarRightReserve = 138d;

    /// <summary>The root used for the lifetime of the native window.</summary>
    Microsoft.UI.Xaml.Controls.Grid? _titleBarRoot;

    /// <summary>标题带宿主（透明 Canvas），同时是 SetTitleBar 的拖拽带元素。</summary>
    Microsoft.UI.Xaml.Controls.Canvas? _titleBarHost;
    private PlatformInput.WindowsCaptionInteraction? _captionInteraction;

    /// <summary>包裹根 row1 中的用户内容；切换标题栏时不重新挂载。</summary>
    FrameworkElement? _row1Content;

    static void MapTitleBarOptions(IWindowHandler h, IWindow v)
    {
        MapTitleBarContent(h, v);
        MapWindowStyle(h, v);
        ApplyCaptionState(h, v);
    }

    static void ApplyCaptionState(IWindowHandler h, IWindow v)
    {
        var window = h.PlatformView?.View;
        if (window is not null && !v.IsFullScreen)
        {
            if (window.AppWindow.Presenter is OverlappedPresenter buttons)
            {
                var enabled = WindowTitleBarPolicy.Enabled(v);
                buttons.IsMaximizable = (enabled & WindowCaptionButtons.Maximize) != 0;
                buttons.IsMinimizable = (enabled & WindowCaptionButtons.Minimize) != 0;
            }
            if (h is WindowHandler handler) handler.ApplyTitleBarFrame(window, v);
            NativeCaptionButtonState.Apply(WinRT.Interop.WindowNative.GetWindowHandle(window),
                WindowTitleBarPolicy.Enabled(v), WindowTitleBarPolicy.Visible(v));
            if (h is WindowHandler owner) owner.UpdateClientSizeFromWindow();
        }
    }

    private void ApplyTitleBarFrame(Window window, IWindow view)
    {
        if (window.AppWindow.Presenter is not OverlappedPresenter presenter || view.IsFullScreen) return;
        var hasCustomTitleBar = _titleBarHost is not null;
        var showSystemTitleBar = WindowTitleBarPolicy.IsVisible(view) &&
            (view.WindowStyle != WindowStyle.None || WindowTitleBarPolicy.Visibility(view) == WindowTitleBarVisibility.Visible);
        var hasTitleBar = hasCustomTitleBar ? WindowTitleBarPolicy.NativeVisible(view) != WindowCaptionButtons.None : showSystemTitleBar;
        var hasBorder = view.WindowStyle != WindowStyle.None || (!hasCustomTitleBar && hasTitleBar);
        var hadTitleBar = presenter.HasTitleBar;
        if (presenter.HasBorder == hasBorder && hadTitleBar == hasTitleBar) return;
        presenter.SetBorderAndTitleBar(hasBorder, hasTitleBar);
        if (!hasCustomTitleBar && hasTitleBar && !hadTitleBar && !window.ExtendsContentIntoTitleBar)
        {
            // The presenter restores the frame. WinUI must also restore its
            // default title element and stop laying content out over the frame.
            window.ExtendsContentIntoTitleBar = true;
            RestoreSystemTitleBar(window, view);
        }
    }

    private void RestoreSystemTitleBar(Window window, IWindow view)
    {
        window.ExtendsContentIntoTitleBar = false;
        var title = view.Title ?? string.Empty;
        window.Title = title;
        window.AppWindow.Title = title;
        if (MxuiApplication.SharedApplication is { } app) _captionTheme?.Apply(app.ActualThemeVariant);
    }

    static void MapTitleBarContent(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler) return;
        var w = handler.PlatformView?.View;
        if (w is null || v is null) return;

        // A system title bar only needs a presenter update. Keep the mounted
        // content and WinUI's native title-bar mode intact when toggling it.
        if (v.TitleBarContent is null) handler.RemoveTitleBar(w, v);
        else handler.ApplyTitleBar(w, v);
    }

    static void MapIsTitleBarCustomSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not TitleBarSupportRequest q) return;
        // ExtendsContentIntoTitleBar + SetTitleBar 是 WinUI 3 的正式 API，全版本可用。
        q.TrySetResult(true);
    }

    /// <summary>
    /// 装配自定义标题栏：建包裹根、挂标题带宿主、搬用户根、打开 extend。
    /// 幂等 —— 已装配时只做标题带内容的换绑与几何刷新。
    /// </summary>
    void ApplyTitleBar(Window w, IWindow v)
    {
        if (_titleBarRoot is not { } root) return;
        if (_titleBarHost is null)
        {
            var host = new Microsoft.UI.Xaml.Controls.Canvas { IsHitTestVisible = true };
            Microsoft.UI.Xaml.Controls.Grid.SetRow(host, 0);
            root.RowDefinitions[0].Height = Microsoft.UI.Xaml.GridLength.Auto;
            root.Children.Add(host);
            _titleBarHost = host;
            w.ExtendsContentIntoTitleBar = true;
            w.SetTitleBar(host);
        }

        // 标题带内容挂到宿主上。它不在任何容器的 Children 里（是窗口的直属属性），
        // 所以由本 handler 负责挂载 —— 与 MapContent 挂 Content 是同一份职责。
        if (v.TitleBarContent?.Handler?.PlatformView?.View is FrameworkElement titleUi && _titleBarHost is { } barHost)
        {
            bool attached = false;
            for (int i = barHost.Children.Count - 1; i >= 0; i--)
            {
                var child = barHost.Children[i];
                if (ReferenceEquals(child, titleUi)) attached = true;
                else barHost.Children.RemoveAt(i);
            }
            if (!attached) barHost.Children.Add(titleUi);
        }
        else if (v.TitleBarContent is null) _titleBarHost?.Children.Clear();

        ApplyCaptionState(this, v);
    }

    /// <summary>
    /// 拆除标题带并恢复系统标题栏。保留正文及窗口根，避免卸载渲染表面。
    /// </summary>
    void RemoveTitleBar(Window w, IWindow v)
    {
        if (_titleBarRoot is not { } root || _titleBarHost is not { } host) return;
        w.SetTitleBar(null);
        _captionInteraction?.Dispose(); _captionInteraction = null;
        _titleBarHost = null;
        host.Children.Clear();
        root.Children.Remove(host);
        root.RowDefinitions[0].Height = new Microsoft.UI.Xaml.GridLength(0);

        // 先关 extend 再重放 WindowStyle —— Single 分支此刻才会真正收回 extend。
        RestoreSystemTitleBar(w, v);
        v.TitleBarHeight = 0d; v.TitleBarLayout = default;

        UpdateValue(nameof(IWindow.WindowStyle));
        UpdateValue(nameof(IWindow.ControlBox));
        UpdateValue(nameof(IView.Background));
        UpdateClientSizeFromWindow();
        UpdateGpuInputRegion();
    }

    /// <summary>
    /// 从 DWM 读系统按钮区几何，回写标题带高度并给宿主让出右侧按钮位。
    ///
    /// <para>
    /// <b>高度</b>：直接取按钮区高度（物理 ÷ DPI = 逻辑）。与系统按钮同源，
    /// DPI / 系统设置变化自动跟随 —— 比"写死 32"可靠。
    /// </para>
    ///
    /// <para>
    /// <b>右侧让位</b>：按钮区贴窗口右缘（含边框坐标），宿主右缘是客户区右缘。
    /// 换算：窗口宽 − 客户宽 ≈ 总边框，对半得侧边框；按钮左缘 − 侧边框 = 客户区坐标；
    /// 客户宽 − 该值 = 宿主内不可用宽度。查不到 DWM 值（窗口未 realize）时退经验值。
    /// </para>
    /// </summary>
    void RefreshTitleBarMetrics(IWindow v)
    {
        if (_titleBarHost is not { } host) return;
        var platformView = WindowPlatformView;
        var w = platformView?.View;
        if (w is null || _windowClosed) return;

        double scale = DpiScale(w);
        double height = FallbackTitleBarHeight;
        double rightReserve = FallbackTitleBarRightReserve;

        var hwnd = platformView?.Handle ?? 0;
        if (hwnd != 0
            && DwmApiInterop.TryGetCaptionButtonBounds(hwnd, out int bx, out _, out _, out int bh)
            && bh > 0)
        {
            height = bh / scale;

            if (w.AppWindow is { } aw && aw.ClientSize.Width > 0)
            {
                int sideBorder = Math.Max(0, (aw.Size.Width - aw.ClientSize.Width) / 2);
                double reservePhysical = aw.ClientSize.Width - (bx - sideBorder);
                if (reservePhysical > 0d) rightReserve = reservePhysical / scale;
            }
        }

        // 宽度约束写在宿主上而不是回传 Core：标题带内容的布局仍由 Core 排，
        // 但"系统按钮占了右边一截"是平台事实，Core 契约里没有它的位置
        //（保留区随 DPI/窗口状态实时变，走布局通道会引入一次失效循环）。
        height = WindowTitleBarPolicy.Height(v, height);
        if (WindowTitleBarPolicy.NativeVisible(v) == WindowCaptionButtons.None) rightReserve = 0;
        ApplyTitleBarOverlay(v);
        host.Visibility = height > 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        host.Height = height;
        host.Margin = new Microsoft.UI.Xaml.Thickness(0, 0, rightReserve, 0);

        double width = w.AppWindow.ClientSize.Width / scale;
        rightReserve = Math.Min(width, rightReserve);
        v.TitleBarLayout = new WindowTitleBarLayout(height, new Rect(0, 0, Math.Max(0, width - rightReserve), height),
            rightReserve > 0 ? new Rect(Math.Max(0, width - rightReserve), 0, rightReserve, height) : Rect.Zero,
            supportedVisibility: WindowTitleBarPolicy.UsesDrawingButtons(v) ? WindowCaptionButtons.All : WindowCaptionButtons.Minimize | WindowCaptionButtons.Maximize);
        if (Math.Abs(v.TitleBarHeight - height) > 0.01d) v.TitleBarHeight = height;
        if (hwnd != 0 && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            _captionInteraction ??= new(hwnd, point => VirtualWindow is { } model ? WindowCaptionInput.HitTest(model, point) : null);
            _captionInteraction.Refresh();
        }
        UpdateGpuInputRegion();
    }

}
