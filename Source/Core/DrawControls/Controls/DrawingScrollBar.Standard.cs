using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a user interaction moved a scroll bar (standard ScrollEventType).</summary>
public enum ScrollEventType { EndScroll, LargeDecrement, LargeIncrement, SmallDecrement, SmallIncrement, ThumbTrack }

/// <summary>A user interaction moved a scroll bar to <see cref="NewValue"/> (standard ScrollEventArgs).</summary>
public sealed class ScrollEventArgs(ScrollEventType scrollEventType, double newValue) : EventArgs
{
    public ScrollEventType ScrollEventType { get; } = scrollEventType;
    public double NewValue { get; } = newValue;
}

// Standard ScrollBar members: Scroll (user interactions only: arrows SmallIncrement / SmallDecrement, track clicks and
// paging keys LargeIncrement / LargeDecrement, thumb dragging ThumbTrack then EndScroll), IsExpanded (the presenter's
// expanded display) and ShowDelay / HideDelay (how long the presenter waits before expanding / collapsing; Mxui's
// default is no delay).
public partial class DrawingScrollBar
{
    private static readonly BindablePropertyKey<DrawingScrollBar, bool> IsExpandedKey = BindableProperty<DrawingScrollBar, bool>.CreateReadOnly(nameof(IsExpanded), false);
    public static readonly BindableProperty<DrawingScrollBar, bool> IsExpandedProperty = IsExpandedKey.BindableProperty;
    public static readonly BindableProperty<DrawingScrollBar, TimeSpan> ShowDelayProperty =
        BindableProperty<DrawingScrollBar, TimeSpan>.Create(nameof(ShowDelay), TimeSpan.Zero, validateValue: static (_, v) => v >= TimeSpan.Zero);
    public static readonly BindableProperty<DrawingScrollBar, TimeSpan> HideDelayProperty =
        BindableProperty<DrawingScrollBar, TimeSpan>.Create(nameof(HideDelay), TimeSpan.Zero, validateValue: static (_, v) => v >= TimeSpan.Zero);
    /// <summary>The auto-hiding presenter is showing the full (expanded) bar.</summary>
    public bool IsExpanded => GetValue(IsExpandedProperty);
    /// <summary>Delay before an auto-hiding bar expands (default none).</summary>
    public TimeSpan ShowDelay { get => GetValue(ShowDelayProperty); set => SetValue(ShowDelayProperty, value); }
    /// <summary>Delay before an expanded auto-hiding bar collapses again (default none).</summary>
    public TimeSpan HideDelay { get => GetValue(HideDelayProperty); set => SetValue(HideDelayProperty, value); }
    /// <summary>Raised when a user interaction changes the value, and with EndScroll when a thumb drag ends.</summary>
    public event EventHandler<ScrollEventArgs>? Scroll;

    internal void SetExpanded(bool expanded) { if (!IsDisposed && IsExpanded != expanded) SetValue(IsExpandedKey, expanded); }

    private enum ScrollInteraction { None, Small, Page, Key, Drag }
    private ScrollInteraction _interaction;
    private ScrollInteraction BeginInteraction(ScrollInteraction interaction) { var previous = _interaction; if (previous == ScrollInteraction.None) _interaction = interaction; return previous; }
    private void EndInteraction() { if (!IsDragging) _interaction = ScrollInteraction.None; }

    private void RaiseScroll(double from, double to)
    {
        if (Scroll is not { } handler || from == to) return;
        var interaction = IsDragging ? ScrollInteraction.Drag : _interaction;
        if (interaction == ScrollInteraction.None) return; // programmatic value changes are not scroll interactions
        var increase = to > from;
        var type = interaction switch
        {
            ScrollInteraction.Drag => ScrollEventType.ThumbTrack,
            ScrollInteraction.Small => increase ? ScrollEventType.SmallIncrement : ScrollEventType.SmallDecrement,
            _ when interaction == ScrollInteraction.Key && Math.Abs(to - from) <= SmallChange + 1e-9 => increase ? ScrollEventType.SmallIncrement : ScrollEventType.SmallDecrement,
            _ => increase ? ScrollEventType.LargeIncrement : ScrollEventType.LargeDecrement,
        };
        handler(this, new ScrollEventArgs(type, to));
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        BeginInteraction(ScrollInteraction.Key);
        try { base.OnKeyDown(e); } finally { EndInteraction(); }
    }
    public override void OnPointerMoved(PointerEventArgs? e = null)
    {
        if (IsDragging) _interaction = ScrollInteraction.Drag;
        base.OnPointerMoved(e);
    }
    public override void OnPointerReleased(PointerEventArgs? e = null)
    {
        var dragging = IsDragging;
        if (dragging) _interaction = ScrollInteraction.Drag;
        try { base.OnPointerReleased(e); }
        finally
        {
            if (dragging && !IsDragging) { _interaction = ScrollInteraction.None; Scroll?.Invoke(this, new ScrollEventArgs(ScrollEventType.EndScroll, Value)); }
        }
    }
}
