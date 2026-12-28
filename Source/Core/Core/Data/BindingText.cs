using System;
using System.Globalization;

namespace MicroSugar.Mxui.Data;

/// <summary>Implicit text conversion of compiled bindings whose target is a string property and whose source is not (standard
/// XAML behaviour: <c>Text="{Binding Count}"</c> on an int). Values format with the current culture; source-writing bindings
/// parse back with it, and a value that does not parse is reported as a validation error without updating the source.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class BindingText
{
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
        Text(value, nullable) is { } text ? text.Length == 1 ? text[0] : throw new FormatException("Enter a single character.") : null;

    // Empty text is null for a nullable source; a non-nullable source needs a value.
    private static string? Text(object? value, bool nullable)
    {
        var text = (value as string)?.Trim();
        if (!string.IsNullOrEmpty(text)) return text;
        return nullable ? null : throw new FormatException("A value is required.");
    }
}
