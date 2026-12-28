using System;
using System.Collections.Generic;
using System.Globalization;

namespace MicroSugar.Mxui.Data;

/// <summary>Combines the values of a multi-binding's child bindings into one target value (standard XAML IMultiValueConverter).</summary>
public interface IMultiValueConverter
{
    object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture);
}
