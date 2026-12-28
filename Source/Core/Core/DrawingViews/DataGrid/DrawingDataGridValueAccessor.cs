using System.Globalization;

namespace MicroSugar.Mxui.DrawControls;

public delegate bool DrawingDataGridValueParser<T>(string text, CultureInfo culture, out T value);

/// <summary>Application/model specific delegates are AOT friendly. Parsing never guesses CLR members.</summary>
public sealed class DrawingDataGridValueAccessor<TItem, TValue> : IDrawingDataGridValueAccessor, IDrawingDataGridValuePathAccessor, IDrawingDataGridValueWriter, IDrawingDataGridFilterValueParser
{
    private readonly Func<TItem, TValue> _read;
    private readonly Action<TItem, TValue>? _write;
    private readonly DrawingDataGridValueParser<TValue>? _parse;
    private readonly IComparer<TValue> _comparer;
    public string? PropertyName { get; }
    public IReadOnlyList<DrawingDataGridBindingPathSegment>? Path { get; }
    public bool CanWrite => _write is not null && _parse is not null && !typeof(TItem).IsValueType;
    public DrawingDataGridValueAccessor(Func<TItem, TValue> read, Action<TItem, TValue>? write = null,
        DrawingDataGridValueParser<TValue>? parse = null, string? propertyName = null, IComparer<TValue>? comparer = null,
        IReadOnlyList<DrawingDataGridBindingPathSegment>? path = null)
    { _read = read ?? throw new ArgumentNullException(nameof(read)); _write = write; _parse = parse; PropertyName = propertyName; _comparer = comparer ?? Comparer<TValue>.Default; Path = path; }
    public object? Read(object? item) => item is TItem typed ? _read(typed) : null;
    public int Compare(object? left, object? right) => left is null ? right is null ? 0 : -1 : right is null ? 1 : _comparer.Compare((TValue)left, (TValue)right);
    public string Format(object? value, string? format, CultureInfo culture)
    {
        if (format?.StartsWith("{}", StringComparison.Ordinal) == true) format = format.Substring(2);
        return format?.IndexOf("{0", StringComparison.Ordinal) >= 0 ? string.Format(culture, format, value) : value is IFormattable f ? f.ToString(format, culture) ?? "" : value?.ToString() ?? "";
    }
    public bool TryWrite(object? item, string text, CultureInfo culture, out string? error)
    {
        if (!TryParse(text, culture, out var value, out error)) return false;
        return TrySetValue(item, value, out error);
    }
    public bool TryParse(string text, CultureInfo culture, out object? value, out string? error)
    {
        value = null; error = null;
        if (!CanWrite) { error = "The cell is read-only."; return false; }
        if (!_parse!(text, culture, out var parsed)) { error = "The value is not valid."; return false; }
        value = parsed; return true;
    }
    public bool TryParseFilter(string text, CultureInfo culture, out object? value, out string? error)
    {
        value = null; error = null;
        if (_parse is null) { error = "This column has no typed filter parser; use a text operator or provide an explicit typed rule."; return false; }
        if (!_parse(text, culture, out var parsed)) { error = "The filter value is not valid."; return false; }
        value = parsed; return true;
    }
    public bool TrySetValue(object? item, object? value, out string? error)
    {
        error = null;
        if (item is not TItem typed || !CanWrite) { error = "The cell is read-only."; return false; }
        if (value is not TValue && (value is not null || default(TValue) is not null)) { error = "The value has the wrong type."; return false; }
        // Model validation exceptions become an editing error; the editor stays mounted.
        try { _write!(typed, (TValue)value!); return true; }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        { error = exception.Message; return false; }
    }
}

public static class DrawingDataGridValueParsers
{
    public static bool String(string text, CultureInfo culture, out string value) { value = text; return true; }
    public static bool Int32(string text, CultureInfo culture, out int value) => int.TryParse(text, NumberStyles.Integer, culture, out value);
    public static bool Decimal(string text, CultureInfo culture, out decimal value) => decimal.TryParse(text, NumberStyles.Number, culture, out value);
    public static bool Double(string text, CultureInfo culture, out double value) => double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, culture, out value) && !double.IsInfinity(value) && !double.IsNaN(value);
    public static bool Boolean(string text, CultureInfo culture, out bool value) => bool.TryParse(text, out value);
    public static bool DateTime(string text, CultureInfo culture, out DateTime value) => System.DateTime.TryParse(text, culture, DateTimeStyles.None, out value);
    public static bool TimeSpan(string text, CultureInfo culture, out TimeSpan value) => System.TimeSpan.TryParse(text, culture, out value);
    public static bool NullableInt32(string text, CultureInfo culture, out int? value) { if (string.IsNullOrWhiteSpace(text)) { value = null; return true; } var ok = Int32(text, culture, out var parsed); value = parsed; return ok; }
    public static bool NullableDecimal(string text, CultureInfo culture, out decimal? value) { if (string.IsNullOrWhiteSpace(text)) { value = null; return true; } var ok = Decimal(text, culture, out var parsed); value = parsed; return ok; }
    public static bool NullableDouble(string text, CultureInfo culture, out double? value) { if (string.IsNullOrWhiteSpace(text)) { value = null; return true; } var ok = Double(text, culture, out var parsed); value = parsed; return ok; }
    public static bool NullableBoolean(string text, CultureInfo culture, out bool? value) { if (string.IsNullOrWhiteSpace(text)) { value = null; return true; } var ok = Boolean(text, culture, out var parsed); value = parsed; return ok; }
    public static bool NullableDateTime(string text, CultureInfo culture, out DateTime? value) { if (string.IsNullOrWhiteSpace(text)) { value = null; return true; } var ok = DateTime(text, culture, out var parsed); value = parsed; return ok; }
    public static bool NullableTimeSpan(string text, CultureInfo culture, out TimeSpan? value) { if (string.IsNullOrWhiteSpace(text)) { value = null; return true; } var ok = TimeSpan(text, culture, out var parsed); value = parsed; return ok; }
}
