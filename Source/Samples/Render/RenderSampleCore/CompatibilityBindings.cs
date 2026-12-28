using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Sample-only typed source demonstrating an intermediate object replacement.</summary>
public sealed class CompatibilityCaptionButton : DrawingButton
{
    private CompatibilityCaption _caption = new();
    public CompatibilityCaption Caption
    {
        get => _caption;
        set => SetProperty(ref _caption, value ?? throw new ArgumentNullException(nameof(value)));
    }
}

public interface ICompatibilityCaption
{
    string Text { get; set; }
}

public class CompatibilityCaption : INotifyPropertyChanged, ICompatibilityCaption
{
    private string _text = "Change the excluded class to replace this source.";
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class CompatibilityFeaturedCaption : CompatibilityCaption { }
public sealed class CompatibilityApplicationCaption { public string Text { get; set; } = "Application template"; }
public sealed class CompatibilityNativeCaption { public string Text { get; set; } = "Window template"; }

/// <summary>Uses the common converter contract, shared by native and drawing bindings.</summary>
public sealed class CompatibilityCaptionConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => (parameter as string ?? "") + System.Convert.ToString(value, culture);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("This display converter is OneWay only.");
}

/// <summary>The static-method converter syntax remains a reflection-free Mxui extension.</summary>
public static class CompatibilityConverters
{
    public static Thickness ScalePadding(Thickness padding, double factor)
        => new(padding.Left * factor, padding.Top * factor, padding.Right * factor, padding.Bottom * factor);
}
