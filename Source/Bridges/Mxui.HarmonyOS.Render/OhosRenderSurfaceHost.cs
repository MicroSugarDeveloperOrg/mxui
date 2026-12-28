using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>
/// HarmonyOS 5.0 XComponent surface host driven by OH_NativeVSync.
/// When an ArkUI backend is attached, creates a real <c>ARKUI_NODE_XCOMPONENT</c>
/// surface node inside a Stack that also carries native overlays, registers
/// <c>OH_NativeXComponent_Callback</c>, and exposes the Stack as <see cref="PlatformView{T}"/>
/// so ArkUI panels and windows mount it directly.
/// Enforces two strict lifecycle invariants:
///   1. StateChanged(unavailable) fires BEFORE releasing the OHNativeWindow reference
///      so GPU/renderer consumers always retire their swapchains/contexts first.
///   2. SetFrame throws InvalidOperationException while inside a native Frame callback
///      (matching the locked Core frame-deferral contract across all 8 platforms).
/// </summary>
public sealed unsafe partial class OhosRenderSurfaceHost :
    IRenderSurfaceHost,
    IRenderSurface,
    IRenderSurfaceFrameClockFeature,
    IRenderSurfaceCursorFeature,
    IRenderSurfaceExposeHost,
    IRenderSurfacePopupAlphaFeature
{
    public void EnablePopupAlpha()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _node?.SetBackgroundColor(Media.Color.FromArgb(0, 0, 0, 0));
        _root?.SetBackgroundColor(Media.Color.FromArgb(0, 0, 0, 0));
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeXComponentCallback
    {
        public delegate* unmanaged[Cdecl]<nint, nint, void> OnSurfaceCreated;
        public delegate* unmanaged[Cdecl]<nint, nint, void> OnSurfaceChanged;
        public delegate* unmanaged[Cdecl]<nint, nint, void> OnSurfaceDestroyed;
        public delegate* unmanaged[Cdecl]<nint, nint, void> DispatchTouchEvent;
    }

    private static int _nextXComponentId;
    private static int _nextVsyncId;
    private static long _nextVsyncToken;
    private static readonly ConcurrentDictionary<nint, OhosRenderSurfaceHost> ActiveXComponents = new();
    private static readonly ConcurrentDictionary<long, (OhosRenderSurfaceHost Host, Action Tick)> PendingVsyncTicks = new();
    private static NativeXComponentCallback _nativeCallbacks = new()
    {
        OnSurfaceCreated = &OnNativeSurfaceCreated,
        OnSurfaceChanged = &OnNativeSurfaceChanged,
        OnSurfaceDestroyed = &OnNativeSurfaceDestroyed,
        DispatchTouchEvent = &OnNativeDispatchTouch,
    };

    private readonly RenderSurfaceResourceState _surfaceState = new();
    private readonly OhosSurfaceInput _input = new();
    private OhosAccessibilityProvider? _accessibility;
    private readonly OhosInputMethodClient _ime;
    private readonly Action<Action> _scheduleFrame;
    private readonly Action _cancelScheduledFrame;
    private readonly Func<nint, IDisposable> _retainWindow;
    private readonly bool _hasCustomScheduler;
    private readonly nint _nativeVSync;
    private long _activeVsyncToken;
    private readonly MxuiDispatcher _dispatcher = new();
    private readonly OhosArkUINode? _node;
    private readonly OhosArkUINode? _root;
    private readonly OhosNativeOverlay? _overlay;
    private SharedSurfaceCompositionFeature? _composition;
    private readonly nint _nativeXComponent;
    private HarmonyOSWindow? _observedWindow;
    private EventHandler? _windowMetricsChanged;
    private IDisposable? _windowRef;
    private Rect _frameRect;
    private int _widthPx;
    private int _heightPx;
    private double _density = 1.0;
    private bool _available;
    private bool _visible = true;
    private bool _drawing;
    private OhosSoftwareSurface? _software;

    internal OhosRenderSurfaceHost EnableSoftware(IOhosWindowBuffer target, bool independentComposition = false)
    {
        _independentEnabled = independentComposition;
        _software = new OhosSoftwareSurface(this, target);
        return this;
    }

    internal OhosPreShowText PreShowText { get; init; } = OhosPreShowText.Shared;

    internal bool CanDraw => _drawing && IsAvailable && IsVisible && _widthPx > 0 && _heightPx > 0;
    private bool _disposed;
    private readonly Action<Action>? _postIme;
    private bool _imePending, _imePosted, _imeRequiresEditor;
    private bool _framePending;
    private long _frameGeneration;

    public OhosRenderSurfaceHost(nint platformElementHandle = 0)
        : this(
            platformElementHandle,
            retainWindow: handle => new OhosNativeWindowRef(handle),
            scheduleFrame: null,
            cancelScheduledFrame: null,
            createArkUINode: platformElementHandle == 0 && HarmonyOSArkUI.Backend is not null)
    {
    }

    internal OhosRenderSurfaceHost(
        nint platformElementHandle,
        Func<nint, IDisposable> retainWindow,
        Action<Action>? scheduleFrame,
        Action? cancelScheduledFrame,
        bool createArkUINode = false,
        IOhosInputMethodOps? imeOps = null,
        Action<Action>? postIme = null)
    {
        _retainWindow = retainWindow ?? throw new ArgumentNullException(nameof(retainWindow));
        _hasCustomScheduler = scheduleFrame is not null;
        _postIme = postIme;
        _ime = new OhosInputMethodClient(
            _input,
            getDensity: () => _density,
            ops: imeOps,
            dispatch: action =>
            {
                if (_disposed) return;
                try { _dispatcher.Invoke(action); }
                catch (Exception error) { HarmonyOSErrors.Report(error); }
            });
        _ime.SurfaceFrame = () => _frameRect;
        _ime.HostWindowId = () => HostWindow?.WindowId ?? 1;
        _ime.DeferEditorSwitch = TryDeferIme;
        _input.AttachImeHooks(
            notifyCursorUpdate: UpdateCaret,
            onTextInputBound: () =>
            {
                // Attach lazily without popping the soft keyboard on initial surface mount.
            },
            onTextInputUnbound: () =>
            {
                _imePending = false;
                _ime.Detach();
            },
            onFocusOrTapEditor: () =>
            {
                if (!_imePending && IsAvailable && IsVisible && _input.UseSystemSoftKeyboard && !_ime.IsKeyboardVisible)
                    _ime.ShowKeyboard();
            });
        _input.RequestKeyboard = RequestKeyboard;
        if (!_hasCustomScheduler && platformElementHandle == 0 && HarmonyOSArkUI.Backend is not null)
        {
            _nativeVSync = TryCreateNativeVSync();
        }
        _scheduleFrame = scheduleFrame ?? ScheduleFrameDefault;
        _cancelScheduledFrame = cancelScheduledFrame ?? CancelPendingVsyncToken;

        if (createArkUINode && HarmonyOSArkUI.Backend is not null)
        {
            var node = new OhosArkUINode(OhosArkUINodeType.XComponent);
            int id = Interlocked.Increment(ref _nextXComponentId);
            node.ConfigureXComponent($"mxui_xc_{id}", type: 0);
            // The system puts black behind it, which shows before the first frame and wherever the scene draws nothing.
            node.SetBackgroundColor(Media.Color.FromArgb(0, 0, 0, 0));
            _node = node;
            var root = _root = new OhosArkUINode(OhosArkUINodeType.Stack);
            root.AddChild(node);
            // The window can reapply the root frame for insets or density without going through SetFrame.
            root.FrameChanged += () => node.SetFrame(
                new Rect(0, 0, root.LastLogicalFrame.Width, root.LastLogicalFrame.Height), 0, 0, root.WidthPx, root.HeightPx);
            _overlay = new OhosNativeOverlay(root);
            node.NativeFocusChanged += _input.NativeFocusChanged;
            node.PenHoverMove = OnPenHover;
            node.SurfaceKey = OnSurfaceKey;
            node.SurfaceAxis = DispatchAxis;
            _input.UserInput = point => HarmonyOSPastePrompt.Touched(root, point ?? new Point(root.LastLogicalFrame.Width / 2, root.LastLogicalFrame.Height / 2));
            _input.SetNativeFocusable = node.SetSurfaceFocusable;
            _input.RequestNativeFocus = node.FocusSurface;
            _input.FindDragSource = () =>
            {
                if (!OhosDragSource.TryGet(root, out var source)) return null;
                source.RenderPreview ??= preview => OhosDragPreview.Render(preview, _density);
                return source;
            };
            PlatformView = new PlatformView<OhosArkUINode>(root, root.NativeHandle, Dispose);

            if (node.NativeHandle != 0)
            {
                try
                {
                    nint xc = Abi.OH_NativeXComponent_GetNativeXComponent(node.NativeHandle);
                    if (xc != 0)
                    {
                        _nativeXComponent = xc;
                        ActiveXComponents[xc] = this;
                        fixed (NativeXComponentCallback* cb = &_nativeCallbacks)
                        {
                            _ = Abi.OH_NativeXComponent_RegisterCallback(xc, (nint)cb);
                        }
                        RegisterInput(xc);
                        _input.AttachAccessibility = tree => _accessibility ??=
                            OhosAccessibilityProvider.Register(_sdk, xc, _dispatcher, tree, this);
                    }
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    // Offline/non-OHOS test hosts keep the logical node without native callback registration.
                }
            }
        }
        else
        {
            PlatformView = new PlatformView<object>(this, platformElementHandle, Dispose);
        }
    }

    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public OhosArkUINode? ArkUINode => _node;
    public RenderSurfaceInfo Info => _surfaceState.Info;
    public bool IsAvailable => !_disposed && _available && _windowRef is not null;
    public bool IsVisible => !_disposed && _visible;
    public nint NativeWindowHandle => _windowRef is OhosNativeWindowRef wr ? wr.Handle : _rawWindowHandle;
    private nint _rawWindowHandle;

    public string FrameClock => _hasCustomScheduler || _nativeVSync != 0 ? "OH_NativeVSync" : "AsyncFallback";
    public bool IsDisplaySynchronized => _hasCustomScheduler || _nativeVSync != 0;
    public bool IsUsingNativeVSync => _nativeVSync != 0;
    public Exception? SynchronizationError { get; private set; }

    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;

    public OhosSurfaceInput Input => _input;
    public OhosInputMethodClient InputMethod => _ime;

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (this is TFeature self) return self;
        if (_independentEnabled && IsIndependentFeature<TFeature>()) return GetIndependentFeature<TFeature>();
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature)) return _disposed ? null : _overlay as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
            return _software is null || _disposed ? null : (_composition ??= new(this, "HarmonyOS OH_Drawing / retained replay")) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) && !IsAvailable)
            return _disposed || _software is null ? null : PreShowText as TFeature;
        if (_software is TFeature software) return software;
        if (_software != null && typeof(TFeature) == typeof(GlassSnapshotFeature))
            return OhosSoftwareSurface.Snapshot as TFeature;
        return _input as TFeature;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeSurfaceCreated(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (component == 0 || window == 0 || !ActiveXComponents.TryGetValue(component, out var host) || host._disposed)
                return;

            ulong width = 0, height = 0;
            _ = Abi.OH_NativeXComponent_GetXComponentSize(component, window, (nint)(&width), (nint)(&height));
            double density = host.HostWindow?.Density is > 0 and var d ? d : 1.0;
            host.OnSurfaceCreated(window, (int)width, (int)height, density);
            host.RequestFrame();
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeSurfaceChanged(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (component == 0 || window == 0 || !ActiveXComponents.TryGetValue(component, out var host) || host._disposed)
                return;

            ulong width = 0, height = 0;
            _ = Abi.OH_NativeXComponent_GetXComponentSize(component, window, (nint)(&width), (nint)(&height));
            double density = host.HostWindow?.Density is > 0 and var d ? d : 1.0;
            if (host._software != null && host.NativeWindowHandle != window)
            {
                host.OnSurfaceCreated(window, (int)width, (int)height, density);
                host.RequestFrame();
            }
            else host.OnSurfaceChanged((int)width, (int)height, density);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeSurfaceDestroyed(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (component != 0 && ActiveXComponents.TryGetValue(component, out var host) && !host._disposed &&
                (host._software == null || window == 0 || window == host.NativeWindowHandle))
                host.OnSurfaceDestroyed();
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    /// <summary>Called when XComponent reports OnSurfaceCreated(OHNativeWindow*).</summary>
    public void OnSurfaceCreated(nint borrowedNativeWindow, int widthPx, int heightPx, double density)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (borrowedNativeWindow == 0)
            throw new ArgumentException("OHNativeWindow handle cannot be zero.", nameof(borrowedNativeWindow));

        ReleaseWindowInternal(notifyUnavailable: _available);
        _windowRef = _retainWindow(borrowedNativeWindow);
        _rawWindowHandle = borrowedNativeWindow;
        _widthPx = Math.Max(0, widthPx);
        _heightPx = Math.Max(0, heightPx);
        _density = density > 0 ? density : 1.0;
        _available = true;
        BindWindowMetricsListener();
        if (IsVisible && _input.CaretBounds is not null && _input.UseSystemSoftKeyboard)
            _ime.Attach(showKeyboard: !_input.SoftKeyboardHidden);
        UpdateSurfaceState(invalidate: true);
    }

    // The node is mounted before the system creates its surface.
    public HarmonyOSWindow? HostWindow => _root is null ? HarmonyOSContext.Windows.Primary : MxuiPlatformCommands.ResolveWindow(_root);

    private void BindWindowMetricsListener()
    {
        var win = HostWindow;
        if (ReferenceEquals(win, _observedWindow)) return;
        UnbindWindowMetricsListener();
        if (win is null) return;
        _observedWindow = win;
        _windowMetricsChanged = (_, _) =>
        {
            if (!_disposed && _observedWindow is { } w)
                _ime.NotifySystemKeyboardVisibility(w.AvoidAreaPx.KeyboardBottom > 0);
        };
        win.KeyboardInsetChanged += _windowMetricsChanged;
        win.KeyboardDismissing += _ime.DismissKeyboard;
        win.VisibilityChanged += WindowVisibilityChanged;
        win.FocusChanged += WindowFocusChanged;
        win.MetricsChanged += WindowMetricsChanged;
        _visible = win.IsVisible;
    }

    private void WindowFocusChanged(object? sender, EventArgs args)
    {
        // The system also reports the node, but not in a fixed order. Light-dismiss popups close either way.
        if (_observedWindow?.IsFocused == false) _input.NativeFocusChanged(false);
    }

    private void WindowVisibilityChanged(object? sender, EventArgs args)
    {
        if (_observedWindow is { } window) SetVisible(window.IsVisible);
    }

    private void WindowMetricsChanged(object? sender, EventArgs args)
    {
        if (_observedWindow is { } window && IsAvailable && Math.Abs(_density - window.Density) > 1e-6)
            OnSurfaceChanged(_widthPx, _heightPx, window.Density);
    }

    private void UnbindWindowMetricsListener()
    {
        if (_observedWindow is not null && _windowMetricsChanged is not null)
        {
            _observedWindow.KeyboardInsetChanged -= _windowMetricsChanged;
            _observedWindow.KeyboardDismissing -= _ime.DismissKeyboard;
            _observedWindow.VisibilityChanged -= WindowVisibilityChanged;
            _observedWindow.FocusChanged -= WindowFocusChanged;
            _observedWindow.MetricsChanged -= WindowMetricsChanged;
        }
        _observedWindow = null;
        _windowMetricsChanged = null;
    }

    /// <summary>Called when XComponent reports OnSurfaceChanged(widthPx, heightPx).</summary>
    public void OnSurfaceChanged(int widthPx, int heightPx, double density)
    {
        if (_disposed) return;
        _widthPx = Math.Max(0, widthPx);
        _heightPx = Math.Max(0, heightPx);
        _density = density > 0 ? density : _density;
        _ime.NotifyCursorUpdate(_input.CaretBounds);
        bool changed = UpdateSurfaceState(invalidate: false);
        if ((changed || _software == null) && IsAvailable && IsVisible)
            RequestFrame();
    }

    /// <summary>Called when XComponent reports OnSurfaceDestroyed().</summary>
    public void OnSurfaceDestroyed()
    {
        if (_disposed) return;
        _input.ResetInput();
        _input.Semantics?.ClearFocus();
        _ime.Detach();
        UnbindWindowMetricsListener();
        CancelFrame();
        ReleaseWindowInternal(notifyUnavailable: true);
    }

    public void SetVisible(bool visible)
    {
        if (_disposed || _visible == visible) return;
        _visible = visible;
        if (!visible)
        {
            StopIndependent();
            _imePending = false;
            _software?.Trim();
            CancelFrame();
            _input.Semantics?.ClearFocus();
            _input.ResetInput();
            _ime.Detach();
        }
        else if (IsAvailable && _input.CaretBounds is not null && _input.UseSystemSoftKeyboard)
            _ime.Attach();
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (visible && IsAvailable) RequestFrame();
    }

    public void SetFrame(Rect rect)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_drawing)
            throw new InvalidOperationException("Cannot change layout during drawing.");

        _frameRect = rect;
        _ime.NotifyCursorUpdate(_input.CaretBounds);
        if (_root is not null)
            MxuiPlatformCommands.ApplyFrame(_root, rect);
        UpdateSurfaceState(invalidate: false);
    }

    public void SetCursor(CursorShape shape)
    {
        if (_disposed || _cursor == shape) return;
        _cursor = shape;
        HarmonyOSHostCommands.Post("cursor", FormattableString.Invariant(
            $"{MapCursor(shape)},{(HostWindow is { IsSecondary: true, WindowId: > 0 } window ? window.WindowId : 0)}"));
    }

    private CursorShape _cursor;

    // pointer.PointerStyle (@ohos.multimodalInput.pointer).
    internal static int MapCursor(CursorShape shape) => shape switch
    {
        CursorShape.UpArrow => 4,
        CursorShape.SizeNorthEastSouthWest => 11,
        CursorShape.SizeNorthWestSouthEast => 12,
        CursorShape.Cross => 13,
        CursorShape.No => 15,
        CursorShape.Hand => 19,
        CursorShape.Help => 20,
        CursorShape.SizeAll => 21,
        CursorShape.SizeLeftRight => 22,
        CursorShape.SizeUpDown => 23,
        CursorShape.IBeam => 26,
        CursorShape.Wait => 42,
        CursorShape.None => -1, // The host hides the pointer.
        _ => 0
    };

    public void RequestFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_framePending || !IsAvailable || !IsVisible)
            return;

        _framePending = true;
        long expectedGeneration = _frameGeneration;
        try
        {
            _scheduleFrame(() => OnFrameTick(expectedGeneration));
        }
        catch (Exception ex)
        {
            _framePending = false;
            SynchronizationError = ex;
            throw;
        }
    }

    public void CancelFrame()
    {
        _frameGeneration++;
        if (_framePending)
        {
            _framePending = false;
            _cancelScheduledFrame();
        }
    }

    private bool TryDeferIme()
    {
        if (!_drawing || _software == null || !IsAvailable || !IsVisible || !_input.UseSystemSoftKeyboard)
            return false;
        _imePending = true;
        _imeRequiresEditor = _input.Editing != null;
        return true;
    }

    private SoftKeyboardResult RequestKeyboard(bool visible)
    {
        if (!visible)
        {
            // A session that has not started yet attaches without its keyboard.
            _ime.HideKeyboard();
            return SoftKeyboardResult.Submitted;
        }
        if (!IsAvailable || !IsVisible) return SoftKeyboardResult.Rejected;
        if (!_ime.IsAttached && TryDeferIme()) return SoftKeyboardResult.Submitted;
        _ime.ShowKeyboard();
        return _ime.IsKeyboardVisible ? SoftKeyboardResult.Submitted : SoftKeyboardResult.Rejected;
    }

    private void UpdateCaret(Rect? caret)
    {
        // Starting the system keyboard may synchronously wait for the input service.
        // Let the focused editor reach the compositor before making that call.
        if (caret != null && !_ime.IsAttached && TryDeferIme()) return;
        _imePending = false;
        if (caret == null)
        {
            if (_ime.IsAttached) _ime.Detach();
            return;
        }
        if (IsAvailable && IsVisible && _input.UseSystemSoftKeyboard)
        {
            if (!_ime.IsAttached)
            {
                _ime.Attach(showKeyboard: !_input.SoftKeyboardHidden); // Attach publishes the latest caret.
                return;
            }
            // A caret repaint must not reopen a keyboard dismissed by the user.
            // Explicit focus/tap is handled by onFocusOrTapEditor.
        }
        _ime.NotifyCursorUpdate(caret);
    }

    private void FlushPendingIme()
    {
        _imePosted = false;
        if (!_imePending || !IsAvailable || !IsVisible || _drawing) return;
        _imePending = false;
        if (_imeRequiresEditor && _input.Editing == null) return;
        if (!_ime.IsAttached && _input.UseSystemSoftKeyboard && _input.CaretBounds != null)
            _ime.Attach(showKeyboard: !_input.SoftKeyboardHidden);
    }

    private void OnFrameTick(long generation)
    {
        if (_disposed || generation != _frameGeneration)
            return;

        _framePending = false;
        if (!IsAvailable || !IsVisible)
            return;

        _drawing = true;
        try
        {
            // A software VSync tick services a pending controller request. It is not a full native expose.
            if (_software == null) Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs());
            Frame?.Invoke(this, EventArgs.Empty);
            _software?.Complete(true);
        }
        catch (Exception error)
        {
            _imePending = false;
            SynchronizationError = error;
            throw;
        }
        finally
        {
            _drawing = false;
            _software?.Complete(false);
            _input.Semantics?.Bridge.FlushUpdates();
            if (_imePending && !_imePosted)
            {
                _imePosted = true;
                if (_postIme != null) _postIme(FlushPendingIme);
                else if (!RenderSurfaceController.TryRunAfterNativeFrame(FlushPendingIme)) FlushPendingIme();
            }
        }
    }

    private bool UpdateSurfaceState(bool invalidate)
    {
        var scale = Math.Max(0.01, _density);
        var logicalSize = _frameRect.Width > 0 && _frameRect.Height > 0
            ? new Size(_frameRect.Width, _frameRect.Height)
            : new Size(_widthPx / scale, _heightPx / scale);

        // Window replacement is signalled by invalidate. Feeding the derived generation
        // back as a native generation would reset the renderer on every layout pass.
        var next = new RenderSurfaceInfo(logicalSize, _widthPx, _heightPx, scale, 0);
        // The EGL surface of the layer keeps the size it was created with.
        if (next.PixelWidth != Info.PixelWidth || next.PixelHeight != Info.PixelHeight) StopIndependent();
        if (!_surfaceState.Update(next, IsAvailable, invalidate)) return false;
        _software?.Invalidate(Info.Generation);
        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void ReleaseWindowInternal(bool notifyUnavailable)
    {
        _imePending = false;
        StopIndependent();
        _software?.Reset();
        var oldRef = _windowRef;
        if (notifyUnavailable && _available)
        {
            _available = false;
            _surfaceState.Update(Info, false, true);
            // Notify consumers BEFORE dropping OHNativeWindow so EGL/Vulkan retire cleanly.
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _available = false;
        }

        _windowRef = null;
        _rawWindowHandle = 0;
        oldRef?.Dispose();
    }

    private static nint TryCreateNativeVSync()
    {
        try
        {
            int id = Interlocked.Increment(ref _nextVsyncId);
            byte[] fullName = System.Text.Encoding.UTF8.GetBytes($"mxui_vsync_{id}\0");
            fixed (byte* ptr = fullName)
            {
                return Abi.OH_NativeVSync_Create((nint)ptr, (uint)(fullName.Length - 1));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeVSyncFrame(long timestamp, nint data)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            long token = (long)data;
            if (!PendingVsyncTicks.TryRemove(token, out var entry) || entry.Host._disposed)
                return;
            Interlocked.CompareExchange(ref entry.Host._activeVsyncToken, 0, token);
            entry.Host._dispatcher.Invoke(entry.Tick);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    private void ScheduleFrameDefault(Action tick)
    {
        if (_nativeVSync != 0)
        {
            long token = Interlocked.Increment(ref _nextVsyncToken);
            Volatile.Write(ref _activeVsyncToken, token);
            PendingVsyncTicks[token] = (this, tick);
            try
            {
                int rc = Abi.OH_NativeVSync_RequestFrame(
                    _nativeVSync,
                    (nint)(delegate* unmanaged[Cdecl]<long, nint, void>)&OnNativeVSyncFrame,
                    (nint)token);
                if (rc == 0)
                    return;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                // Fall back to async timer pump below.
            }
            PendingVsyncTicks.TryRemove(token, out _);
            Interlocked.CompareExchange(ref _activeVsyncToken, 0, token);
        }

        ScheduleFrameAsync(tick);
    }

    private void CancelPendingVsyncToken()
    {
        long token = Interlocked.Exchange(ref _activeVsyncToken, 0);
        if (token != 0)
            PendingVsyncTicks.TryRemove(token, out _);
    }

    private void ScheduleFrameAsync(Action tick)
    {
        if (!HarmonyOSContext.HasHostApi)
            throw new InvalidOperationException("No HarmonyOS host frame scheduler is available.");
        _ = Task.Run(async () =>
        {
            await Task.Delay(16).ConfigureAwait(false);
            if (_disposed) return;
            try { _dispatcher.Invoke(tick); }
            catch (Exception error) { HarmonyOSErrors.Report(error); }
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_drawing)
            throw new InvalidOperationException("Cannot dispose surface host during drawing.");

        if (_nativeXComponent != 0)
            ActiveXComponents.TryRemove(_nativeXComponent, out _);

        CancelFrame();
        CancelPendingVsyncToken();
        UnbindWindowMetricsListener();
        _input.ResetInput();
        _input.AttachAccessibility = null;
        _accessibility?.Dispose();
        _input.Semantics?.Dispose();
        _input.SetNativeFocusable = null;
        _input.RequestNativeFocus = null;
        _input.FindDragSource = null;
        _input.RequestKeyboard = null;
        _ime.Dispose();
        ReleaseWindowInternal(notifyUnavailable: _available);
        if (_nativeVSync != 0)
        {
            try { Abi.OH_NativeVSync_Destroy(_nativeVSync); } catch (Exception error) { HarmonyOSErrors.Log(error); }
        }
        ReleaseIndependent();
        _overlay?.Dispose();
        _node?.Dispose();
        _root?.Dispose();
        _disposed = true;
        StateChanged = null;
        Frame = null;
        Exposed = null;
    }
}
