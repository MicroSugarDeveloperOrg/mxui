using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Shared scroll-input policy; independent of scrollbar templates and visibility.</summary>
internal static class DrawingScrollWheel
{
    internal static bool TryGetDeltas(PointerEventArgs pointer, out double horizontal, out double vertical)
    {
        horizontal = pointer.DeltaX ?? 0;
        vertical = pointer.DeltaY ?? 0;
        if (!Finite(horizontal) || !Finite(vertical)) return false;
        if ((pointer.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Shift)) != 0)
        {
            horizontal += vertical;
            vertical = 0;
        }
        return Finite(horizontal);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>Turns wheel input into steps for controls that move by steps, such as a number box. A notch is one step.
/// Distances, and the fractions of a high-resolution wheel, are collected until they make up a notch.</summary>
internal struct DrawingWheelSteps
{
    private const double Notch = 120;
    // Browsers report a mouse wheel as a distance too, 100 pixels for one notch, so that much has to be a step.
    private const double Distance = 100;
    // A wheel whose system reports less than a whole notch per click still moves by one step per click (macOS lines).
    private const double Click = 40;
    private double _rest;

    internal int Add(PointerEventArgs? pointer)
    {
        if (pointer?.DeltaY is not double delta || delta == 0 || double.IsNaN(delta) || double.IsInfinity(delta)) return 0;
        if (!pointer.IsPreciseWheel && Math.Abs(delta) >= Click)
        {
            _rest = 0;
            return Math.Sign(delta) * (int)Math.Min(100, Math.Max(1, Math.Round(Math.Abs(delta) / Notch, MidpointRounding.AwayFromZero)));
        }
        if (Math.Sign(delta) != Math.Sign(_rest)) _rest = 0;
        _rest += delta;
        var size = pointer.IsPreciseWheel ? Distance : Notch;
        var steps = (int)Math.Max(-100, Math.Min(100, Math.Truncate(_rest / size)));
        _rest -= steps * size;
        return steps;
    }
}
