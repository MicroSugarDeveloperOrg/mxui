using System;
using System.Globalization;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 值转换器接口，在绑定路径上对值进行双向转换。
/// </summary>
public interface IValueConverter
{
    object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture);
    object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture);
}