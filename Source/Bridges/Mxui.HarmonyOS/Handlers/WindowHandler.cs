using MicroSugar.Mxui.Media;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.HarmonyOSWindow>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IWindow"/> handler bound to a windowId-keyed <see cref="HarmonyOSWindow"/>.
/// Window content is clipped by the OS window boundary, so <see cref="IClipBoundsSetter"/> is an intentional no-op.
/// </summary>
public partial class WindowHandler : ViewHandler<IWindow, PlatformView<HarmonyOSWindow>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter
{
    private OhosArkUINode? _contentRoot;
    private EventHandler? _metricsChanged;
    private EventHandler? _keyboardInsetChanged;
    private Action? _foldChanged;
    private Action? _windowClosed;
    private Color? _backgroundColor;
    private nint _attachedNodeContentHandle;
    private nint _attachedRootHandle;

    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }

    public OhosArkUINode? ContentRoot => _contentRoot;

    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // Window contents are clipped by the OS window surface itself in both directions.
    }

    public void SetBackground(Brush? brush)
    {
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        if (Nullable.Equals(_backgroundColor, color)) return;
        _backgroundColor = color;
        _contentRoot?.SetBackgroundColor(color);
        if (PlatformView?.View is { SystemBarColor: null } window && color is { } bg)
            PushSystemBarsToHost(window, bg, window.AutoSafeAreaPadding);
    }

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper =
        new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IWindow.Title)] = MapTitle,
            [nameof(IWindow.Content)] = MapContent,
            [nameof(IWindow.Opacity)] = MapOpacity,
            [nameof(IWindow.Width)] = MapSize,
            [nameof(IWindow.Height)] = MapSize,
            [nameof(IWindowSystemBars.SystemBarColor)] = MapSystemBars,
            [nameof(IWindowSystemBars.AutoSafeAreaPadding)] = MapSystemBars,
        };

    public static ICommandMapper<IWindow, IWindowHandler> WindowCommandMapper =
        new CommandMapper<IWindow, IWindowHandler>(ViewHandler.ViewCommandMapper)
        {
            [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
            [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
            [WindowEnvironmentRequest.Command] = MapWindowEnvironment,
            [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
            [nameof(IWindow.IsTitleBarCustomSupported)] = MapIsTitleBarCustomSupported,
            [nameof(IWindow.IsBackdropSupported)] = MapIsBackdropSupported,
            [nameof(IWindow.IsShapeSupported)] = MapIsShapeSupported,
            [WindowInputBlockRequest.Command] = MapInputBlock,
            [nameof(IWindow.Activate)] = MapActivate,
            [nameof(IWindow.Show)] = MapShow,
            [nameof(IWindow.Hide)] = MapHide,
            [nameof(IWindow.Close)] = MapClose,
        };

    protected override PlatformView<HarmonyOSWindow> CreatePlatformElement()
    {
        var window = HarmonyOSContext.Windows.Primary;
        if (window is { IsClaimed: true } && MxuiApplication.SharedApplication?.Windows.IsMultiWindowSupported == true)
            return new WindowPlatformView(CreateSecondary());
        if (window is null)
        {
            window = new HarmonyOSWindow(windowId: 1);
            HarmonyOSContext.Windows.Register(window, makePrimary: true);
        }
        window.IsClaimed = true;
        return new WindowPlatformView(window);
    }

    private sealed class WindowPlatformView(HarmonyOSWindow window)
        : PlatformView<HarmonyOSWindow>(window, 0, static () => { })
    {
        public override nint Handle => View?.NodeContentHandle ?? 0;
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<HarmonyOSWindow> platformView)
    {
        var window = platformView.View;
        if (window is null) return;

        _metricsChanged = (_, _) =>
        {
            LayoutRoot(virtualView, window);
            virtualView.InvalidateWindowEnvironment();
        };
        window.MetricsChanged += _metricsChanged;
        window.FocusChanged += OnFocusChanged;
        window.VisibilityChanged += OnVisibilityChanged;
        if (MxuiApplication.SharedApplication?.DragDrop.IsSupported == true)
            window.DropTarget = virtualView;
        window.StageDetaching += DetachRoot;
        window.RouteBack = RouteBack;
        window.CloseDialog = CloseDialog;
        window.ApproveClose = ApproveClose;

        // Match iOS/Wasm: keyboard-only inset updates report occlusion without forcing full-tree relayout.
        _keyboardInsetChanged = (_, _) => virtualView.InvalidateWindowEnvironment();
        window.KeyboardInsetChanged += _keyboardInsetChanged;
        _foldChanged = virtualView.InvalidateWindowEnvironment;
        window.FoldChanged += _foldChanged;

        _windowClosed = () => virtualView.OnClosed(EventArgs.Empty);
        window.Closed += _windowClosed;
    }

    /// <summary>
    /// Runs Core Measure/Arrange for the window's logical client bounds and ensures the
    /// root ArkUI node is attached to <see cref="HarmonyOSWindow.NodeContentHandle"/>.
    /// </summary>
    public void LayoutAndAttach()
    {
        if (VirtualView is { } virtualView && PlatformView?.View is { } window)
            LayoutRoot(virtualView, window);
    }

    private void LayoutRoot(IWindow virtualView, HarmonyOSWindow window)
    {
        double w = window.ClientWidth;
        double h = window.ClientHeight;
        if (w > 0 && h > 0)
        {
            virtualView.ClientWidth = w;
            virtualView.ClientHeight = h;
            virtualView.Measure(w, h);
            virtualView.Arrange(new Rect(0, 0, w, h));
        }

        if (_contentRoot is not null)
        {
            _contentRoot.WindowId = window.WindowId;
            MxuiPlatformCommands.ApplyFrame(_contentRoot, new Rect(0, 0, Math.Max(0, w), Math.Max(0, h)));
            if (window.NodeContentHandle != 0 && _contentRoot.NativeHandle != 0 &&
                (_attachedNodeContentHandle != window.NodeContentHandle || _attachedRootHandle != _contentRoot.NativeHandle))
            {
                if (NativeOhosArkUINodeBackend.AttachToNodeContent(window.NodeContentHandle, _contentRoot.NativeHandle))
                {
                    _attachedNodeContentHandle = window.NodeContentHandle;
                    _attachedRootHandle = _contentRoot.NativeHandle;
                }
            }
        }
    }

    private void OnFocusChanged(object? sender, EventArgs args)
    {
        if (sender is not HarmonyOSWindow window || VirtualView is not { } view) return;
        // A blocked window never becomes the active one, so it has nothing to deactivate either.
        if (window.IsFocused && window.BlockedBy is not null)
        {
            _focusRedirected = true;
            window.RedirectInput();
        }
        else if (window.IsFocused) view.OnActivated(args);
        else if (_focusRedirected) _focusRedirected = false;
        else view.OnDeactivated(args);
    }

    private bool _focusRedirected;

    private static void MapInputBlock(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is not WindowInputBlockRequest request || handler.PlatformView?.View is not { } window) return;
        window.SetInputBlock(request.BlockedBy);
        if (window.BlockedBy is not null || handler is not WindowHandler { _focusRedirected: true } owner) return;
        // The dialog went away while this window already had the system focus.
        owner._focusRedirected = false;
        if (window.IsFocused) virtualView.OnActivated(EventArgs.Empty);
    }

    private void OnVisibilityChanged(object? sender, EventArgs args)
    {
        if (sender is not HarmonyOSWindow window || VirtualView is not { } view) return;
        // A dialog stays open while the whole application is in the background. Hidden would end it.
        if (window is { IsSecondary: true, IsHidden: false } && view.IsVisible && IsBlocking(view)) return;
        if (window is { IsSecondary: true, IsVisible: true }) InitializeSecondary(view);
        if (window.IsVisible) view.OnShown(args);
        else view.OnHidden(args);
    }

    private static bool IsBlocking(IWindow dialog)
        => HarmonyOSContext.Windows.All.Any(window => ReferenceEquals(window.BlockedBy, dialog));

    private bool RouteBack()
    {
        if (VirtualView is not { } view) return false;
        var down = new KeyEventArgs(Input.Key.Escape);
        try { view.OnKeyDown(down); }
        finally { view.OnKeyUp(new KeyEventArgs(Input.Key.Escape)); }
        return down.Handled;
    }

    // Dialogs only: the system also turns Escape of a keyboard into Back, which must not close a tool window.
    private bool CloseDialog()
    {
        if (VirtualView is not { } view || !IsBlocking(view)) return false;
        view.Close();
        return true;
    }

    private void DetachRoot()
    {
        if (_attachedNodeContentHandle != 0 && _attachedRootHandle != 0)
            NativeOhosArkUINodeBackend.DetachFromNodeContent(_attachedNodeContentHandle, _attachedRootHandle);
        _attachedNodeContentHandle = _attachedRootHandle = 0;
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<HarmonyOSWindow> platformView)
    {
        if (platformView.View is { } window)
        {
            window.FocusChanged -= OnFocusChanged;
            window.VisibilityChanged -= OnVisibilityChanged;
            window.RouteDrag(2, 0, 0, null, null);
            window.DropTarget = null;
            window.ContentRoot = null;
            window.StageDetaching -= DetachRoot;
            if (window.RouteBack == RouteBack) window.RouteBack = null;
            if (window.CloseDialog == CloseDialog) window.CloseDialog = null;
            if (window.ApproveClose == ApproveClose) window.ApproveClose = null;
            window.IsClaimed = false;
            if (_metricsChanged is not null)
                window.MetricsChanged -= _metricsChanged;
            if (_keyboardInsetChanged is not null)
                window.KeyboardInsetChanged -= _keyboardInsetChanged;
            if (_foldChanged is not null)
                window.FoldChanged -= _foldChanged;
            if (_windowClosed is not null)
                window.Closed -= _windowClosed;
        }
        _metricsChanged = null;
        _keyboardInsetChanged = null;
        _foldChanged = null;
        _windowClosed = null;
        if (_contentRoot is not null)
        {
            DetachRoot();
            _contentRoot.IsRootContent = false;
            _contentRoot = null;
        }
        _attachedNodeContentHandle = 0;
        _attachedRootHandle = 0;
        _backgroundColor = null;
        _initialized = false;
        _focusRedirected = false;
        if (platformView.View is { IsSecondary: true } secondary && HarmonyOSContext.Windows.TryGet(secondary.WindowId, out _))
            CloseSecondary(secondary);
    }

    private static void MapTitle(IWindowHandler handler, IWindow virtualView)
    {
        // The main window takes its title from the ability label.
        if (handler.PlatformView?.View is { IsSecondary: true, WindowId: > 0 } window)
            Post("windowTitle", window, virtualView.Title ?? "");
    }

    private static void MapContent(IWindowHandler handler, IWindow virtualView)
    {
        if (handler is not WindowHandler ohosHandler || handler.PlatformView?.View is not { } window)
            return;

        if (ohosHandler._contentRoot is not null)
        {
            ohosHandler.DetachRoot();
            ohosHandler._contentRoot.IsRootContent = false;
            ohosHandler._contentRoot.WindowId = 0;
            ohosHandler._contentRoot = null;
            window.ContentRoot = null;
            ohosHandler._attachedNodeContentHandle = 0;
            ohosHandler._attachedRootHandle = 0;
        }

        if (virtualView.Content?.Handler?.PlatformView?.View is OhosArkUINode root)
        {
            root.IsRootContent = true;
            root.WindowId = window.WindowId;
            if (ohosHandler._backgroundColor is { } bg)
                root.SetBackgroundColor(bg);
            ohosHandler._contentRoot = window.ContentRoot = root;
            ohosHandler.LayoutRoot(virtualView, window);
        }
    }

    private static void MapOpacity(IWindowHandler handler, IWindow virtualView)
    {
        if (handler is WindowHandler ohosHandler)
            ohosHandler._contentRoot?.SetOpacity(virtualView.Opacity);
    }

    private static unsafe void MapSystemBars(IWindowHandler handler, IWindow virtualView)
    {
        if (handler.PlatformView?.View is not { } window) return;
        if (virtualView is not IWindowSystemBars bars) return;

        bool paddingChanged = window.SetSystemBars(bars.SystemBarColor, bars.AutoSafeAreaPadding);
        PushSystemBarsToHost(window, bars.SystemBarColor ?? (handler as WindowHandler)?._backgroundColor, bars.AutoSafeAreaPadding);

        if (paddingChanged && handler is WindowHandler ohosHandler && ohosHandler._contentRoot is not null)
            MxuiPlatformCommands.ApplyFrame(ohosHandler._contentRoot, new Rect(0, 0, window.ClientWidth, window.ClientHeight));
    }

    private static unsafe void PushSystemBarsToHost(HarmonyOSWindow window, Color? barColor, bool autoSafeAreaPadding)
    {
        if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.SetWindowSystemBars is null) return;
        uint argb = barColor is { } c
            ? ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B
            : 0u;
        bool isLightBar = barColor is { } bc && bc.A >= 128 &&
            (0.2126 * bc.R + 0.7152 * bc.G + 0.0722 * bc.B) / 255.0 > 0.5;
        int lightIcons = barColor.HasValue ? (isLightBar ? 0 : 1) : 1;
        HarmonyOSContext.HostApi.SetWindowSystemBars(
            window.WindowId,
            autoSafeAreaPadding ? 1 : 0,
            barColor.HasValue ? 1 : 0,
            argb,
            lightIcons);
    }

    private static void MapGetDisplayDensity(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is not DisplayDensityRequest request) return;
        double density = handler.PlatformView?.View?.Density ?? 1.0;
        request.TrySetResult((float)(density > 0 ? density : 1.0));
    }

    private static void MapGetCurrentDisplay(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is not CurrentDisplayRequest request) return;
        if (handler.PlatformView?.View is not { } window)
        {
            request.TrySetResult(null);
            return;
        }
        double density = window.Density > 0 ? window.Density : 1.0;
        var bounds = new Rect(0, 0, window.WidthPx / density, window.HeightPx / density);
        var workArea = new Rect(
            window.SafeAreaLeft,
            window.SafeAreaTop,
            Math.Max(0, bounds.Width - window.SafeAreaLeft - window.SafeAreaRight),
            Math.Max(0, bounds.Height - window.SafeAreaTop - window.SafeAreaBottom));
        request.TrySetResult(new Display($"ohos-window-{window.WindowId}", isPrimary: true, bounds, workArea, (float)density, name: "Default Display"));
    }

    private static void MapWindowEnvironment(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is not WindowEnvironmentRequest request || handler.PlatformView?.View is not { } window)
            return;

        double density = window.Density > 0 ? window.Density : 1.0;
        var windowBounds = new Rect(0, 0, window.WidthPx / density, window.HeightPx / density);
        var safeInsets = new Thickness(window.SafeAreaLeft, window.SafeAreaTop, window.SafeAreaRight, window.SafeAreaBottom);
        var contentBounds = new Rect(
            window.ContentInsetLeft,
            window.ContentInsetTop,
            window.ClientWidth,
            window.ClientHeight);
        double imeHeight = window.KeyboardInsetBottom;
        bool imeVisible = imeHeight > 0;
        Rect? imeOcclusion = imeVisible
            ? new Rect(0, Math.Max(0, windowBounds.Height - imeHeight), windowBounds.Width, imeHeight)
            : null;
        var visibleBounds = imeVisible
            ? new Rect(0, 0, windowBounds.Width, Math.Max(0, windowBounds.Height - imeHeight))
            : windowBounds;

        var snapshot = new WindowEnvironmentSnapshot(
            windowBounds: windowBounds,
            contentBounds: contentBounds,
            safeAreaInsets: safeInsets,
            visibleBounds: visibleBounds,
            inputPaneOcclusion: imeOcclusion,
            isInputPaneVisible: imeVisible);
        request.TrySetResult(window.LayoutFeatures is { } features ? snapshot.WithLayoutFeatures(features) : snapshot);
    }

    private static void MapWindowCapabilities(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is not WindowCapabilitiesRequest request) return;
        request.TrySetResult(new WindowPlatformCapabilities(
            "HarmonyOS",
            WindowFeatures.FullScreen,
            notes: "HarmonyOS 5.0 (API 12+) Stage window model. Further windows are system sub-windows and need UseMultiWindow()."));
    }

    private static void MapIsTitleBarCustomSupported(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is TitleBarSupportRequest request)
            request.TrySetResult(false);
    }

    private static void MapIsBackdropSupported(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is BackdropSupportRequest request)
            request.TrySetResult(false);
    }

    private static void MapIsShapeSupported(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (args is ShapeSupportRequest request)
            request.TrySetResult(false);
    }

    private static void MapActivate(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (handler.PlatformView?.View is { } window)
        {
            if (window.RedirectInput()) return;
            // The main window needs the system only when a sub-window can have the focus.
            bool system = window.WindowId > 0 && (window.IsSecondary || HarmonyOSContext.Windows.All.Any(static item => item is { IsSecondary: true, WindowId: > 0 }));
            if (system) Post("windowFocus", window);
            else if (!window.IsSecondary) window.SetFocused(true);
        }
    }

    private static void MapShow(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (handler is WindowHandler owner && handler.PlatformView?.View is { IsSecondary: true } window)
            owner.ShowSecondary(window, virtualView);
        else virtualView.OnShown(EventArgs.Empty);
    }

    private static void MapHide(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (handler.PlatformView?.View is { IsSecondary: true } window)
        {
            if (!window.IsRequested || window.IsHidden) return;
            window.IsHidden = true;
            if (window.WindowId > 0) Post("windowHide", window);
            if (window.IsVisible) window.SetVisible(false);
            else virtualView.OnHidden(EventArgs.Empty);
        }
        else virtualView.OnHidden(EventArgs.Empty);
    }

    private static void MapClose(IWindowHandler handler, IWindow virtualView, object? args)
    {
        if (handler is WindowHandler owner && handler.PlatformView?.View is { IsSecondary: true } secondary)
        {
            if (owner.ApproveClose()) owner.CloseSecondary(secondary);
        }
        else if (handler.PlatformView?.View is { } window)
        {
            if (handler is not WindowHandler main || main.ApproveClose())
            {
                if (window.WindowId > 0) Post("windowClose", window);
                HarmonyOSContext.Windows.Unregister(window.WindowId);
            }
        }
        else
            virtualView.OnClosed(EventArgs.Empty);
    }
}
