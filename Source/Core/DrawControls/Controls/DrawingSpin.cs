using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless loading state, delayed activation and optional content/indicator/description slots.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_IndicatorPresenter", typeof(IDrawingSpinPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_DescriptionPresenter", typeof(IDrawingSpinPresenter), DrawingTemplatePartRequirement.Optional)]
public class DrawingSpin : DrawingContentControl, IDrawingSemanticElement
{
    public static readonly BindableProperty<DrawingSpin, bool> IsSpinningProperty = BindableProperty<DrawingSpin, bool>.Create(nameof(IsSpinning), true,
        propertyChanged: static (c, _, _) => c.RestartDelay());
    public bool IsSpinning { get => GetValue(IsSpinningProperty); set => SetValue(IsSpinningProperty, value); }
    public static readonly BindableProperty<DrawingSpin, TimeSpan> DelayProperty = BindableProperty<DrawingSpin, TimeSpan>.Create(nameof(Delay), TimeSpan.Zero,
        validateValue: static (_, v) => v >= TimeSpan.Zero, propertyChanged: static (c, _, _) => c.RestartDelay());
    public TimeSpan Delay { get => GetValue(DelayProperty); set => SetValue(DelayProperty, value); }
    private static readonly BindablePropertyKey<DrawingSpin, bool> IsActiveKey = BindableProperty<DrawingSpin, bool>.CreateReadOnly(nameof(IsActive), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSpin, bool> IsActiveProperty = IsActiveKey.BindableProperty;
    public bool IsActive => GetValue(IsActiveProperty);
    public static readonly BindableProperty<DrawingSpin, bool> IsFullscreenProperty = BindableProperty<DrawingSpin, bool>.Create(nameof(IsFullscreen), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsFullscreen { get => GetValue(IsFullscreenProperty); set => SetValue(IsFullscreenProperty, value); }
    /// <summary>Actual progress, or null for the default waiting indicator.</summary>
    public static readonly BindableProperty<DrawingSpin, double?> PercentProperty = BindableProperty<DrawingSpin, double?>.Create(nameof(Percent), null,
        validateValue: static (_, v) => v is null || !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && v >= 0 && v <= 100, options: BindablePropertyOptions.AffectsRender);
    public double? Percent { get => GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    /// <summary>Use an indeterminate progress indicator when Percent is unknown. This never invents business progress.</summary>
    public static readonly BindableProperty<DrawingSpin, bool> IsIndeterminateProperty = BindableProperty<DrawingSpin, bool>.Create(nameof(IsIndeterminate), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsIndeterminate { get => GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }
    public static readonly BindableProperty<DrawingSpin, object?> IndicatorProperty = BindableProperty<DrawingSpin, object?>.Create(nameof(Indicator), null,
        validateValue: static (c, v) => CanAcceptSlot(c, v, c.Indicator), propertyChanged: static (c, old, v) => c.ChangeSlot(DrawingSpinSlot.Indicator, old, v), options: BindablePropertyOptions.AffectsMeasure);
    public object? Indicator { get => GetValue(IndicatorProperty); set => SetValue(IndicatorProperty, value); }
    public static readonly BindableProperty<DrawingSpin, IDrawingDataTemplate?> IndicatorTemplateProperty = BindableProperty<DrawingSpin, IDrawingDataTemplate?>.Create(nameof(IndicatorTemplate), null,
        propertyChanged: static (c, _, _) => c.RefreshSlot(DrawingSpinSlot.Indicator), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? IndicatorTemplate { get => GetValue(IndicatorTemplateProperty); set => SetValue(IndicatorTemplateProperty, value); }
    public static readonly BindableProperty<DrawingSpin, object?> DescriptionProperty = BindableProperty<DrawingSpin, object?>.Create(nameof(Description), null,
        validateValue: static (c, v) => CanAcceptSlot(c, v, c.Description), propertyChanged: static (c, old, v) => c.ChangeSlot(DrawingSpinSlot.Description, old, v), options: BindablePropertyOptions.AffectsMeasure);
    public object? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public static readonly BindableProperty<DrawingSpin, IDrawingDataTemplate?> DescriptionTemplateProperty = BindableProperty<DrawingSpin, IDrawingDataTemplate?>.Create(nameof(DescriptionTemplate), null,
        propertyChanged: static (c, _, _) => c.RefreshSlot(DrawingSpinSlot.Description), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? DescriptionTemplate { get => GetValue(DescriptionTemplateProperty); set => SetValue(DescriptionTemplateProperty, value); }
    public static readonly BindableProperty<DrawingSpin, string?> AutomationNameProperty = BindableProperty<DrawingSpin, string?>.Create(nameof(AutomationName), null);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ProgressBar;
    public string? SemanticName => AutomationName ?? Description as string;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => false;

    private IDisposable? _delayFrames;
    private TimeSpan _elapsed;
    private bool _unloaded;
    private readonly List<Part> _parts = new();
    private sealed class Part(DrawingSpinSlot slot, IDrawingSpinPresenter presenter, Context context)
    { public readonly DrawingSpinSlot Slot = slot; public readonly IDrawingSpinPresenter Presenter = presenter; public readonly Context Context = context; public DrawingPresenterAttachment? Attachment; }
    public DrawingSpin()
    {
        Loaded += (_, _) => { _unloaded = false; ResumeDelay(); };
        Unloaded += (_, _) => { _unloaded = true; StopDelay(); _elapsed = TimeSpan.Zero; if (IsSpinning && Delay > TimeSpan.Zero) SetValue(IsActiveKey, false); };
    }
    private void RestartDelay()
    {
        StopDelay(); _elapsed = TimeSpan.Zero;
        SetValue(IsActiveKey, IsSpinning && Delay == TimeSpan.Zero);
        ResumeDelay();
    }
    private void ResumeDelay()
    {
        if (IsDisposed || _unloaded || !IsSpinning || IsActive || _delayFrames is not null || VisualRoot is null) return;
        // Delayed state is business behavior, independent of the animation preference.
        if (VisualRoot is IDrawingFrameClock clock) _delayFrames = clock.SubscribeFrames(this, AdvanceDelay, StopDelay);
        else SetValue(IsActiveKey, true); // Hosts without clocks must still show loading.
    }
    private bool AdvanceDelay(TimeSpan delta)
    {
        if (!IsSpinning || IsDisposed || _unloaded) { StopDelay(); return false; }
        _elapsed += delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
        if (_elapsed < Delay) return true;
        _delayFrames = null; SetValue(IsActiveKey, true); return false;
    }
    private void StopDelay() { var lease = _delayFrames; _delayFrames = null; lease?.Dispose(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { StopDelay(); base.OnVisualRootChanged(e); ResumeDelay(); }

    private object? Value(DrawingSpinSlot slot) => slot == DrawingSpinSlot.Indicator ? Indicator : Description;
    private IDrawingDataTemplate? TemplateFor(DrawingSpinSlot slot) => slot == DrawingSpinSlot.Indicator ? IndicatorTemplate : DescriptionTemplate;
    private void ChangeSlot(DrawingSpinSlot slot, object? old, object? value)
    {
        if (IsDisposed) return;
        using var update = DrawingUpdates.Begin(this); using var styles = DrawingStyles.BeginUpdate();
        foreach (var part in _parts.Where(p => p.Slot == slot).ToArray()) part.Presenter.Clear();
        if (old is IDrawingElement before) { before.Disposed -= SlotDisposed; LogicalOnlyChildren.Remove(before); }
        if (!IsDisposed && ReferenceEquals(Value(slot), value) && value is IDrawingElement after)
        { LogicalOnlyChildren.Add(after); if (ReferenceEquals(Value(slot), value) && !IsDisposed) after.Disposed += SlotDisposed; }
        RefreshSlot(slot);
    }
    private void SlotDisposed(object? sender, EventArgs e)
    { if (ReferenceEquals(Indicator, sender)) Indicator = null; if (ReferenceEquals(Description, sender)) Description = null; }
    private void RefreshSlot(DrawingSpinSlot slot)
    { foreach (var part in _parts.Where(p => p.Slot == slot).ToArray()) if (part.Context.IsActive) part.Presenter.Synchronize(); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        foreach (var slot in new[] { DrawingSpinSlot.Indicator, DrawingSpinSlot.Description })
        {
            if (IsDisposed || !ReferenceEquals(TemplateNameScope, e.NameScope)) break;
            if (e.NameScope.Find<IDrawingSpinPresenter>("PART_" + slot + "Presenter") is not { } presenter) continue;
            if (_parts.Any(p => ReferenceEquals(p.Presenter, presenter))) throw new InvalidOperationException("A presenter cannot serve two loading slots.");
            var context = new Context(this, slot); var part = new Part(slot, presenter, context); _parts.Add(part);
            part.Attachment = DrawingPresenterAttachment.Attach(this, presenter, () => { context.Dispose(); _parts.Remove(part); }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var old = _parts.ToArray(); _parts.Clear(); var cleanup = new DrawingNotificationBatch();
        foreach (var part in old) cleanup.Run(() => part.Attachment?.Dispose());
        try { cleanup.ThrowIfAny(); } finally { base.OnTemplateRemoving(e); }
    }
    private sealed class Context(DrawingSpin owner, DrawingSpinSlot slot) : IDrawingSpinPresentationContext, IDisposable
    {
        private DrawingSpin? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public DrawingSpinSlot Slot => slot;
        public object? Content => IsActive ? _owner!.Value(slot) : throw new ObjectDisposedException(nameof(Context));
        public IDrawingDataTemplate? ContentTemplate => IsActive ? _owner!.TemplateFor(slot) : throw new ObjectDisposedException(nameof(Context));
        public void Dispose() => _owner = null;
    }
    protected override void OnDispose()
    {
        StopDelay();
        foreach (var value in new[] { Indicator, Description }) if (value is IDrawingElement element) element.Disposed -= SlotDisposed;
        base.OnDispose();
    }
}
