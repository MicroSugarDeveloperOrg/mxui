using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Optional template converter from logical depth to a leading margin.</summary>
public sealed class DrawingTreeDataGridIndentConverter : IValueConverter
{
    public static DrawingTreeDataGridIndentConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int indent ? new Thickness(indent * 20d, 0, 0, 0) : Thickness.Zero;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException("Depth is supplied by the hierarchy.");
}
