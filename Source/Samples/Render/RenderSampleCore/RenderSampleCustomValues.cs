using System.Collections.ObjectModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Markup;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Sample domain value: no symbol file, runtime reflection, or Core-specific value kind.</summary>
[XamlValue("sample-metric")]
public readonly record struct SampleMetric(int Amount)
{
    public static SampleMetric Parse(string text) => new(int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture));
}
[XamlValue("sample-meter-mode")]
public enum SampleMeterMode { Compact, Detailed }
[XamlCollection("sample-metrics")]
public sealed class SampleMetricCollection : ObservableCollection<SampleMetric> { }

[XamlValue("sample-range")]
public readonly record struct SampleRange
{
    public int Minimum { get; }
    public int Maximum { get; }
    [XamlConstructor]
    public SampleRange(int minimum, int maximum)
    {
        // Cross-field business rules remain the library's responsibility at creation time.
        if (minimum > maximum) throw new ArgumentException("Minimum must not exceed maximum.");
        Minimum = minimum; Maximum = maximum;
    }
}
[XamlValue("sample-label")]
public readonly record struct SampleLabel(string Text)
{
    [XamlConstructor]
    public static SampleLabel Create(string text, bool uppercase) => new(uppercase ? text.ToUpperInvariant() : text);
}

[XamlValue("sample-meter-layout")]
[method: XamlConstructor]
public readonly record struct SampleMeterLayout(Thickness Insets, GridLength Track, CornerRadius Corners);

[XamlValue("sample-text-appearance")]
public readonly record struct SampleTextAppearance(Brush? Foreground, FontFamily Family, FontWeight Weight, FontStyle Style)
{
    [XamlConstructor]
    public static SampleTextAppearance Create(Brush? foreground, FontFamily family, FontWeight weight, FontStyle style)
        => new(foreground, family, weight, style);
}

public sealed class DrawingSampleMeter : DrawingPanel
{
    private readonly DrawingTextBlock caption = new() { Width = 620, Height = 28 };
    public static readonly BindableProperty<DrawingSampleMeter, SampleMetric> SampleReadingProperty =
        BindableProperty<DrawingSampleMeter, SampleMetric>.Create(nameof(SampleReading), default,
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public static readonly BindableProperty<DrawingSampleMeter, SampleMeterMode> SampleModeProperty =
        BindableProperty<DrawingSampleMeter, SampleMeterMode>.Create(nameof(SampleMode), default,
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public static readonly BindableProperty<DrawingSampleMeter, SampleMetricCollection?> SamplePresetsProperty =
        BindableProperty<DrawingSampleMeter, SampleMetricCollection?>.Create(nameof(SamplePresets), null,
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public static readonly BindableProperty<DrawingSampleMeter, SampleRange> SampleRangeProperty =
        BindableProperty<DrawingSampleMeter, SampleRange>.Create(nameof(SampleRange), default,
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public static readonly BindableProperty<DrawingSampleMeter, SampleLabel> SampleLabelProperty =
        BindableProperty<DrawingSampleMeter, SampleLabel>.Create(nameof(SampleLabel), default,
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public static readonly BindableProperty<DrawingSampleMeter, SampleMeterLayout> SampleLayoutProperty =
        BindableProperty<DrawingSampleMeter, SampleMeterLayout>.Create(nameof(SampleLayout), default,
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public static readonly BindableProperty<DrawingSampleMeter, SampleTextAppearance> SampleAppearanceProperty =
        BindableProperty<DrawingSampleMeter, SampleTextAppearance>.Create(nameof(SampleAppearance),
            new(null, global::MicroSugar.Mxui.Typography.FontFamily.System,
                global::MicroSugar.Mxui.Typography.FontWeight.Normal, global::MicroSugar.Mxui.Typography.FontStyle.Normal),
            propertyChanged: static (meter, _, _) => meter.UpdateCaption());
    public SampleMetric SampleReading { get => GetValue(SampleReadingProperty); set => SetValue(SampleReadingProperty, value); }
    public SampleMeterMode SampleMode { get => GetValue(SampleModeProperty); set => SetValue(SampleModeProperty, value); }
    public SampleMetricCollection? SamplePresets { get => GetValue(SamplePresetsProperty); set => SetValue(SamplePresetsProperty, value); }
    public SampleRange SampleRange { get => GetValue(SampleRangeProperty); set => SetValue(SampleRangeProperty, value); }
    public SampleLabel SampleLabel { get => GetValue(SampleLabelProperty); set => SetValue(SampleLabelProperty, value); }
    public SampleMeterLayout SampleLayout { get => GetValue(SampleLayoutProperty); set => SetValue(SampleLayoutProperty, value); }
    public SampleTextAppearance SampleAppearance { get => GetValue(SampleAppearanceProperty); set => SetValue(SampleAppearanceProperty, value); }
    public DrawingSampleMeter() { Children.Add(caption); UpdateCaption(); }
    private void UpdateCaption()
    {
        caption.Margin = SampleLayout.Insets;
        caption.Foreground = SampleAppearance.Foreground;
        caption.FontFamily = SampleAppearance.Family;
        caption.FontWeight = SampleAppearance.Weight;
        caption.FontStyle = SampleAppearance.Style;
        caption.Text = SampleMode == SampleMeterMode.Detailed
            ? $"{SampleLabel.Text ?? "CLR"} [{SampleRange.Minimum}..{SampleRange.Maximum}]; reading: {SampleReading.Amount}; presets: {SamplePresets?.Count ?? 0}; track: {SampleLayout.Track}"
            : $"CLR metric: {SampleReading.Amount}";
    }
}

public sealed class RenderSampleMetricModel : System.ComponentModel.INotifyPropertyChanged
{
    private SampleMetric reading = new(7);
    public SampleMetric Reading
    {
        get => reading;
        set { reading = value; PropertyChanged?.Invoke(this, new(nameof(Reading))); }
    }
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public void Advance() => Reading = new(Reading.Amount + 1);
}
