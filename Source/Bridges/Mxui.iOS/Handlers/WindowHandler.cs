using CoreGraphics;
using Foundation;
using UIKit;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<UIKit.UIWindow>>;
using MicroSugar.Mxui.Media;
using UView = UIKit.UIView;

namespace MicroSugar.Mxui.iOS;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<UIWindow>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter
{
    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }
    IOSWindowEnvironmentObservation? _environmentObservation;

    static void MapWindowEnvironment(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowEnvironmentRequest request || h.PlatformView?.View is not { } window) return;
        var handler = (WindowHandler)h;
        if (request.Invalidated is { } invalidated)
        {
            handler._environmentObservation?.Dispose();
            var observation = new IOSWindowEnvironmentObservation(window, invalidated);
            handler._environmentObservation = observation;
            request.Observation = observation;
        }
        var snapshot = IOSWindowEnvironmentObservation.Read(window, handler._environmentObservation);
        var inset = WindowTitleBarPolicy.ContentInset(v, v.TitleBarHeight);
        var content = snapshot.ContentBounds is { } box
            ? new Rect(box.X, box.Y + inset, box.Width, Math.Max(0, box.Height - inset)) : (Rect?)null;
        request.SetResult(snapshot.WithContentBounds(content));
    }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 UIKit 落地：<b>两个方向都是无操作</b>。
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
    /// 框架最近一次下发的填充。<c>null</c> = 不干预。
    /// 缓存它是因为 Backdrop 变更时也要重算窗口表面，需要回读这个值。
    /// </summary>
    Brush? _background;

    // 承载窗口背景（渐变或贴图）的自伸缩填充视图，插在窗口最底层（= 根视图控制器那个视图之下）。
    // 由 Handler 持有：它必须能随 Brush 的变化被换掉、被摘掉。
    BackgroundFillView? _fillView;

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.TitleBarContent)] = MapClientTitleBar,
        [nameof(IWindowTitleBarVisibility.TitleBarVisibility)] = MapClientTitleBar,
        [nameof(IWindow.RequestedTitleBarHeight)] = MapClientTitleBar,
        [nameof(IWindow.TitleBarLayoutMode)] = MapClientTitleBar,
        [nameof(IWindow.IsFullScreen)] = MapClientTitleBar,
        [nameof(IWindowSystemBars.SystemBarColor)] = MapSystemBars,
        [nameof(IWindowSystemBars.AutoSafeAreaPadding)] = MapSystemBars,
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindow.Content)] = MapContent,
        [nameof(IWindow.X)] = MapX,
        [nameof(IWindow.Y)] = MapY,
        [nameof(IWindow.Width)] = MapWidth,
        [nameof(IWindow.Height)] = MapHeight,
        // P0
        [nameof(IWindow.WindowState)] = MapWindowState,
        [nameof(IWindow.TopMost)] = MapTopMost,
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
        // 有意不注册 IWindow.IsInputTransparent：移动端没有"多窗口叠放、穿透到下层窗口"的语义，
        // 该属性在此平台静默无效果（缺键 → 不抛异常）。详见 IWindow.IsInputTransparent 的注释。
        // 移动端也没有"独立窗口轮廓形状"的概念（应用整屏即窗口），
        // 圆角由控件级 IBorder.CornerRadius 表达；窗口形状能力（SetWindowRgn / Region 一类）
        // 跨平台支持度极差且代价高，已从框架移除。
    };

    public static ICommandMapper<IWindow, IWindowHandler> WindowCommandMapper = new CommandMapper<IWindow, IWindowHandler>(ViewHandler.ViewCommandMapper)
    {
        [TrayCommands.RefreshMenu] = MapRefreshNativeMenu,
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        // 屏幕：只剩这一条跟窗口有关 —— 枚举 / 点查询 / 变化通知都是操作系统级能力，
        // 挂在 MxuiApplication.SharedApplication.Displays 上（由 DisplayProvider 注册），
        // 不经这条通道。落地细节见 Displays.cs。
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = MapWindowEnvironment,
        [nameof(IWindow.Activate)] = MapActivate,
        [nameof(IWindow.Close)] = MapClose,
        [nameof(IWindow.Show)] = MapShow,
        [nameof(IWindow.Hide)] = MapHide,
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [nameof(IWindow.IsTitleBarCustomSupported)] = MapIsTitleBarCustomSupported,
        [nameof(IWindow.IsBackdropSupported)] = MapIsBackdropSupported,
        [nameof(IWindow.IsShapeSupported)] = MapIsShapeSupported,
    };

    protected override PlatformView<UIWindow> CreatePlatformElement()
    {
        var scene = ApplicationLifeCycle.GetWindowScene();
        UIWindow window;
        if (scene is not null)
            window = new UIWindow(scene);
        else
        {
            // 回退：传统 AppDelegate 生命周期无 Scene 时使用 CGRect 构造
            // iOS 26 弃用，低于 26 的版本仍需此路径
#pragma warning disable IDE0028 // Simplify collection initialization
#pragma warning disable CA1422 // Validate platform compatibility
            window = new UIWindow(UIScreen.MainScreen.Bounds);
#pragma warning restore CA1422 // Validate platform compatibility
#pragma warning restore IDE0028 // Simplify collection initialization

        }
        return new PlatformView<UIWindow>(window, window.Handle.Handle, window.Dispose);
    }

    IMxuiApplication? _themeApplication;

    protected override void ConnectHandler(IWindow virtualView, PlatformView<UIWindow> platformView)
    {
        if (MxuiApplication.IsInitialized)
        {
            _themeApplication = MxuiApplication.SharedApplication;
            _themeApplication.RequestedThemeVariantChanged += OnWindowThemeChanged;
            _themeApplication.SystemTheme.Changed += OnWindowThemeChanged;
        }
        ApplyWindowFill();
    }

    void OnWindowThemeChanged(object? sender, EventArgs args)
    {
        if (_themeApplication is not { } app) return;
        void Refresh()
        {
            if (_themeApplication == app) ApplyWindowFill();
        }
        if (app.Dispatcher.IsInvokeRequired) app.Dispatcher.Invoke(Refresh);
        else Refresh();
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<UIWindow> platformView)
    {
        if (_themeApplication is { } app)
        {
            _themeApplication = null;
            app.RequestedThemeVariantChanged -= OnWindowThemeChanged;
            app.SystemTheme.Changed -= OnWindowThemeChanged;
        }
        var observation = _environmentObservation; _environmentObservation = null;
        try { observation?.Dispose(); } catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
        if (platformView.View?.RootViewController?.View is { } root)
            foreach (var host in root.Subviews.OfType<SafeAreaContentHost>())
            { host.ApplyApplicationTheme(null); host.BoundsResolved = null; host.KeyEvent = null; foreach (var chrome in host.Subviews.OfType<ClientTitleBarHost>()) chrome.Detach(); }
        _emptyClientContent?.Dispose(); _emptyClientContent = null;
        // 填充视图由 Handler 创建、挂在窗口上，窗口被回收前要摘掉，否则留下悬挂引用。
        RemoveFillView();
        _background = null;

        // 拖放（接收侧）：连 interaction 一起摘，委托的窗口 / 根引用随它释放。
        if (_dropInteraction is { } interaction)
        {
            platformView?.View?.RemoveInteraction(interaction);
            _dropInteraction = null;
        }
        _dropDelegate?.InvalidatePending(); _dropDelegate = null;
    }

    // ————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————

    /// <summary>已挂的拖放委托与 interaction（跟随宿主是否注册了 <see cref="IDragDropProvider"/>）。</summary>
    MxuiDropDelegate? _dropDelegate;
    UIDropInteraction? _dropInteraction;

    /// <summary>
    /// 在窗口上挂 <c>UIDropInteraction</c>（幂等：interaction 一个窗口一份）。
    ///
    /// <para>
    /// interaction 挂在 <b>UIWindow</b> 上（拖放事件自然到达窗口级），坐标取
    /// <c>session.LocationInView(内容根)</c> —— 内容根本地即根视图本地，与表面路由同口径。
    /// 内容根被换掉 / handler 复用时本方法重跑，委托里的引用经 <see cref="MxuiDropDelegate.Reset"/>
    /// 幂等覆盖。
    /// </para>
    /// </summary>
    void AttachDropTarget(UIWindow window, UView root, IWindow virtualView)
    {
        if (_dropInteraction is null)
        {
            _dropDelegate = new MxuiDropDelegate(virtualView, root);
            _dropInteraction = new UIDropInteraction(_dropDelegate);
            window.AddInteraction(_dropInteraction);
            return;
        }
        // 已挂过：只刷新委托里的窗口 / 根引用（内容被换掉 / handler 复用）。
        _dropDelegate?.Reset(virtualView, root);
    }

    // —— 基础属性映射 ——
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (w.RootViewController is { } vc) vc.Title = v.Title ?? string.Empty;
        if (h is not null) MapClientTitleBar(h, v);
    }

    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || h is null) return;
        var w = h.PlatformView?.View;
        if (w is null) return;
        MapClientTitleBar(h, v);
        if (v.Content?.Handler?.PlatformView?.View is not UView view) return;

        // OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件）：宿主注册了 UseDragDrop 才接线 ——
        // 未注册完全不碰 UIKit 拖放 API（应用内拖拽是纯 Core 合成，不经过这里）。
        if (h is WindowHandler wh &&
            MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)
        {
            wh.AttachDropTarget(w, view, v);
        }
    }

    /// <summary>
    /// 把内容视图挂到窗口的内容区上。
    ///
    /// 注意这里挂的**不是** vc.View，而是 vc.View 里那个钉在安全区上的
    /// <see cref="SafeAreaContentHost"/> —— 详见该类型的注释：iOS 窗口是整屏的，
    /// 直接挂到 vc.View 会让内容坐标原点等于屏幕左上角，(0,0) 就落到状态栏 /
    /// Dynamic Island 底下了（看得见、点不到）。
    ///
    /// 同时供 <c>ApplicationLifeCycle.StartApplication</c> 在 RootViewController
    /// 缺失时兜底调用，保证两条路径挂载方式一致。
    /// </summary>
    /// <param name="window">原生窗口。</param>
    /// <param name="content">要挂载的内容视图。</param>
    /// <param name="virtualWindow">
    /// 对应的虚拟窗口。非 null 时会把宿主的实际尺寸回写为窗口客户区尺寸
    /// （<see cref="IWindow.ClientWidth"/> / <see cref="IWindow.ClientHeight"/>）。
    /// </param>
    internal static void AttachContent(UIWindow window, UView content, IWindow? virtualWindow = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(content);

        var vc = window.RootViewController;
        if (vc is null)
        {
            vc = new MxuiRootViewController();
            window.RootViewController = vc;
        }

        var host = SafeAreaContentHost.GetOrCreate(vc.View!);
        host.ApplyApplicationTheme(AppleApplicationAppearance.RequestedDark);

        // 回写客户区尺寸。宿主的 frame 由约束在布局阶段解出，这是唯一能同时覆盖
        // 首帧、旋转、来电横幅与机型差异的时机；挂载时读一次会拿到 0。
        // （首帧与机型差异已实测：iPhone 17 → 402×778，iPad Pro 13" → 1032×1324；
        //   旋转 / 来电横幅走同一条约束重解析路径，未单独实测。）
        // 重复赋同值不会产生额外通知（BindableProperty 内部已做等值短路）。
        //
        // 这里刻意**不**调 OnSizeChanged：iOS 的窗口恒定整屏，尺寸从未变化，
        // 变化的是安全区（= 客户区）。WinForms 也是同样的拆分 ——
        // Form_SizeChanged 才发 OnSizeChanged，Form_ClientSizeChanged 只回写这两个值。
        // 需要感知客户区变化的订阅 ClientWidth/ClientHeight 的 PropertyChanged 即可。
        if (virtualWindow is not null)
        {
            host.BoundsResolved = bounds =>
            {
                foreach (var chrome in host.Subviews.OfType<ClientTitleBarHost>())
                { chrome.Frame = host.Bounds; chrome.SetNeedsLayout(); chrome.LayoutIfNeeded(); }
            };

            // 键盘（B 通道）：内容宿主收到原生 UIPress 后原样报给虚拟视图，
            // Core 再路由（焦点视图 → 冒泡 → 窗口级）。宿主自己不做任何判断，
            // 与 BoundsResolved 是同一种"只上报"的形态。
            //
            // 每次 AttachContent 都重赋一次（幂等覆盖，不叠加）：内容被换掉时会走同一条路，
            // 留着旧闭包会把按键报给上一个已废弃的虚拟窗口。
            host.KeyEvent = (args, isDown) =>
            {
                if (isDown) virtualWindow.OnKeyDown(args);
                else virtualWindow.OnKeyUp(args);
            };
        }
        else
        {
            // 没有虚拟窗口就没有上报对象（ApplicationLifeCycle 的兜底挂载路径）——
            // 显式清掉，免得上一次挂载的闭包还留着。
            host.BoundsResolved = null;
            host.KeyEvent = null;
        }

        if (virtualWindow is not null)
        {
            var chrome = host.Subviews.OfType<ClientTitleBarHost>().FirstOrDefault();
            if (chrome is null)
            {
                foreach (var child in host.Subviews) child.RemoveFromSuperview();
                chrome = new ClientTitleBarHost(virtualWindow) { Frame = host.Bounds };
                host.AddSubview(chrome);
            }
            chrome.Attach(content, virtualWindow);
            return;
        }
        // 先快照再移除，避免遍历时修改 Subviews 集合。
        var existing = host.Subviews;
        foreach (var sub in existing)
        {
            if (!ReferenceEquals(sub, content)) sub.RemoveFromSuperview();
        }

        if (!ReferenceEquals(content.Superview, host))
            host.AddSubview(content);
    }

    static void MapX(IWindowHandler h, IWindow v) { }
    static void MapY(IWindowHandler h, IWindow v) { }
    static void MapWidth(IWindowHandler h, IWindow v) { }
    static void MapHeight(IWindowHandler h, IWindow v) { }

    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;

        // 2026-09-15 修：原来取的是 UIScreen.MainScreen.Scale —— 那是**主屏**。
        // 改为取窗口自身的 trait（UIWindow.TraitCollection.DisplayScale），它表达的正是
        // "这块视图所在屏的缩放"，投屏 / iPad 接外接显示器 / 分屏下才是对的。
        // 与 iOS.Render 的取法一致（见 Core/Render/README.md 的 iOS 一节，那边同样用
        // TraitCollection.DisplayScale 而非 MainScreen）。
        //
        // 注意本方法**必须**写出一个结果：Window.GetDisplayDensity() 直接读 request.Result，
        // 未写入会抛 InvalidOperationException。所以两条兜底路径都不能 return。
        var w = h?.PlatformView?.View;
        nfloat scale = 0;
        if (w is not null) scale = w.TraitCollection.DisplayScale;
        if (scale <= 0) scale = UIScreen.MainScreen.Scale;
        r.TrySetResult((float)scale);
    }

    /// <summary>
    /// 本窗口所在的那块屏。用 <c>UIWindow.WindowScene.Screen</c> ——
    /// 与 <see cref="MapGetDisplayDensity"/> 那条"取窗口自己所在屏、不取 MainScreen"
    /// 的修正同源。窗口尚未挂上 Scene 时由 <c>Displays.Current</c> 退到
    /// <c>UIScreen.MainScreen</c>（iOS 上主屏恒存在，理由见那个方法的注释）。
    ///
    /// <para>
    /// 与 <c>GetDisplayDensity</c> 不同，这条<b>允许"没有"</b>（<c>TrySetResult</c>）：
    /// 报不出屏是正常状态，不是缺陷。
    /// </para>
    /// </summary>
    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        r.TrySetResult(Displays.Current(h?.PlatformView?.View));
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v) { }
    static void MapTopMost(IWindowHandler h, IWindow v) { }
    static void MapShowInTaskbar(IWindowHandler h, IWindow v) { }
    // iOS 没有"窗口图标"这个语义：应用图标由 Info.plist / Asset Catalog 决定，
    // 不是窗口级属性。保持空实现 —— 不是漏实现，与 GTK4 的 MapTopMost 同一种记录方式。
    static void MapIcon(IWindowHandler h, IWindow v) { }
    // 窗口的最小 / 最大尺寸在 iOS 上**不存在对应语义**：UIWindow 恒为屏幕尺寸、
    // 由系统管理，应用既改不了它也没有"最小尺寸"这个概念（竖屏/横屏/分屏由系统决定）。
    // 所以这四个键是**如实声明的空实现**，不是漏实现 —— 别数 `nameof` 的命中次数判能力。
    // 需要"内容不要被压扁"请用 Core 侧的 IView.MinWidth / MinHeight（纯 Core 布局，八平台一致）。
    static void MapMinSize(IWindowHandler h, IWindow v) { }
    static void MapMaxSize(IWindowHandler h, IWindow v) { }

    // —— P1 外观 / 尺寸 / 启动位置 ——
    static void MapResizeMode(IWindowHandler h, IWindow v) { }
    static void MapWindowStyle(IWindowHandler h, IWindow v) { }

    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        nfloat op = (nfloat)v.Opacity;
        if (op < 0) op = 0;
        if (op > 1) op = 1;
        if (Math.Abs((double)(w.Alpha - op)) > 1e-6) w.Alpha = op;
    }

    static void MapStartPosition(IWindowHandler h, IWindow v) { }

    // —— P2 Core：控制按钮 ——
    static void MapControlBox(IWindowHandler h, IWindow v) { }
    static void MapMaximizeBox(IWindowHandler h, IWindow v) { }
    static void MapMinimizeBox(IWindowHandler h, IWindow v) { }

    // —— 命令映射 ——
    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        w.MakeKeyAndVisible();
    }

    static void MapClose(IWindowHandler h, IWindow v, object? _)
    {
        // iOS 没有真正的"关闭窗口"：UIWindow 不会被系统回收，只能自己隐藏 + 释放内容，
        // 与 MapHide 一样设 Hidden，但额外摘掉 RootViewController 释放内容树，
        // 因为 Close 语义上比 Hide 更进一步（不会再被 Show() 唤回）。
        var w = h?.PlatformView?.View;
        if (w is not null)
        {
            w.Hidden = true;
            w.RootViewController = null;
        }
        v?.OnClosed(EventArgs.Empty);
    }

    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        w.Hidden = false;
        w.MakeKeyAndVisible();
        v?.OnShown(EventArgs.Empty);
    }

    static void MapHide(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        w.Hidden = true;
        v?.OnHidden(EventArgs.Empty);
    }

    // —— 窗口表面：Background（填充语义）与 Backdrop（合成语义）的唯一出口 ——
    //
    // 背景已收敛到 IView.Background，由框架侧 ViewMapper 统一分发，这里实现能力接口即可。
    // Backdrop 仍是窗口专属的"材质"意图，单独保留映射。
    //
    // 本平台支持哪些形态：
    //   SolidColorBrush      → UIWindow.BackgroundColor
    //   LinearGradientBrush  → 窗口最底层插一个 BackgroundFillView（内含 CAGradientLayer）
    //   RadialGradientBrush  → 同一个 BackgroundFillView，图层切成 Radial 模式
    //   ImageBrush           → 同一个 BackgroundFillView，子层换成带 Contents 的普通 CALayer
    //   其余                 → 降级为不干预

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
    /// 可绘制的填充优先。没有可绘制的填充时，显式透明请求保留透明，
    /// 其余窗口以应用实际主题解析系统背景色。
    /// </para>
    /// </summary>
    void ApplyWindowFill()
    {
        if (PlatformView?.View is not { } w) return;

        // Keep the system trait observer outside the overridden content subtree.
        if (w.RootViewController?.ViewIfLoaded is { } root)
            foreach (var host in root.Subviews.OfType<SafeAreaContentHost>())
                host.ApplyApplicationTheme(AppleApplicationAppearance.RequestedDark);
        UpdateStatusBarStyle(w);
        if (_background is LinearGradientBrush gradient)
        {
            var fill = _fillView ?? CreateFillView(w);
            fill.Apply(gradient);

            // 底色清成 Clear（而不是留着系统默认）—— 与 CSS 平台的
            // background-color: transparent 同义：让带 alpha 的色标与下层合成，
            // 而不是跟自己的默认底色叠在一起。
            w.BackgroundColor = UIColor.Clear;
            return;
        }

        if (_background is RadialGradientBrush radial)
        {
            // 与线性那条路完全对称 —— 复用同一个填充视图，只换图层模式。
            var fill = _fillView ?? CreateFillView(w);
            fill.Apply(radial);

            w.BackgroundColor = UIColor.Clear;
            return;
        }

        if (_background is ImageBrush image)
        {
            // 与两条渐变路完全对称 —— 复用同一个填充视图，只换内部子层的形态
            // （BackgroundFillView.EnsureFillLayer 按形态决定是 CAGradientLayer 还是普通 CALayer）。
            var fill = _fillView ?? CreateFillView(w);
            fill.Apply(image);

            // 底色同样清成 Clear，理由与渐变一致：贴图可能带 alpha（要跟下层混色），
            // 也可能因为 Uniform 而留白（留白处该露出窗口下层，而不是跟系统默认底色叠）。
            w.BackgroundColor = UIColor.Clear;
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：撤下填充视图，交回原生属性。
        RemoveFillView();

        var solid = _background.TryGetSolid(out var color);
        if (!solid && VirtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            // "我明确要透明"，与"我不管"（null）是两回事。
            w.BackgroundColor = UIColor.Clear;
            return;
        }

        if (solid)
        {
            w.BackgroundColor = UIColor.FromRGBA(color.R, color.G, color.B, color.A);
            return;
        }

        // Resolve only this colour. Overriding the window traits would change the system theme observer.
        using var traits = UITraitCollection.FromUserInterfaceStyle(IsLightWindowTheme ? UIUserInterfaceStyle.Light : UIUserInterfaceStyle.Dark);
        w.BackgroundColor = UIColor.SystemBackground.GetResolvedColor(traits);
    }

    /// <summary>
    /// 建背景填充视图并插到窗口最底层。
    ///
    /// <para>
    /// 索引 0 = 最底层。UIKit 会把根视图控制器的视图作为 <c>UIWindow</c> 的子视图加进来，
    /// 插在索引 0 就意味着"在内容之下、在窗口自身之上" —— 正是"背景"该在的位置。
    /// </para>
    /// </summary>
    BackgroundFillView CreateFillView(UIWindow window)
    {
        var view = new BackgroundFillView { Frame = window.Bounds };
        window.InsertSubview(view, 0);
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

    // —— 窗口形状（异形窗口 ①：圆角）——

    // 移动端没有"窗口异形"语义：UIWindow 永远全屏铺满，裁掉窗口圆角露出的
    // 不是桌面而是黑屏。圆角属于视图层（IBorder.CornerRadius），不是窗口属性 ——
    // 与 IsInputTransparent 不注册本键的决策同一理由（无多窗口叠放语义），
    // 这里显式返回 false 而不是缺键抛异常，给能力协商一个明确答案。
    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(false);
    }
}
