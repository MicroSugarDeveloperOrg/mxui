using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Side of a <see cref="DrawingTickBar"/> relative to its track (standard TickBarPlacement); Top / Bottom bars
/// run horizontally, Left / Right bars vertically.</summary>
public enum TickBarPlacement { Left, Top, Right, Bottom }

/// <summary>
/// Standard TickBar: tick lines across the bar for explicit <see cref="Ticks"/> or every <see cref="TickFrequency"/>
/// between <see cref="Minimum"/> and <see cref="Maximum"/> (both ends included), inset by half of
/// <see cref="ReservedSpace"/> at each end so the lines meet the thumb centers. Template authors bind the range
/// properties to the slider (TemplateBinding). Visual only.
/// </summary>
public class DrawingTickBar : DrawingControl
{
    public static readonly BindableProperty<DrawingTickBar, Brush?> FillProperty =
        BindableProperty<DrawingTickBar, Brush?>.Create(nameof(Fill), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTickBar, double> MinimumProperty = Number(nameof(Minimum), 0);
    public static readonly BindableProperty<DrawingTickBar, double> MaximumProperty = Number(nameof(Maximum), 0);
    public static readonly BindableProperty<DrawingTickBar, double> TickFrequencyProperty = Number(nameof(TickFrequency), 0);
    public static readonly BindableProperty<DrawingTickBar, DoubleCollection?> TicksProperty =
        BindableProperty<DrawingTickBar, DoubleCollection?>.Create(nameof(Ticks), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTickBar, TickBarPlacement> PlacementProperty =
        BindableProperty<DrawingTickBar, TickBarPlacement>.Create(nameof(Placement), TickBarPlacement.Left, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTickBar, Rect> ReservedSpaceProperty =
        BindableProperty<DrawingTickBar, Rect>.Create(nameof(ReservedSpace), Rect.Zero, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTickBar, bool> IsDirectionReversedProperty =
        BindableProperty<DrawingTickBar, bool>.Create(nameof(IsDirectionReversed), false, options: BindablePropertyOptions.AffectsRender);
    private static BindableProperty<DrawingTickBar, double> Number(string name, double value)
        => BindableProperty<DrawingTickBar, double>.Create(name, value, validateValue: static (_, v) => !double.IsNaN(v) && !double.IsInfinity(v),
            options: BindablePropertyOptions.AffectsRender);

    public Brush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double TickFrequency { get => GetValue(TickFrequencyProperty); set => SetValue(TickFrequencyProperty, value); }
    public DoubleCollection? Ticks { get => GetValue(TicksProperty); set => SetValue(TicksProperty, value); }
    public TickBarPlacement Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }
    /// <summary>Space reserved for the thumb; half of its width (height when vertical) is left free at each end.</summary>
    public Rect ReservedSpace { get => GetValue(ReservedSpaceProperty); set => SetValue(ReservedSpaceProperty, value); }
    public bool IsDirectionReversed { get => GetValue(IsDirectionReversedProperty); set => SetValue(IsDirectionReversedProperty, value); }

    public DrawingTickBar() => IsHitTestVisible = false;
    protected override bool DrawOwnBackground => false;

    /// <summary>The tick values drawn: explicit Ticks within the range, else the TickFrequency grid (capped at 1000), with both ends.</summary>
    public IReadOnlyList<double> TickValues()
    {
        var result = new List<double>();
        double minimum = Minimum, maximum = Maximum;
        if (!(maximum > minimum)) return result;
        result.Add(minimum);
        if (Ticks is { Count: > 0 } ticks)
            foreach (var tick in ticks) { if (tick > minimum && tick < maximum) result.Add(tick); }
        else if (TickFrequency > 0 && (maximum - minimum) / TickFrequency <= 1000)
            for (var value = minimum + TickFrequency; value < maximum - 1e-9; value += TickFrequency) result.Add(value);
        result.Add(maximum);
        result.Sort();
        return result;
    }

    protected override void OnDraw(IDrawingContext context)
    {
        if (Fill is not { } brush) return;
        var horizontal = Placement is TickBarPlacement.Top or TickBarPlacement.Bottom;
        double length = horizontal ? LayoutRect.Width : LayoutRect.Height, cross = horizontal ? LayoutRect.Height : LayoutRect.Width;
        var reserved = Math.Max(0, horizontal ? ReservedSpace.Width : ReservedSpace.Height);
        var start = reserved / 2; var extent = Math.Max(0, length - reserved);
        if (cross <= 0 || extent <= 0) return;
        // Vertical bars run from the bottom (minimum) up unless reversed, like a vertical slider.
        var reversed = IsDirectionReversed ^ !horizontal;
        foreach (var value in TickValues())
        {
            var fraction = (value - Minimum) / (Maximum - Minimum);
            var position = start + (reversed ? 1 - fraction : fraction) * extent;
            var line = horizontal ? new Rect(position - .5, 0, 1, cross) : new Rect(0, position - .5, cross, 1);
            DrawingBrushPainter.FillRoundedRectangle(context, line, CornerRadius.Zero, brush);
        }
    }
}
