using System.Collections.Concurrent;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Immutable avoid-area insets in physical pixels (status bar, cutout, navigation indicator, keyboard).
/// </summary>
public readonly record struct HarmonyOSAvoidAreaPx(int Left, int Top, int Right, int Bottom, int KeyboardBottom = 0);

/// <summary>
/// HarmonyOS window state model. Keeps content size and origin translation separated
/// (matching Android edge-to-edge rules) so Core always lays out inside the usable rect.
/// Designed per-windowId for clean Phase 4 free-form multi-window expansion.
/// </summary>
public sealed class HarmonyOSWindow : IDisposable
{
    private bool _disposed;
    internal IWindow? DropTarget { get; set; }
    internal bool DragActive { get; set; }

    public bool RouteDrag(int phase, double x, double y, string? text, string? html, IReadOnlyList<string>? fileUris = null,
        Input.ModifierKeys modifiers = Input.ModifierKeys.None)
        => DragDropProvider.Route(this, phase, x, y, text, html, fileUris, modifiers);

    public HarmonyOSWindow(long windowId, nint nodeContentHandle = 0, int widthPx = 0, int heightPx = 0, double density = 1.0)
    {
        WindowId = windowId;
        NodeContentHandle = nodeContentHandle;
        WidthPx = Math.Max(0, widthPx);
        HeightPx = Math.Max(0, heightPx);
        Density = density > 0 ? density : 1.0;
    }

    public long WindowId { get; internal set; }
    public nint NodeContentHandle { get; internal set; }
    public int WidthPx { get; private set; }
    public int HeightPx { get; private set; }
    public double Density { get; private set; }
    public HarmonyOSAvoidAreaPx AvoidAreaPx { get; private set; }
    public bool AutoSafeAreaPadding { get; private set; } = true;
    public Color? SystemBarColor { get; private set; }
    public bool? UseLightSystemBarIcons { get; private set; }
    public bool IsFocused { get; internal set; }
    public bool IsVisible { get; private set; } = true;
    public event EventHandler? FocusChanged;
    public event EventHandler? VisibilityChanged;
    internal event Action? StageDetaching;
    internal Func<bool>? RouteBack { get; set; }
    /// <summary>Closes the window if it is an open dialog. Returns false when it is not one.</summary>
    internal Func<bool>? CloseDialog { get; set; }
    /// <summary>A window handler owns this window.</summary>
    internal bool IsClaimed { get; set; }
    internal bool IsSecondary { get; init; }
    internal bool IsRequested { get; set; }
    /// <summary>The application hid this sub-window; returning to the foreground does not show it.</summary>
    internal bool IsHidden { get; set; }

    /// <summary>The dialog that keeps input away from this window.</summary>
    internal IWindow? BlockedBy { get; private set; }

    internal void SetInputBlock(IWindow? dialog)
    {
        bool changed = (dialog is null) != (BlockedBy is null);
        BlockedBy = dialog;
        if (!changed) return;
        if (dialog is not null) RouteDrag(2, 0, 0, null, null);
        ApplyInputBlock();
    }

    /// <summary>The user tried to use the blocked window: brings the dialog to the front instead.</summary>
    internal bool RedirectInput()
    {
        if (BlockedBy is not { } dialog) return false;
        dialog.Activate();
        return true;
    }

    // A window that is still opening has no system id; it is blocked when its page attaches.
    private void ApplyInputBlock() { if (WindowId > 0) OhosWindowInputBlock.Apply(WindowId, BlockedBy is not null); }
    internal Func<bool>? ApproveClose { get; set; }

    /// <summary>The node that holds the window's content.</summary>
    internal OhosArkUINode? ContentRoot { get; set; }

    /// <summary>Native popups open in this window, the topmost last.</summary>
    internal List<PopupHandler> Popups { get; } = [];

    /// <summary>Override system Back while no soft keyboard or light-dismiss popup is showing. Return false to defer to HarmonyOS, or clear to restore key routing.</summary>
    public Func<bool>? BackHandler { get; set; }

    /// <summary>Hides the soft keyboard of an editor drawn in this window. Returns false when none is showing.</summary>
    internal event Func<bool>? KeyboardDismissing;

    /// <summary>System Back first hides a visible soft keyboard, then closes the topmost popup if a tap outside would,
    /// then goes to the application. The system does nothing with an unhandled Back in a sub-window, so a dialog closes here,
    /// as with the button of its title bar.</summary>
    public bool RequestBack()
    {
        if (_disposed || !IsVisible) return false;
        if (RedirectInput()) return true;
        if (HarmonyOSPastePrompt.Dismiss()) return true;
        if (KeyboardDismissing is { } dismissing)
            foreach (Func<bool> dismiss in dismissing.GetInvocationList())
                if (dismiss()) return true;
        if (Popups.Count > 0 && Popups[^1].NotifyHostDismissSignal()) return true;
        return (BackHandler ?? RouteBack)?.Invoke() == true || CloseDialog?.Invoke() == true;
    }

    public void SetFocused(bool focused)
    {
        if (_disposed || IsFocused == focused) return;
        IsFocused = focused;
        FocusChanged?.Invoke(this, EventArgs.Empty);
        if (focused) return;
        var popups = Popups.ToArray();
        for (int i = popups.Length - 1; i >= 0; i--) popups[i].NotifyHostDismissSignal();
    }

    internal void SetVisible(bool visible)
    {
        if (_disposed || IsVisible == visible) return;
        IsVisible = visible;
        if (!visible) SetFocused(false);
        VisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void DetachStage()
    {
        RouteDrag(2, 0, 0, null, null);
        SetVisible(false);
        if (NodeContentHandle == 0) return;
        try { StageDetaching?.Invoke(); }
        finally { NodeContentHandle = 0; }
    }

    internal void AttachStage(nint content, int width, int height, double density)
    {
        bool changed = content != NodeContentHandle;
        if (changed && NodeContentHandle != 0) DetachStage();
        NodeContentHandle = content;
        if (!UpdateMetrics(width, height, density) && changed)
            MetricsChanged?.Invoke(this, EventArgs.Empty);
        if (changed && BlockedBy is not null) ApplyInputBlock();
    }

    public Action? Closed { get; set; }

    public double SafeAreaLeft => AvoidAreaPx.Left / Density;
    public double SafeAreaTop => AvoidAreaPx.Top / Density;
    public double SafeAreaRight => AvoidAreaPx.Right / Density;
    public double SafeAreaBottom => AvoidAreaPx.Bottom / Density;
    public double KeyboardInsetBottom => AvoidAreaPx.KeyboardBottom / Density;

    public double ContentInsetLeft => AutoSafeAreaPadding ? SafeAreaLeft : 0;
    public double ContentInsetTop => AutoSafeAreaPadding ? SafeAreaTop : 0;
    public double ContentInsetRight => AutoSafeAreaPadding ? SafeAreaRight : 0;
    public double ContentInsetBottom => AutoSafeAreaPadding ? SafeAreaBottom : 0;

    public double ClientWidth => Math.Max(0, WidthPx / Density - ContentInsetLeft - ContentInsetRight);
    public double ClientHeight => Math.Max(0, HeightPx / Density - ContentInsetTop - ContentInsetBottom);

    public event EventHandler? MetricsChanged;
    public event EventHandler? KeyboardInsetChanged;

    private OhosFoldState? _fold;
    internal event Action? FoldChanged;
    /// <summary>The creases that cross this window at its present size. Null while the system told nothing about a fold.</summary>
    internal WindowLayoutFeature[]? LayoutFeatures => _fold?.Features(WidthPx, HeightPx, Density);

    internal void UpdateFold(string? report)
    {
        if (_disposed) return;
        var before = LayoutFeatures;
        _fold = OhosFoldState.Parse(report);
        var after = LayoutFeatures;
        if (before is null ? after is null : after is not null && before.SequenceEqual(after)) return;
        FoldChanged?.Invoke();
    }

    public bool UpdateMetrics(int widthPx, int heightPx, double density)
    {
        int w = Math.Max(0, widthPx);
        int h = Math.Max(0, heightPx);
        double d = density > 0 ? density : Density;
        if (w == WidthPx && h == HeightPx && Math.Abs(d - Density) < 1e-6)
            return false;

        WidthPx = w;
        HeightPx = h;
        Density = d;
        MetricsChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool UpdateAvoidArea(HarmonyOSAvoidAreaPx avoidArea)
    {
        if (avoidArea == AvoidAreaPx)
            return false;
        bool safeAreaChanged =
            avoidArea.Left != AvoidAreaPx.Left ||
            avoidArea.Top != AvoidAreaPx.Top ||
            avoidArea.Right != AvoidAreaPx.Right ||
            avoidArea.Bottom != AvoidAreaPx.Bottom;
        bool keyboardChanged = avoidArea.KeyboardBottom != AvoidAreaPx.KeyboardBottom;

        AvoidAreaPx = avoidArea;
        if (safeAreaChanged)
            MetricsChanged?.Invoke(this, EventArgs.Empty);
        if (keyboardChanged)
            KeyboardInsetChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool SetSystemBars(Color? color, bool autoSafeAreaPadding)
    {
        bool paddingChanged = AutoSafeAreaPadding != autoSafeAreaPadding;
        bool colorChanged = !Nullable.Equals(SystemBarColor, color);
        if (!paddingChanged && !colorChanged)
            return false;

        AutoSafeAreaPadding = autoSafeAreaPadding;
        SystemBarColor = color;
        UseLightSystemBarIcons = color is { } bar
            ? bar.A >= 128 && (0.2126 * bar.R + 0.7152 * bar.G + 0.0722 * bar.B) / 255.0 > 0.5
            : null;

        if (paddingChanged)
            MetricsChanged?.Invoke(this, EventArgs.Empty);
        return paddingChanged;
    }

    public void Dispose()
    {
        if (_disposed) return;
        DetachStage();
        _disposed = true;
        DropTarget = null;
        BlockedBy = null;
        BackHandler = RouteBack = CloseDialog = ApproveClose = null;
        VisibilityChanged = FocusChanged = null;
        StageDetaching = null;
        KeyboardDismissing = null;
        Closed?.Invoke();
        Closed = null;
        MetricsChanged = null;
        KeyboardInsetChanged = null;
        FoldChanged = null;
    }
}

/// <summary>Thread-safe registry keyed by HarmonyOS windowId (multi-window ready).</summary>
public sealed class HarmonyOSWindowRegistry
{
    private readonly ConcurrentDictionary<long, HarmonyOSWindow> _windows = new();
    private long _primaryWindowId;

    public int Count => _windows.Count;
    public ICollection<HarmonyOSWindow> All => _windows.Values;

    public HarmonyOSWindow? Primary =>
        _windows.TryGetValue(Volatile.Read(ref _primaryWindowId), out var window) ? window : null;

    public void Register(HarmonyOSWindow window, bool makePrimary = false)
    {
        ArgumentNullException.ThrowIfNull(window);
        _windows[window.WindowId] = window;
        if (makePrimary || Volatile.Read(ref _primaryWindowId) == 0)
            Volatile.Write(ref _primaryWindowId, window.WindowId);
    }

    public bool TryGet(long windowId, out HarmonyOSWindow? window)
        => _windows.TryGetValue(windowId, out window);

    // A replacement WindowStage can own a new system window id. Keep the managed
    // window and its handlers, but retire the old id before reattaching the root.
    internal void RebindPrimary(HarmonyOSWindow window, long id)
    {
        _windows.TryRemove(window.WindowId, out _);
        window.WindowId = id;
        Register(window, makePrimary: true);
    }

    /// <summary>The host opened the sub-window that was requested under a provisional id. Returns false when
    /// the application closed it in the meantime; the host then destroys the system window.</summary>
    public bool CompleteOpen(long token, long id)
    {
        if (id <= 0 || !_windows.TryRemove(token, out var window)) return false;
        window.WindowId = id;
        Register(window);
        return true;
    }

    /// <summary>Asks the application whether the user may close a window.</summary>
    public bool RequestClose(long id)
        => !_windows.TryGetValue(id, out var window) || !window.RedirectInput() && window.ApproveClose?.Invoke() != false;

    public bool Unregister(long windowId)
    {
        bool removed = _windows.TryRemove(windowId, out var window);
        if (removed)
        {
            window?.Dispose();
            if (Volatile.Read(ref _primaryWindowId) == windowId)
            {
                long next = 0;
                foreach (var key in _windows.Keys) { next = key; break; }
                Volatile.Write(ref _primaryWindowId, next);
            }
        }
        return removed;
    }

    public void Clear()
    {
        foreach (var pair in _windows)
        {
            if (_windows.TryRemove(pair.Key, out var window))
                window.Dispose();
        }
        Volatile.Write(ref _primaryWindowId, 0);
    }
}
