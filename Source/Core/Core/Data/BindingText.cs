using System;
using System.ComponentModel;
using System.Globalization;

namespace MicroSugar.Mxui.Data;

/// <summary>Implicit text conversion of compiled bindings whose target is a string property and whose source is not (standard
/// XAML behaviour: <c>Text="{Binding Count}"</c> on an int). Values format with the current culture; source-writing bindings
/// parse back with it, and a value that does not parse is reported as a validation error without updating the source.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BindingText
{
    private sealed class ConversionError(string message)
    {
        public string Message { get; } = message;
    }

    private const string RequiredMessage = "A value is required.";
    private const string SingleCharMessage = "Enter a single character.";

    public static string? Format(object? value) => value switch
    {
        null => null,
        string text => text,
        IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString()
    };

    public static object? ParseInteger(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? int.Parse(text, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.CurrentCulture) : null;
    public static object? ParseDouble(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? double.Parse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture) : null;
    public static object? ParseDecimal(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? decimal.Parse(text, NumberStyles.Number, CultureInfo.CurrentCulture) : null;
    public static object? ParseBoolean(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? bool.Parse(text) : null;
    public static object? ParseDateTime(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? DateTime.Parse(text, CultureInfo.CurrentCulture) : null;
    public static object? ParseTimeSpan(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? TimeSpan.Parse(text, CultureInfo.CurrentCulture) : null;
    public static object? ParseCharacter(object? value, bool nullable) =>
        Text(value, nullable) is { } text ? text.Length == 1 ? text[0] : throw new FormatException(SingleCharMessage) : null;

    /// <summary>Parses a built-in scalar target type without throwing on empty, malformed, or out-of-range input;
    /// callers check <see cref="TryGetConversionError"/> to record a validation error directly.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? TryConvertBack(object? value, TypeCode targetType, bool nullable)
    {
        if (!TryGetText(value, nullable, out var text, out var error))
            return error;
        if (text is null)
            return null;

        var culture = CultureInfo.CurrentCulture;
        const NumberStyles intStyles = NumberStyles.Integer | NumberStyles.AllowThousands;
        const NumberStyles floatStyles = NumberStyles.Float | NumberStyles.AllowThousands;

        return targetType switch
        {
            TypeCode.Int32 => int.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "an Int32", culture),
            TypeCode.Double => double.TryParse(text, floatStyles, culture, out var v) ? v : FormatError(text),
            TypeCode.Decimal => decimal.TryParse(text, NumberStyles.Number, culture, out var v) ? v : DecimalError(text, culture),
            TypeCode.Single => float.TryParse(text, floatStyles, culture, out var v) ? v : FormatError(text),
            TypeCode.Byte => byte.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "an unsigned byte", culture),
            TypeCode.SByte => sbyte.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "a signed byte", culture),
            TypeCode.Int16 => short.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "an Int16", culture),
            TypeCode.UInt16 => ushort.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "a UInt16", culture),
            TypeCode.UInt32 => uint.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "a UInt32", culture),
            TypeCode.Int64 => long.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "an Int64", culture),
            TypeCode.UInt64 => ulong.TryParse(text, intStyles, culture, out var v) ? v : NumericError(text, "a UInt64", culture),
            TypeCode.Boolean => bool.TryParse(text, out var v) ? v : new ConversionError($"String '{text}' was not recognized as a valid Boolean."),
            TypeCode.DateTime => DateTime.TryParse(text, culture, DateTimeStyles.None, out var v) ? v : new ConversionError($"String '{text}' was not recognized as a valid DateTime."),
            TypeCode.Char => text.Length == 1 ? text[0] : new ConversionError(SingleCharMessage),
            _ => FormatError(text)
        };
    }

    /// <summary>Parses a <see cref="TimeSpan"/> without throwing on empty or invalid input.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static object? TryConvertBackTimeSpan(object? value, bool nullable)
    {
        if (!TryGetText(value, nullable, out var text, out var error))
            return error;
        if (text is null)
            return null;
        return TimeSpan.TryParse(text, CultureInfo.CurrentCulture, out var v)
            ? v
            : new ConversionError($"String '{text}' was not recognized as a valid TimeSpan.");
    }

    /// <summary>Extracts the validation error message produced by <see cref="TryConvertBack"/> or <see cref="TryConvertBackTimeSpan"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool TryGetConversionError(object? value, out string message)
    {
        if (value is ConversionError error)
        {
            message = error.Message;
            return true;
        }
        message = string.Empty;
        return false;
    }

    private static bool TryGetText(object? value, bool nullable, out string? text, out object? error)
    {
        text = (value as string)?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            error = null;
            return true;
        }
        if (nullable)
        {
            text = null;
            error = null;
            return true;
        }
        text = null;
        error = new ConversionError(RequiredMessage);
        return false;
    }

    private static ConversionError FormatError(string text)
        => new($"The input string '{text}' was not in a correct format.");

    private static ConversionError NumericError(string text, string typeDescription, CultureInfo culture)
        => LooksLikeInteger(text, culture)
            ? new ConversionError($"Value was either too large or too small for {typeDescription}.")
            : FormatError(text);

    private static ConversionError DecimalError(string text, CultureInfo culture)
        => LooksLikeDecimal(text, culture)
            ? new ConversionError("Value was either too large or too small for a Decimal.")
            : FormatError(text);

    private static bool LooksLikeInteger(string text, CultureInfo culture)
    {
        var nfi = culture.NumberFormat;
        var s = text.AsSpan();
        if (s.StartsWith(nfi.NegativeSign.AsSpan(), StringComparison.Ordinal))
            s = s.Slice(nfi.NegativeSign.Length);
        else if (s.StartsWith(nfi.PositiveSign.AsSpan(), StringComparison.Ordinal))
            s = s.Slice(nfi.PositiveSign.Length);
        if (s.IsEmpty) return false;
        var grp = nfi.NumberGroupSeparator;
        var hasDigit = false;
        for (var i = 0; i < s.Length;)
        {
            if (s[i] >= '0' && s[i] <= '9')
            {
                hasDigit = true;
                i++;
            }
            else if (!string.IsNullOrEmpty(grp) && s.Slice(i).StartsWith(grp.AsSpan(), StringComparison.Ordinal))
            {
                i += grp.Length;
            }
            else return false;
        }
        return hasDigit;
    }

    private static bool LooksLikeDecimal(string text, CultureInfo culture)
    {
        var nfi = culture.NumberFormat;
        var s = text.AsSpan();
        if (s.StartsWith(nfi.NegativeSign.AsSpan(), StringComparison.Ordinal))
            s = s.Slice(nfi.NegativeSign.Length);
        else if (s.StartsWith(nfi.PositiveSign.AsSpan(), StringComparison.Ordinal))
            s = s.Slice(nfi.PositiveSign.Length);
        if (s.IsEmpty) return false;
        var grp = nfi.NumberGroupSeparator;
        var dec = nfi.NumberDecimalSeparator;
        var hasDigit = false;
        var sawDec = false;
        for (var i = 0; i < s.Length;)
        {
            if (s[i] >= '0' && s[i] <= '9')
            {
                hasDigit = true;
                i++;
            }
            else if (!sawDec && !string.IsNullOrEmpty(dec) && s.Slice(i).StartsWith(dec.AsSpan(), StringComparison.Ordinal))
            {
                sawDec = true;
                i += dec.Length;
            }
            else if (!sawDec && !string.IsNullOrEmpty(grp) && s.Slice(i).StartsWith(grp.AsSpan(), StringComparison.Ordinal))
            {
                i += grp.Length;
            }
            else return false;
        }
        return hasDigit;
    }

    // Empty text is null for a nullable source; a non-nullable source needs a value.
    private static string? Text(object? value, bool nullable)
    {
        var text = (value as string)?.Trim();
        if (!string.IsNullOrEmpty(text)) return text;
        return nullable ? null : throw new FormatException(RequiredMessage);
    }
}
