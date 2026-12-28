using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Non-blocking feedback. Host placement and lifetime are independent of the visual template.</summary>
public class DrawingMessage : DrawingOverlayPopup, IDrawingMessage
{
    public static readonly BindableProperty<DrawingMessage, MessageKind> KindProperty =
        BindableProperty<DrawingMessage, MessageKind>.Create(nameof(Kind), MessageKind.Information,
            validateValue: static (_, value) => value >= MessageKind.Information && value <= MessageKind.Loading,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingMessage, TimeSpan> DurationProperty =
        BindableProperty<DrawingMessage, TimeSpan>.Create(nameof(Duration), TimeSpan.FromSeconds(3),
            validateValue: static (_, value) => value >= TimeSpan.Zero,
            propertyChanged: static (message, _, _) => message.RestartDuration());
    public static readonly BindableProperty<DrawingMessage, bool> PauseOnHoverProperty =
        BindableProperty<DrawingMessage, bool>.Create(nameof(PauseOnHover), true);
    public static readonly BindableProperty<DrawingMessage, double> TopProperty = Dimension(nameof(Top));
    public static readonly BindableProperty<DrawingMessage, double> StackSpacingProperty = Dimension(nameof(StackSpacing));
    public static readonly BindableProperty<DrawingMessage, double> ViewportMarginProperty = Dimension(nameof(ViewportMargin));
    private static BindableProperty<DrawingMessage, double> Dimension(string name) =>
        BindableProperty<DrawingMessage, double>.Create(name, 0d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsArrange);
    public MessageKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public TimeSpan Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public bool PauseOnHover { get => GetValue(PauseOnHoverProperty); set => SetValue(PauseOnHoverProperty, value); }
    public double Top { get => GetValue(TopProperty); set => SetValue(TopProperty, value); }
    public double StackSpacing { get => GetValue(StackSpacingProperty); set => SetValue(StackSpacingProperty, value); }
    public double ViewportMargin { get => GetValue(ViewportMarginProperty); set => SetValue(ViewportMarginProperty, value); }
    public string? Key { get; internal set; }
    public Task Completion => _completion.Task;
    public override string? StackGroup => "message";
    public override double StackGap => StackSpacing;
    private TaskCompletionSource<bool> _completion = NewCompletion();
    private IDisposable? _timeout;
    private TimeSpan _elapsed;
    private uint _naturalRevision;
    private double _naturalWidth;
    private bool _hasNaturalWidth;
    private static TaskCompletionSource<bool> NewCompletion() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    public DrawingMessage()
    {
        IsModal = false; IsLightDismissEnabled = false;
        Opened += (_, _) => { if (_completion.Task.IsCompleted) _completion = NewCompletion(); RestartDuration(); };
        Closing += (_, _) => StopTimeout();
        Closed += (_, _) => { StopTimeout(); _completion.TrySetResult(true); };
    }
    internal void RestartDuration()
    {
        StopTimeout(); _elapsed = TimeSpan.Zero;
        if (!IsOpen || Duration == TimeSpan.Zero || VisualRoot is not IDrawingFrameClock clock) return;
        _timeout = clock.SubscribeFrames(this, delta =>
        {
            if (PauseOnHover && (VisualRoot is IDrawingPointerPresence pointer && pointer.IsMouseOver(this) || DrawingFocus.IsFocusWithin(this))) return true;
            _elapsed += delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
            if (_elapsed < Duration) return true;
            Close(false); return false;
        }, () => _timeout = null);
    }
    private void StopTimeout() { var timeout = _timeout; _timeout = null; timeout?.Dispose(); }
    public override bool DismissFromKey(KeyEventArgs args) => false;
    public override Rect PlaceInViewport(Size viewport, double stackOffset)
    {
        var budget = Math.Max(0, viewport.Width - ViewportMargin * 2);
        if (!_hasNaturalWidth || _naturalRevision != MeasureRevision)
        {
            _naturalWidth = MeasureForPlacement(double.PositiveInfinity, double.PositiveInfinity).Width;
            _naturalRevision = MeasureRevision; _hasNaturalWidth = true;
        }
        var width = Math.Min(budget, _naturalWidth);
        var desired = MeasureForPlacement(width, double.PositiveInfinity);
        var height = Math.Min(viewport.Height, desired.Height);
        return new Rect((viewport.Width - width) / 2, Math.Min(Top + stackOffset, Math.Max(0, viewport.Height - height)), width, height);
    }
    protected override void OnDispose()
    {
        StopTimeout();
        try { base.OnDispose(); }
        finally { _completion.TrySetResult(true); }
    }
}
