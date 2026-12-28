using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard NumericUpDown.TextConverter (Convert value -> text, ConvertBack text -> number) and ButtonSpinnerLocation
// (forwarded to the PART_Spinner part).
public partial class DrawingNumericUpDown
{
    public static readonly BindableProperty<DrawingNumericUpDown, IValueConverter?> TextConverterProperty =
        BindableProperty<DrawingNumericUpDown, IValueConverter?>.Create(nameof(TextConverter), null, propertyChanged: static (box, _, _) => box.RefreshText());
    public static readonly BindableProperty<DrawingNumericUpDown, SpinnerLocation> ButtonSpinnerLocationProperty =
        BindableProperty<DrawingNumericUpDown, SpinnerLocation>.Create(nameof(ButtonSpinnerLocation), SpinnerLocation.Right, propertyChanged: static (box, _, _) => box.SynchronizeSpinner());
    /// <summary>Formats the value as text and parses typed text; without one FormatString and ParsingNumberStyle apply.</summary>
    public IValueConverter? TextConverter { get => GetValue(TextConverterProperty); set => SetValue(TextConverterProperty, value); }
    /// <summary>Side of the spin buttons in templates with a PART_Spinner.</summary>
    public SpinnerLocation ButtonSpinnerLocation { get => GetValue(ButtonSpinnerLocationProperty); set => SetValue(ButtonSpinnerLocationProperty, value); }

    private string FormatText(decimal? value)
        => TextConverter is { } converter && converter.Convert(value, typeof(string), null, System.Globalization.CultureInfo.CurrentCulture) is string text
            ? text : value?.ToString(EffectiveFormat, NumberProvider) ?? "";

    private bool TryParseText(string text, out decimal value)
    {
        value = 0;
        if (TextConverter is not { } converter) return decimal.TryParse(text, ParsingNumberStyle, NumberProvider, out value);
        var result = converter.ConvertBack(text, typeof(decimal), null, System.Globalization.CultureInfo.CurrentCulture);
        if (result is decimal number) { value = number; return true; }
        if (result is not (double or float or int or long or short or byte or uint or ulong or ushort or sbyte)) return false;
        try { value = System.Convert.ToDecimal(result, System.Globalization.CultureInfo.InvariantCulture); return true; }
        catch (OverflowException) { return false; }
    }
}
