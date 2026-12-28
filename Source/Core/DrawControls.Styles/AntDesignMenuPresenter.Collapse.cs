namespace MicroSugar.Mxui.DrawControls.Styles;

public sealed partial class AntDesignMenuPresenter
{
    private IDisposable? _collapseFrames;
    private bool _collapseInitialized, _collapseTarget, _finishingCollapse;
    private double _collapseValue, _collapseFrom, _collapseElapsed;
    private double _collapseDuration = .2;
    internal event Action? CollapseChanged;
    public double CollapseProgress => _collapseValue;
    public bool IsCollapseAnimating => _collapseFrames is not null;

    private void RetargetCollapse(DrawingMenu? owner)
    {
        var target = owner is { Mode: DrawingMenuMode.Inline, IsInlineCollapsed: true };
        if (!_collapseInitialized || _unloaded || IsDisposed || !IsMotionEnabled || MotionDuration <= TimeSpan.Zero || owner?.Mode != DrawingMenuMode.Inline || VisualRoot is not IDrawingFrameClock clock)
        { _collapseTarget = target; FinishCollapse(); return; }
        if (_collapseTarget == target) return;
        StopCollapseFrames(); _collapseTarget = target; _collapseFrom = _collapseValue; _collapseElapsed = 0; _collapseDuration = MotionDuration.TotalSeconds;
        _collapseFrames = clock.SubscribeFrames(this, AdvanceCollapse, FinishCollapse, DrawingFrameOptions.CancelWhenHidden);
        if (_collapseFrames is null) FinishCollapse();
    }
    private bool AdvanceCollapse(TimeSpan delta)
    {
        if (_unloaded || IsDisposed || !IsMotionEnabled) { FinishCollapse(); return false; }
        _collapseElapsed += Math.Max(0, delta.TotalSeconds);
        var t = Math.Min(1, _collapseElapsed / _collapseDuration);
        _collapseValue = _collapseFrom + ((_collapseTarget ? 1d : 0d) - _collapseFrom) * (1 - (1 - t) * (1 - t));
        using var update = DrawingUpdates.Begin(this);
        CollapseChanged?.Invoke(); InvalidateMeasure();
        if (t < 1) return true;
        FinishCollapse(); return false;
    }
    private void StopCollapseFrames()
    {
        var frames = _collapseFrames; _collapseFrames = null;
        var finishing = _finishingCollapse; _finishingCollapse = true;
        try { frames?.Dispose(); } finally { _finishingCollapse = finishing; }
    }
    private void FinishCollapse()
    {
        if (_finishingCollapse) return;
        _finishingCollapse = true;
        try
        {
            StopCollapseFrames(); _collapseInitialized = true; _collapseValue = _collapseTarget ? 1 : 0;
            using var update = DrawingUpdates.Begin(this);
            CollapseChanged?.Invoke(); InvalidateMeasure();
        }
        finally { _finishingCollapse = false; }
    }
}
