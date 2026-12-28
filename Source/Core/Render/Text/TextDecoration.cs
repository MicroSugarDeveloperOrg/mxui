using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Unit of a text decoration's thickness or offset (standard TextDecorationUnit).</summary>
public enum TextDecorationUnit
{
    /// <summary>Multiples of the font's recommended line thickness.</summary>
    FontRecommended,
    /// <summary>Multiples of the font size (em).</summary>
    FontRenderingEmSize,
    /// <summary>Device-independent pixels.</summary>
    Pixel
}

/// <summary>One styled decoration line (standard TextDecoration): where it sits, its brush, thickness, offset and dashes.
/// A null Stroke draws with the text's foreground. Changes raise <see cref="Changed"/>.</summary>
public sealed class TextDecoration : BindableObject
{
    public static readonly BindableProperty<TextDecoration, TextDecorationKind> LocationProperty =
        BindableProperty<TextDecoration, TextDecorationKind>.Create(nameof(Location), TextDecorationKind.Underline,
            validateValue: static (_, value) => value is TextDecorationKind.Underline or TextDecorationKind.Strikethrough or
                TextDecorationKind.Overline or TextDecorationKind.Baseline);
    public static readonly BindableProperty<TextDecoration, Brush?> StrokeProperty =
        BindableProperty<TextDecoration, Brush?>.Create(nameof(Stroke), null);
    public static readonly BindableProperty<TextDecoration, double> StrokeThicknessProperty =
        BindableProperty<TextDecoration, double>.Create(nameof(StrokeThickness), 1d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value));
    public static readonly BindableProperty<TextDecoration, TextDecorationUnit> StrokeThicknessUnitProperty =
        BindableProperty<TextDecoration, TextDecorationUnit>.Create(nameof(StrokeThicknessUnit), TextDecorationUnit.FontRecommended,
            validateValue: static (_, value) => value is >= TextDecorationUnit.FontRecommended and <= TextDecorationUnit.Pixel);
    public static readonly BindableProperty<TextDecoration, double> StrokeOffsetProperty =
        BindableProperty<TextDecoration, double>.Create(nameof(StrokeOffset), 0d, validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value));
    public static readonly BindableProperty<TextDecoration, TextDecorationUnit> StrokeOffsetUnitProperty =
        BindableProperty<TextDecoration, TextDecorationUnit>.Create(nameof(StrokeOffsetUnit), TextDecorationUnit.FontRecommended,
            validateValue: static (_, value) => value is >= TextDecorationUnit.FontRecommended and <= TextDecorationUnit.Pixel);
    /// <summary>Dash and gap lengths in multiples of the line thickness (pen semantics); null or empty draws a solid line.</summary>
    public static readonly BindableProperty<TextDecoration, DoubleCollection?> StrokeDashArrayProperty =
        BindableProperty<TextDecoration, DoubleCollection?>.Create(nameof(StrokeDashArray), null,
            validateValue: static (_, value) => value is null || value.All(length => length >= 0 && !double.IsInfinity(length)));
    public static readonly BindableProperty<TextDecoration, double> StrokeDashOffsetProperty =
        BindableProperty<TextDecoration, double>.Create(nameof(StrokeDashOffset), 0d, validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value));
    /// <summary>End caps of the line and of each dash: Square and Round extend them by half the thickness.</summary>
    public static readonly BindableProperty<TextDecoration, DrawingLineCap> StrokeLineCapProperty =
        BindableProperty<TextDecoration, DrawingLineCap>.Create(nameof(StrokeLineCap), DrawingLineCap.Flat,
            validateValue: static (_, value) => value is >= DrawingLineCap.Flat and <= DrawingLineCap.Square);

    public TextDecorationKind Location { get => GetValue(LocationProperty); set => SetValue(LocationProperty, value); }
    public Brush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public TextDecorationUnit StrokeThicknessUnit { get => GetValue(StrokeThicknessUnitProperty); set => SetValue(StrokeThicknessUnitProperty, value); }
    public double StrokeOffset { get => GetValue(StrokeOffsetProperty); set => SetValue(StrokeOffsetProperty, value); }
    public TextDecorationUnit StrokeOffsetUnit { get => GetValue(StrokeOffsetUnitProperty); set => SetValue(StrokeOffsetUnitProperty, value); }
    public DoubleCollection? StrokeDashArray { get => GetValue(StrokeDashArrayProperty); set => SetValue(StrokeDashArrayProperty, value); }
    public double StrokeDashOffset { get => GetValue(StrokeDashOffsetProperty); set => SetValue(StrokeDashOffsetProperty, value); }
    public DrawingLineCap StrokeLineCap { get => GetValue(StrokeLineCapProperty); set => SetValue(StrokeLineCapProperty, value); }

    public event EventHandler? Changed;
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The length a value in <paramref name="unit"/> stands for, given the font size and its recommended line thickness.</summary>
    public static double Resolve(double value, TextDecorationUnit unit, double fontSize)
        => unit switch
        {
            TextDecorationUnit.Pixel => value,
            TextDecorationUnit.FontRenderingEmSize => value * fontSize,
            _ => value * RecommendedThickness(fontSize)
        };
    /// <summary>The recommended decoration thickness for a font size (what plain TextDecorations draw with).</summary>
    public static double RecommendedThickness(double fontSize) => Math.Max(1, Math.Round(fontSize / 14));
}

/// <summary>Styled decorations of a text (standard TextDecorationCollection). Changes to the list or to any decoration raise
/// <see cref="Changed"/>.</summary>
public sealed class TextDecorationCollection : Collection<TextDecoration>
{
    public TextDecorationCollection() { }
    public TextDecorationCollection(IEnumerable<TextDecoration> decorations) { foreach (var decoration in decorations) Add(decoration); }
    public event EventHandler? Changed;
    private void ItemChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
    protected override void InsertItem(int index, TextDecoration item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); base.InsertItem(index, item); item.Changed += ItemChanged; Changed?.Invoke(this, EventArgs.Empty); }
    protected override void SetItem(int index, TextDecoration item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        this[index].Changed -= ItemChanged; base.SetItem(index, item); item.Changed += ItemChanged; Changed?.Invoke(this, EventArgs.Empty);
    }
    protected override void RemoveItem(int index) { this[index].Changed -= ItemChanged; base.RemoveItem(index); Changed?.Invoke(this, EventArgs.Empty); }
    protected override void ClearItems() { foreach (var item in this) item.Changed -= ItemChanged; base.ClearItems(); Changed?.Invoke(this, EventArgs.Empty); }
}

/// <summary>Standard TextDecorations: a new single-line collection per location (edit it freely).</summary>
public static class TextDecorations
{
    public static TextDecorationCollection Underline => Single(TextDecorationKind.Underline);
    public static TextDecorationCollection Strikethrough => Single(TextDecorationKind.Strikethrough);
    public static TextDecorationCollection Overline => Single(TextDecorationKind.Overline);
    public static TextDecorationCollection Baseline => Single(TextDecorationKind.Baseline);
    private static TextDecorationCollection Single(TextDecorationKind location) => new() { new TextDecoration { Location = location } };
}
