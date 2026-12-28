using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MicroSugar.Mxui.Data;

/// <summary>Standard XAML boolean converters (<c>{x:Static BoolConverters.Not}</c>).</summary>
public static class BoolConverters
{
    /// <summary>True when every value is <c>true</c>.</summary>
    public static readonly IMultiValueConverter And = new MultiConverter(values => values.All(value => value is true));
    /// <summary>True when any value is <c>true</c>.</summary>
    public static readonly IMultiValueConverter Or = new MultiConverter(values => values.Any(value => value is true));
    /// <summary>Inverts a boolean (two-way).</summary>
    public static readonly IValueConverter Not = new FuncConverter(value => value is bool flag ? !flag : (object?)null,
        value => value is bool flag ? !flag : (object?)null);

    private sealed class MultiConverter(Func<IList<object?>, bool> test) : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) => test(values);
    }
}

/// <summary>Standard XAML object converters (<c>{x:Static ObjectConverters.IsNotNull}</c>).</summary>
public static class ObjectConverters
{
    public static readonly IValueConverter IsNull = new FuncConverter(value => value is null);
    public static readonly IValueConverter IsNotNull = new FuncConverter(value => value is not null);
    /// <summary>True when the value equals the ConverterParameter.</summary>
    public static readonly IValueConverter Equal = new ParameterConverter((value, parameter) => Equals(value, parameter));
    /// <summary>True when the value differs from the ConverterParameter.</summary>
    public static readonly IValueConverter NotEqual = new ParameterConverter((value, parameter) => !Equals(value, parameter));

    private sealed class ParameterConverter(Func<object?, object?, bool> test) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => test(value, parameter);
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
    }
}

/// <summary>Standard XAML string converters (<c>{x:Static StringConverters.IsNotNullOrEmpty}</c>).</summary>
public static class StringConverters
{
    public static readonly IValueConverter IsNullOrEmpty = new FuncConverter(value => value is null || value is string { Length: 0 });
    public static readonly IValueConverter IsNotNullOrEmpty = new FuncConverter(value => value is string { Length: > 0 });
}

/// <summary>A one-way (or explicitly two-way) converter from delegates; ConvertBack yields null when none is given.</summary>
internal sealed class FuncConverter(Func<object?, object?> convert, Func<object?, object?>? convertBack = null) : IValueConverter
{
    public FuncConverter(Func<object?, bool> test) : this(value => (object?)test(value)) { }
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => convert(value);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => convertBack?.Invoke(value);
}
