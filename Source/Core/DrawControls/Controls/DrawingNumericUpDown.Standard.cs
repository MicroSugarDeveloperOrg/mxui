using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Raised after a spin (button, arrow key or wheel) changed the value.</summary>
public sealed class NumericSpinEventArgs(bool isIncrease) : EventArgs { public bool IsIncrease { get; } = isIncrease; }

// Standard NumericUpDown members: AllowSpin turns spinning off without hiding the spinner; Spinned reports spins.
public partial class DrawingNumericUpDown
{
    public static readonly BindableProperty<DrawingNumericUpDown, bool> AllowSpinProperty =
        BindableProperty<DrawingNumericUpDown, bool>.Create(nameof(AllowSpin), true, propertyChanged: static (box, _, _) => box.UpdateParts());
    public bool AllowSpin { get => GetValue(AllowSpinProperty); set => SetValue(AllowSpinProperty, value); }
    public event EventHandler<NumericSpinEventArgs>? Spinned;
    private void RaiseSpinned(int direction) => Spinned?.Invoke(this, new NumericSpinEventArgs(direction > 0));
}

// Standard NumericUpDown text members: ParsingNumberStyle / NumberFormat drive parsing and formatting (NumberFormat
// overrides the culture's number format), ClipValueToMinMax=false rejects typed values outside Minimum..Maximum instead
// of clipping them (spinning and code still clip), TextAlignment aligns the editor text.
public partial class DrawingNumericUpDown
{
    public static readonly BindableProperty<DrawingNumericUpDown, System.Globalization.NumberStyles> ParsingNumberStyleProperty =
        BindableProperty<DrawingNumericUpDown, System.Globalization.NumberStyles>.Create(nameof(ParsingNumberStyle),
            System.Globalization.NumberStyles.Number | System.Globalization.NumberStyles.AllowExponent, propertyChanged: static (box, _, _) => box.UpdateParts());
    public static readonly BindableProperty<DrawingNumericUpDown, System.Globalization.NumberFormatInfo?> NumberFormatProperty =
        BindableProperty<DrawingNumericUpDown, System.Globalization.NumberFormatInfo?>.Create(nameof(NumberFormat), null, propertyChanged: static (box, _, _) => box.RefreshText());
    public static readonly BindableProperty<DrawingNumericUpDown, bool> ClipValueToMinMaxProperty =
        BindableProperty<DrawingNumericUpDown, bool>.Create(nameof(ClipValueToMinMax), true);
    public static readonly BindableProperty<DrawingNumericUpDown, TextLayoutAlignment> TextAlignmentProperty =
        BindableProperty<DrawingNumericUpDown, TextLayoutAlignment>.Create(nameof(TextAlignment), TextLayoutAlignment.Start, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Number styles accepted when parsing typed text (default Number | AllowExponent).</summary>
    public System.Globalization.NumberStyles ParsingNumberStyle { get => GetValue(ParsingNumberStyleProperty); set => SetValue(ParsingNumberStyleProperty, value); }
    /// <summary>Number format for parsing and display; null uses the culture (CultureName / current culture).</summary>
    public System.Globalization.NumberFormatInfo? NumberFormat { get => GetValue(NumberFormatProperty); set => SetValue(NumberFormatProperty, value); }
    /// <summary>True (default) clips typed values to Minimum..Maximum; false marks them invalid instead.</summary>
    public bool ClipValueToMinMax { get => GetValue(ClipValueToMinMaxProperty); set => SetValue(ClipValueToMinMaxProperty, value); }
    /// <summary>Alignment of the text in the editor.</summary>
    public TextLayoutAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }

    private IFormatProvider NumberProvider => NumberFormat ?? (IFormatProvider)Culture;
}
