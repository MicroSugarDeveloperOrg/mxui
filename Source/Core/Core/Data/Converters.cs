using System;
using System.Globalization;

namespace MicroSugar.Mxui.Data;

/// <summary>取反布尔转换器（true ↔ false）。</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : value;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : value;
}

/// <summary> null/false → false，其它 → true。</summary>
public sealed class ObjectToBooleanConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is not null && !(value is bool b && b == false);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true;
}

/// <summary>把任意值转为字符串（ToString），反向用 default(T)。</summary>
public sealed class ObjectToStringConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value?.ToString() ?? string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string s && s.Length > 0 ? s : null;
}

/// <summary>把 bool 转为 Visibility：true→Visible，false→Collapsed。可反向。</summary>
public sealed class BooleanToVisibilityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && b;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true;
}

/// <summary>把数值乘以 parameter（或 1.0）——常用于缩放或尺寸换算。</summary>
public sealed class MultiplyConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null) return null;
        var factor = parameter is double d ? d : 1.0;
        return value switch
        {
            double v => v * factor,
            float v  => v * factor,
            int v    => v * factor,
            long v   => v * factor,
            _ => value
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null) return null;
        var divisor = parameter is double d2 ? d2 : 1.0;
        if (divisor == 0) return value;
        return value switch
        {
            double v => v / divisor,
            float v  => v / divisor,
            int v    => (int)(v / divisor),
            long v   => (long)(v / divisor),
            _ => value
        };
    }
}

/// <summary>字符串格式化：value.ToString(parameter as string)。</summary>
public sealed class StringFormatConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var format = parameter as string;
        var ci = culture ?? CultureInfo.CurrentUICulture;
        return string.IsNullOrEmpty(format)
            ? value?.ToString()
            : string.Format(ci, format, value);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value;
}