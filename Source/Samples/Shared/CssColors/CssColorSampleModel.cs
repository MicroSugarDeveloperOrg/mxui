using System.ComponentModel;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.SampleCssColors;

/// <summary>Ordinary application model; invalid text preserves the last usable color.</summary>
public sealed class CssColorSampleModel : INotifyPropertyChanged
{
    private string _text = "oklch(65% .15 270)";
    private Color _color = Color.ParseCss("oklch(65% .15 270)");
    private bool _valid = true;
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            _valid = Color.TryParseCss(value, out var parsed);
            if (_valid) _color = parsed;
            PropertyChanged?.Invoke(this, new(nameof(Text)));
            PropertyChanged?.Invoke(this, new(nameof(Ink)));
            PropertyChanged?.Invoke(this, new(nameof(Status)));
        }
    }
    public Brush Ink => new SolidColorBrush(_color);
    public string Status => _valid ? "sRGB8: " + _color.ToCss() : "颜色无效，保留上一颜色";
    public event PropertyChangedEventHandler? PropertyChanged;
}
