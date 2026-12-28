using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>The direction a <see cref="DrawingRefreshContainer"/> is pulled to refresh.</summary>
public enum PullDirection { TopToBottom, BottomToTop, LeftToRight, RightToLeft }
/// <summary>The phase of a <see cref="DrawingRefreshVisualizer"/>.</summary>
public enum RefreshVisualizerState { Idle, Peeking, Interacting, Pending, Refreshing }
/// <summary>How a <see cref="DrawingRefreshVisualizer"/> turns its content (standard RefreshVisualizerOrientation): Auto follows the
/// pull direction (content drawn for a top-down pull is turned toward the pull edge); Normal never turns it.</summary>
public enum RefreshVisualizerOrientation { Auto, Normal, Rotate90DegreesCounterclockwise, Rotate270DegreesCounterclockwise }

/// <summary>Keeps a refresh running until every taken deferral completes.</summary>
public sealed class RefreshCompletionDeferral
{
    private Action? _complete;
    internal RefreshCompletionDeferral(Action complete) => _complete = complete;
    public void Complete() { var complete = _complete; _complete = null; complete?.Invoke(); }
}

/// <summary>Raised when a refresh starts; take a deferral to keep the visualizer refreshing until asynchronous work ends.</summary>
public sealed class RefreshRequestedEventArgs : EventArgs
{
    private readonly Func<RefreshCompletionDeferral> _deferral;
    internal RefreshRequestedEventArgs(Func<RefreshCompletionDeferral> deferral) => _deferral = deferral;
    public RefreshCompletionDeferral GetDeferral() => _deferral();
}

/// <summary>
/// Standard XAML RefreshVisualizer: shows pull progress and the refreshing state. Lookless: the theme draws it from
/// <see cref="State"/> (also the <c>:idle</c> / <c>:peeking</c> / <c>:interacting</c> / <c>:pending</c> / <c>:refreshing</c>
/// pseudo-classes) and <see cref="PullProgress"/>. <see cref="RequestRefresh"/> starts a refresh without a gesture.
/// </summary>
[DrawingPseudoClasses("idle", "peeking", "interacting", "pending", "refreshing")]
public class DrawingRefreshVisualizer : DrawingContentControl
{
    private static readonly BindablePropertyKey<DrawingRefreshVisualizer, RefreshVisualizerState> StateKey =
        BindableProperty<DrawingRefreshVisualizer, RefreshVisualizerState>.CreateReadOnly(nameof(State), RefreshVisualizerState.Idle);
    public static readonly BindableProperty<DrawingRefreshVisualizer, RefreshVisualizerState> StateProperty = StateKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingRefreshVisualizer, double> PullProgressKey =
        BindableProperty<DrawingRefreshVisualizer, double>.CreateReadOnly(nameof(PullProgress), 0d);
    public static readonly BindableProperty<DrawingRefreshVisualizer, double> PullProgressProperty = PullProgressKey.BindableProperty;
    public static readonly BindableProperty<DrawingRefreshVisualizer, PullDirection> PullDirectionProperty =
        BindableProperty<DrawingRefreshVisualizer, PullDirection>.Create(nameof(PullDirection), PullDirection.TopToBottom,
            propertyChanged: static (v, _, _) => v.RaisePropertyChanged(nameof(ContentRotation)));
    public static readonly BindableProperty<DrawingRefreshVisualizer, RefreshVisualizerOrientation> OrientationProperty =
        BindableProperty<DrawingRefreshVisualizer, RefreshVisualizerOrientation>.Create(nameof(Orientation), RefreshVisualizerOrientation.Auto,
            validateValue: static (_, value) => value is >= RefreshVisualizerOrientation.Auto and <= RefreshVisualizerOrientation.Rotate270DegreesCounterclockwise,
            propertyChanged: static (v, _, _) => v.RaisePropertyChanged(nameof(ContentRotation)));

    public RefreshVisualizerState State => GetValue(StateProperty);
    /// <summary>The standard name of <see cref="State"/>.</summary>
    public RefreshVisualizerState RefreshVisualizerState => State;
    /// <summary>0 at rest, 1 when releasing would refresh (larger while over-pulled).</summary>
    public double PullProgress => GetValue(PullProgressProperty);
    public PullDirection PullDirection { get => GetValue(PullDirectionProperty); set => SetValue(PullDirectionProperty, value); }
    public RefreshVisualizerOrientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    /// <summary>Clockwise turn, in degrees, the theme applies to the visualizer content: from <see cref="Orientation"/>, or from
    /// <see cref="PullDirection"/> when Auto (0 for a top-down pull). Themes whose content is symmetric may ignore it.</summary>
    public double ContentRotation => Orientation switch
    {
        RefreshVisualizerOrientation.Normal => 0,
        RefreshVisualizerOrientation.Rotate90DegreesCounterclockwise => 270,
        RefreshVisualizerOrientation.Rotate270DegreesCounterclockwise => 90,
        _ => PullDirection switch { PullDirection.BottomToTop => 180, PullDirection.LeftToRight => 270, PullDirection.RightToLeft => 90, _ => 0 },
    };

    public event EventHandler<RefreshRequestedEventArgs>? RefreshRequested;

    private int _deferrals;

    /// <summary>Starts a refresh (no-op while one is running).</summary>
    public void RequestRefresh()
    {
        if (State == RefreshVisualizerState.Refreshing || IsDisposed) return;
        SetValue(StateKey, RefreshVisualizerState.Refreshing); SetValue(PullProgressKey, 1d);
        _deferrals = 1;
        var args = new RefreshRequestedEventArgs(() => { _deferrals++; return new RefreshCompletionDeferral(Release); });
        try { RefreshRequested?.Invoke(this, args); }
        finally { Release(); }
    }

    private void Release()
    {
        if (--_deferrals > 0 || IsDisposed) return;
        _deferrals = 0;
        SetValue(StateKey, RefreshVisualizerState.Idle); SetValue(PullProgressKey, 0d);
    }

    internal void ReportPull(double progress, bool interacting)
    {
        if (State == RefreshVisualizerState.Refreshing) return;
        SetValue(PullProgressKey, Math.Max(0, progress));
        SetValue(StateKey, progress <= 0 ? RefreshVisualizerState.Idle
            : !interacting ? RefreshVisualizerState.Peeking
            : progress >= 1 ? RefreshVisualizerState.Pending : RefreshVisualizerState.Interacting);
    }

    protected override bool IsPseudoClassSource(BindableProperty property) => property == StateProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return State switch
        {
            RefreshVisualizerState.Peeking => "peeking", RefreshVisualizerState.Interacting => "interacting",
            RefreshVisualizerState.Pending => "pending", RefreshVisualizerState.Refreshing => "refreshing", _ => "idle",
        };
    }
}

/// <summary>
/// Standard XAML RefreshContainer: pulling its content from the <see cref="PullDirection"/> edge while the content's
/// scroll viewer is at that edge drives the <see cref="Visualizer"/>; releasing past <see cref="RefreshThreshold"/>
/// raises <see cref="RefreshRequested"/>. Touch and pen always pull; the mouse only with <see cref="IsMouseEnabled"/>.
/// The visualizer is placed by the template (PART_RefreshVisualizer or the <see cref="Visualizer"/> property); the
/// container moves it along the pull with a translation.
/// </summary>
[DrawingTemplatePart("PART_RefreshVisualizer", typeof(DrawingRefreshVisualizer), DrawingTemplatePartRequirement.Optional)]
public class DrawingRefreshContainer : DrawingContentControl
{
    public static readonly BindableProperty<DrawingRefreshContainer, PullDirection> PullDirectionProperty =
        BindableProperty<DrawingRefreshContainer, PullDirection>.Create(nameof(PullDirection), PullDirection.TopToBottom,
            propertyChanged: static (c, _, value) => { if (c.EffectiveVisualizer is { } v) v.PullDirection = value; });
    public static readonly BindableProperty<DrawingRefreshContainer, bool> IsMouseEnabledProperty =
        BindableProperty<DrawingRefreshContainer, bool>.Create(nameof(IsMouseEnabled), false);
    public static readonly BindableProperty<DrawingRefreshContainer, double> RefreshThresholdProperty =
        BindableProperty<DrawingRefreshContainer, double>.Create(nameof(RefreshThreshold), 64d, validateValue: static (_, v) => v > 0 && !double.IsInfinity(v));
    public static readonly BindableProperty<DrawingRefreshContainer, DrawingRefreshVisualizer?> VisualizerProperty =
        BindableProperty<DrawingRefreshContainer, DrawingRefreshVisualizer?>.Create(nameof(Visualizer), null, propertyChanged: static (c, _, _) => c.Attach());

    public PullDirection PullDirection { get => GetValue(PullDirectionProperty); set => SetValue(PullDirectionProperty, value); }
    public bool IsMouseEnabled { get => GetValue(IsMouseEnabledProperty); set => SetValue(IsMouseEnabledProperty, value); }
    /// <summary>The pull distance (DIP) at which releasing refreshes.</summary>
    public double RefreshThreshold { get => GetValue(RefreshThresholdProperty); set => SetValue(RefreshThresholdProperty, value); }
    /// <summary>A visualizer set by the page; otherwise the template's PART_RefreshVisualizer.</summary>
    public DrawingRefreshVisualizer? Visualizer { get => GetValue(VisualizerProperty); set => SetValue(VisualizerProperty, value); }

    public event EventHandler<RefreshRequestedEventArgs>? RefreshRequested;

    private DrawingRefreshVisualizer? _part, _attached;
    private Point? _start;
    private double _pull;

    public DrawingRefreshVisualizer? EffectiveVisualizer => Visualizer ?? _part;

    public DrawingRefreshContainer()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, e) => Begin(e), handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, e) => Move(e), handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, e) => End(e, commit: true), handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, e) => End(e, commit: false), handledEventsToo: true);
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _part = TemplateNameScope?.Find("PART_RefreshVisualizer") as DrawingRefreshVisualizer;
        Attach();
    }

    private void Attach()
    {
        var next = EffectiveVisualizer;
        if (ReferenceEquals(next, _attached)) return;
        if (_attached is not null) _attached.RefreshRequested -= Forward;
        _attached = next;
        if (next is not null) { next.RefreshRequested += Forward; next.PullDirection = PullDirection; }
    }
    private void Forward(object? sender, RefreshRequestedEventArgs e) => RefreshRequested?.Invoke(this, e);

    /// <summary>Starts a refresh without a gesture.</summary>
    public void RequestRefresh() { Attach(); if (EffectiveVisualizer is { } v) v.RequestRefresh(); else RefreshRequested?.Invoke(this, new RefreshRequestedEventArgs(() => new RefreshCompletionDeferral(static () => { }))); }

    private bool Accepts(PointerEventArgs pointer) => pointer.Device != PointerDeviceType.Mouse || IsMouseEnabled;

    /// <summary>True when the content's scroll viewer (if any) is at the edge the pull starts from.</summary>
    private bool AtPullEdge()
    {
        if (DrawingTemplatedControl.EnumerateGeneratedTree(this).OfType<DrawingScrollViewer>().FirstOrDefault() is not { } scroll)
            return true;
        return PullDirection switch
        {
            PullDirection.TopToBottom => scroll.VerticalOffset <= 0.5,
            PullDirection.BottomToTop => scroll.VerticalOffset >= scroll.ScrollableExtent - 0.5,
            PullDirection.LeftToRight => scroll.HorizontalOffset <= 0.5,
            _ => scroll.HorizontalOffset >= Math.Max(0, scroll.ExtentWidth - scroll.ViewportWidth) - 0.5,
        };
    }

    private void Begin(DrawingRoutedPointerEventArgs e)
    {
        Attach();
        if (!IsInputEnabled || !Accepts(e.Pointer) || EffectiveVisualizer is { State: RefreshVisualizerState.Refreshing } || !AtPullEdge()) { _start = null; return; }
        _start = e.GetPosition(this); _pull = 0;
    }

    private void Move(DrawingRoutedPointerEventArgs e)
    {
        if (_start is not { } start || e.GetPosition(this) is not { } point) return;
        var delta = PullDirection switch
        {
            PullDirection.TopToBottom => point.Y - start.Y, PullDirection.BottomToTop => start.Y - point.Y,
            PullDirection.LeftToRight => point.X - start.X, _ => start.X - point.X,
        };
        _pull = Math.Max(0, delta);
        if (_pull > 0) e.Handled = true;
        Report(interacting: true);
    }

    private void End(DrawingRoutedPointerEventArgs e, bool commit)
    {
        if (_start is null) return;
        var refresh = commit && _pull >= RefreshThreshold;
        _start = null; _pull = 0;
        Report(interacting: false);
        if (refresh) { e.Handled = true; RequestRefresh(); }
    }

    private void Report(bool interacting)
    {
        if (EffectiveVisualizer is not { } visualizer) return;
        visualizer.ReportPull(_pull / RefreshThreshold, interacting && _pull > 0);
        // Follow the finger (damped), back to rest when released.
        var offset = Math.Min(_pull, RefreshThreshold * 1.5) * 0.5;
        visualizer.RenderTransform = PullDirection switch
        {
            PullDirection.TopToBottom => DrawingTransform.Translation(0, offset), PullDirection.BottomToTop => DrawingTransform.Translation(0, -offset),
            PullDirection.LeftToRight => DrawingTransform.Translation(offset, 0), _ => DrawingTransform.Translation(-offset, 0),
        };
    }

    protected override void OnDispose() { if (_attached is not null) _attached.RefreshRequested -= Forward; _attached = null; base.OnDispose(); }
}
