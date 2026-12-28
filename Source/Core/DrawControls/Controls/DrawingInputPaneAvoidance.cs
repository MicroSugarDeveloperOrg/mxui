using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Opt-in native and scene-overlay input-pane avoidance inside the existing content host.
/// Does not apply safe-area padding again or guess that a floating pane is a full-width keyboard.
/// Place a DrawingScrollViewer inside this decorator for scrollable forms.
/// </summary>
public sealed partial class DrawingInputPaneAvoidance : DrawingDecorator
{
    public static readonly BindableProperty<DrawingInputPaneAvoidance, IWindow?> WindowProperty =
        BindableProperty<DrawingInputPaneAvoidance, IWindow?>.Create(nameof(Window), null,
            propertyChanged: static (control, _, _) => control.Reconnect());
    public static readonly BindableProperty<DrawingInputPaneAvoidance, Point> ContentOriginProperty =
        BindableProperty<DrawingInputPaneAvoidance, Point>.Create(nameof(ContentOrigin), Point.Zero,
            validateValue: static (_, value) => !double.IsNaN(value.X) && !double.IsInfinity(value.X) && !double.IsNaN(value.Y) && !double.IsInfinity(value.Y),
            propertyChanged: static (control, _, _) => control._avoidPending = true,
            options: BindablePropertyOptions.AffectsMeasure);
    public IWindow? Window { get => GetValue(WindowProperty); set => SetValue(WindowProperty, value); }
    /// <summary>Optional decorator origin in native content-local DIP. When unset, follows the native host and drawing ancestry automatically.</summary>
    public Point ContentOrigin { get => GetValue(ContentOriginProperty); set => SetValue(ContentOriginProperty, value); }
    public WindowEnvironmentSnapshot Environment { get; private set; }
    IWindowEnvironment? _source;
    IDisposable? _subscription;
    DrawingScene? _scene;
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        CancelAvoidanceWork();
        if (_scene is not null) { _scene.WindowChanged -= SceneChanged; _scene.NativeContentOriginChanged -= NativeOriginChanged; _scene.Invalidated -= SceneInvalidated; _scene.DrawingInputPanesChanged -= DrawingPanesChanged; }
        base.OnVisualRootChanged(args); _scene = VisualRoot as DrawingScene;
        if (_scene is not null) { _scene.WindowChanged += SceneChanged; _scene.NativeContentOriginChanged += NativeOriginChanged; _scene.Invalidated += SceneInvalidated; _scene.DrawingInputPanesChanged += DrawingPanesChanged; }
        _avoidFocus = null; _avoidCaret = null; _paneChangeFocus = null; _paneVisibleViewports = null; _avoidPending = true;
        Reconnect();
    }
    void SceneChanged(object? sender, EventArgs args) => Reconnect();
    void NativeOriginChanged(object? sender, EventArgs args) { _avoidPending = true; Reconnect(); }
    void DrawingPanesChanged(object? sender, EventArgs args) { RememberVisibleCaretBeforePaneLayout(); _avoidPending = true; InvalidateMeasure(); }
    private int NativePaneCount => Environment.IsInputPaneVisible == false ? 0 : Environment.InputPaneOcclusionCount;
    private int PaneCount => NativePaneCount + (_scene?.DrawingInputPaneRegions.Count ?? 0);
    void Reconnect()
    {
        var source = !IsDisposed && VisualRoot is not null ? (Window ?? _scene?.Window)?.GetWindowEnvironment() : null;
        if (!ReferenceEquals(source, _source))
        {
            _avoidPending = true;
            _subscription?.Dispose(); _subscription = null; _source = source;
            if (_source is not null) _subscription = new WeakEventSubscription<IWindowEnvironment, DrawingInputPaneAvoidance, WindowEnvironmentChangedEventArgs>(_source, this,
                static (environment, handler) => environment.Changed += handler, static (environment, handler) => environment.Changed -= handler,
                static (owner, sender, args) => owner.Changed(sender, args));
        }
        var environment = _source?.Current ?? WindowEnvironmentSnapshot.Unknown;
        var changed = Environment != environment;
        Environment = environment;
        if (changed) { RememberVisibleCaretBeforePaneLayout(); _avoidPending = true; }
        InvalidateMeasure();
    }
    void Changed(object? sender, WindowEnvironmentChangedEventArgs args)
    {
        if (IsDisposed || !ReferenceEquals(sender, _source)) return;
        Environment = args.Current; RememberVisibleCaretBeforePaneLayout(); _avoidPending = true; InvalidateMeasure();
    }
    /// <summary>Only proven bottom-edge, full-width overlap is reserved. Unknown/non-edge occlusion is not invented.</summary>
    public static double GetBottomOverlap(WindowEnvironmentSnapshot environment, Point origin, Size size)
    {
        if (double.IsNaN(size.Width) || double.IsNaN(size.Height) || size.Width < 0 || size.Height < 0 ||
            double.IsNaN(origin.X) || double.IsInfinity(origin.X) || double.IsNaN(origin.Y) || double.IsInfinity(origin.Y))
            throw new ArgumentOutOfRangeException(nameof(size));
        if (environment.IsInputPaneVisible == false || double.IsInfinity(size.Width) || double.IsInfinity(size.Height)) return 0;
        var overlap = 0d;
        for (var i = 0; i < environment.InputPaneOcclusionCount; i++)
            if (environment.GetContentOcclusion(i) is { } pane) overlap = Math.Max(overlap, BottomOverlap(pane.Offset(-origin.X, -origin.Y), size));
        return overlap;
    }
    private static double BottomOverlap(Rect local, Size size)
        => local.IsEmpty || local.Left > 0 || local.Right < size.Width || local.Top >= size.Height || local.Bottom < size.Height ? 0 : Math.Min(size.Height, Math.Max(0, size.Height - local.Top));
    protected override Size MeasureOverride(Size constraint)
    {
        var overlap = Overlap(constraint);
        var measured = base.MeasureOverride(new(constraint.Width, Math.Max(0, constraint.Height - overlap)));
        return new(measured.Width, Math.Min(constraint.Height, measured.Height + overlap));
    }
    protected override void ArrangeOverride(Size size)
    {
        var transform = ToScene(this);
        if (_avoidSize != size || !_avoidTransform.Equals(transform)) { _avoidSize = size; _avoidTransform = transform; _avoidPending = true; }
        base.ArrangeOverride(new(size.Width, Math.Max(0, size.Height - Overlap(size))));
        AvoidFocusedCaret(beforePaint: true);
    }
    private double Overlap(Size size)
    {
        if (!DrawingRangeBase.Finite(size.Width) || !DrawingRangeBase.Finite(size.Height)) return 0;
        var transform = ToScene(this);
        if (!AxisAligned(transform)) return 0;
        var inverse = transform.Inverse(); var overlap = 0d;
        for (var i = 0; i < PaneCount; i++)
            if (TryPaneInScene(i, out var pane)) overlap = Math.Max(overlap, BottomOverlap(DrawingEffectBounds.Transform(inverse, pane), size));
        return overlap;
    }
    private DrawingTransform ToScene(IDrawingElement element)
    {
        var transform = DrawingTransform.Identity;
        for (IDrawingElement? node = element; node is not null && !ReferenceEquals(node, _scene); node = node.VisualParent)
            transform = DrawingTransform.Translation(node.LayoutRect.X, node.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(node)).Concat(transform);
        if (_scene is not null) transform = DrawingPresentation.GetTransform(_scene).Concat(transform);
        return transform;
    }
    private static bool AxisAligned(DrawingTransform transform) => transform.M12 == 0 && transform.M21 == 0 && transform.M11 > 0 && transform.M22 > 0;
    private bool TryPaneInScene(int index, out Rect pane)
    {
        pane = default;
        if (index >= NativePaneCount)
        {
            var local = index - NativePaneCount;
            if (_scene?.DrawingInputPaneRegions is not { } drawing || local >= drawing.Count) return false;
            pane = drawing[local]; return !pane.IsEmpty;
        }
        if (Environment.IsInputPaneVisible == false || Environment.GetContentOcclusion(index) is not { IsEmpty: false } content) return false;
        if (GetValueSource(ContentOriginProperty) != ValueSource.Default)
        {
            var transform = ToScene(this); if (!AxisAligned(transform)) return false;
            pane = DrawingEffectBounds.Transform(transform, content.Offset(-ContentOrigin.X, -ContentOrigin.Y)); return true;
        }
        var origin = Point.Zero;
        if (_scene?.NativeContentOrigin is { } native && (Window is null || ReferenceEquals(Window, _scene.Window))) origin = native;
        else if (Window is null) return false;
        pane = content.Offset(-origin.X, -origin.Y); return true;
    }
    protected override void OnDispose()
    {
        CancelAvoidanceWork();
        _subscription?.Dispose(); _subscription = null;
        if (_scene is not null) { _scene.WindowChanged -= SceneChanged; _scene.NativeContentOriginChanged -= NativeOriginChanged; _scene.Invalidated -= SceneInvalidated; _scene.DrawingInputPanesChanged -= DrawingPanesChanged; }
        _scene = null;
        _avoidFocus = null; _avoidCaret = null; _paneChangeFocus = null; _paneVisibleViewports = null;
        _source = null; Environment = WindowEnvironmentSnapshot.Unknown;
        base.OnDispose();
    }
}
