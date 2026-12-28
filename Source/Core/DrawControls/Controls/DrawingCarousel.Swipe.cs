using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard Carousel.IsSwipeEnabled / IsSwiping on Mxui's swipe recognizer (DrawingGestures): a swipe along the carousel's
// orientation past 15% of its extent (at least 24 px) moves to the next (against the reading direction) or previous item.
public partial class DrawingCarousel
{
    public static readonly BindableProperty<DrawingCarousel, bool> IsSwipeEnabledProperty =
        BindableProperty<DrawingCarousel, bool>.Create(nameof(IsSwipeEnabled), false, propertyChanged: static (carousel, _, _) => carousel.ApplySwipe());
    private static readonly BindablePropertyKey<DrawingCarousel, bool> IsSwipingKey = BindableProperty<DrawingCarousel, bool>.CreateReadOnly(nameof(IsSwiping), false);
    public static readonly BindableProperty<DrawingCarousel, bool> IsSwipingProperty = IsSwipingKey.BindableProperty;
    /// <summary>Touch / pen swipes along the orientation change the item.</summary>
    public bool IsSwipeEnabled { get => GetValue(IsSwipeEnabledProperty); set => SetValue(IsSwipeEnabledProperty, value); }
    /// <summary>True while a swipe is in progress.</summary>
    public bool IsSwiping => GetValue(IsSwipingProperty);

    private readonly object _swipeProvider = new();
    private bool _swipeHooked;
    private double _swipeDistance;

    private void ApplySwipe()
    {
        if (IsDisposed) return;
        if (IsSwipeEnabled)
        {
            SetValueFromProvider(DrawingGestures.SwipeAxesProperty, Orientation == Orientation.Vertical ? SwipeAxes.Vertical : SwipeAxes.Horizontal,
                BindableValuePriority.Template, _swipeProvider);
            if (!_swipeHooked) { SwipeGesture += OnSwipe; SwipeGestureEnded += OnSwipeEnded; _swipeHooked = true; }
        }
        else
        {
            ClearValueFromProvider(DrawingGestures.SwipeAxesProperty, _swipeProvider);
            if (_swipeHooked) { SwipeGesture -= OnSwipe; SwipeGestureEnded -= OnSwipeEnded; _swipeHooked = false; }
            ResetSwipe();
        }
    }

    private void OnSwipe(object? sender, SwipeGestureEventArgs e)
    {
        if (!IsSwipeEnabled || !IsInputEnabled) return;
        _swipeDistance += Orientation == Orientation.Vertical ? e.Delta.Y : e.Delta.X;
        if (!IsSwiping) SetValue(IsSwipingKey, true);
        e.Handled = true;
    }

    private void OnSwipeEnded(object? sender, EventArgs e)
    {
        var distance = _swipeDistance; ResetSwipe();
        if (!IsSwipeEnabled || !IsInputEnabled || IsDisposed) return;
        var vertical = Orientation == Orientation.Vertical;
        var threshold = Math.Max(24, (vertical ? LayoutRect.Height : LayoutRect.Width) * .15);
        if (Math.Abs(distance) < threshold) return;
        // Moving the content against the reading direction reveals the next item.
        var forward = distance < 0 ^ (!vertical && DrawingFlowLayout.IsRightToLeft(this));
        if (forward) Next(); else Previous();
    }

    private void ResetSwipe() { _swipeDistance = 0; if (!IsDisposed && IsSwiping) SetValue(IsSwipingKey, false); }
}
