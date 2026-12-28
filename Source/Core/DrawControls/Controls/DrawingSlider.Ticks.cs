using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Where a slider draws its tick marks (standard TickPlacement).</summary>
public enum TickPlacement { None, TopLeft, BottomRight, Outside }

// Standard Slider.Ticks / TickPlacement. Explicit Ticks replace the TickFrequency grid for snapping and drawing.
public partial class DrawingSlider
{
    public static readonly BindableProperty<DrawingSlider, DoubleCollection?> TicksProperty =
        BindableProperty<DrawingSlider, DoubleCollection?>.Create(nameof(Ticks), null, propertyChanged: static (s, _, _) => s.InvalidateTrack());
    public static readonly BindableProperty<DrawingSlider, TickPlacement> TickPlacementProperty =
        BindableProperty<DrawingSlider, TickPlacement>.Create(nameof(TickPlacement), TickPlacement.None, propertyChanged: static (s, _, _) => s.InvalidateTrack());
    /// <summary>Explicit tick values (within Minimum..Maximum); when set, snapping and tick marks use them instead of TickFrequency.</summary>
    public DoubleCollection? Ticks { get => GetValue(TicksProperty); set => SetValue(TicksProperty, value); }
    /// <summary>Where tick marks are drawn; None draws no marks.</summary>
    public TickPlacement TickPlacement { get => GetValue(TickPlacementProperty); set => SetValue(TickPlacementProperty, value); }

    /// <summary>The tick values to draw / snap to: explicit Ticks, else the TickFrequency grid (capped), within the range.</summary>
    public IReadOnlyList<double> TickValues()
    {
        var result = new List<double>();
        if (Ticks is { Count: > 0 } ticks)
        {
            foreach (var tick in ticks) if (Finite(tick) && tick >= Minimum && tick <= Maximum) result.Add(tick);
            result.Sort();
            return result;
        }
        if (!(TickFrequency > 0) || !Finite(Maximum - Minimum)) return result;
        var count = (Maximum - Minimum) / TickFrequency;
        if (!Finite(count) || count > 1000) return result;
        for (var i = 0; i <= Math.Floor(count + 1e-9); i++) result.Add(Minimum + i * TickFrequency);
        if (result.Count == 0 || result[^1] < Maximum) result.Add(Maximum);
        return result;
    }

    private bool HasExplicitTicks => Ticks is { Count: > 0 };

    /// <summary>Nearest explicit tick (Minimum and Maximum stay reachable).</summary>
    private double SnapToExplicitTick(double value)
    {
        var best = Minimum; var distance = Math.Abs(value - Minimum);
        foreach (var tick in TickValues().Append(Maximum))
            if (Math.Abs(value - tick) < distance) { best = tick; distance = Math.Abs(value - tick); }
        return best;
    }

    /// <summary>The next explicit tick (or range end) from <paramref name="value"/> in <paramref name="direction"/>.</summary>
    private double StepExplicitTick(double value, int direction)
    {
        var stops = TickValues().Prepend(Minimum).Append(Maximum).Distinct().OrderBy(v => v).ToList();
        if (direction > 0) { foreach (var stop in stops) if (stop > value + 1e-9) return stop; return Maximum; }
        for (var i = stops.Count - 1; i >= 0; i--) if (stops[i] < value - 1e-9) return stops[i];
        return Minimum;
    }

    private void InvalidateTrack()
    {
        InvalidateVisual();
        foreach (var child in Children) child.InvalidateVisual();
    }
}
