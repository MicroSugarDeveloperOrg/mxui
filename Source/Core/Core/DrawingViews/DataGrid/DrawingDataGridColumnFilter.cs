using System.Globalization;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingDataGridFilterOperator
{ Contains, StartsWith, EndsWith, Equal, NotEqual, LessThan, LessThanOrEqual, GreaterThan, GreaterThanOrEqual, Between, IsNull, IsNotNull }

/// <summary>Immutable local column rule. Values use the column's typed accessor;
/// text operators use its formatted text. Multiple column rules are combined with AND.</summary>
public sealed class DrawingDataGridColumnFilter
{
    public DrawingDataGridColumn Column { get; }
    public IDrawingDataGridValueAccessor Accessor { get; }
    public DrawingDataGridFilterOperator Operator { get; }
    public object? Value { get; }
    public object? UpperValue { get; }
    public StringComparison TextComparison { get; }
    private readonly Predicate<object?>? _predicate;
    public bool IsCustom => _predicate is not null || Values is not null;
    public DrawingDataGridColumnFilter(DrawingDataGridColumn column, DrawingDataGridFilterOperator operation,
        object? value = null, object? upperValue = null, StringComparison textComparison = StringComparison.OrdinalIgnoreCase)
    {
        Column = column ?? throw new ArgumentNullException(nameof(column));
        Accessor = column.Binding ?? throw new ArgumentException("Column filtering requires a value accessor.", nameof(column));
        if (operation is < DrawingDataGridFilterOperator.Contains or > DrawingDataGridFilterOperator.IsNotNull) throw new ArgumentOutOfRangeException(nameof(operation));
        if (textComparison is < StringComparison.CurrentCulture or > StringComparison.OrdinalIgnoreCase) throw new ArgumentOutOfRangeException(nameof(textComparison));
        if (operation is DrawingDataGridFilterOperator.Contains or DrawingDataGridFilterOperator.StartsWith or DrawingDataGridFilterOperator.EndsWith && value is not string)
            throw new ArgumentException("Text operators require a string operand.", nameof(value));
        if (operation == DrawingDataGridFilterOperator.Between && (value is null || upperValue is null || Accessor.Compare(value, upperValue) > 0))
            throw new ArgumentException("Between requires ordered, non-null bounds.");
        Operator = operation; Value = value; UpperValue = upperValue; TextComparison = textComparison;
    }
    private DrawingDataGridColumnFilter(DrawingDataGridColumn column, Predicate<object?> predicate)
        : this(column, DrawingDataGridFilterOperator.IsNotNull) => _predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
    /// <summary>Typed applications may supply a static/delegate filter over the column value. No reflection or row mutation.</summary>
    public static DrawingDataGridColumnFilter FromPredicate(DrawingDataGridColumn column, Predicate<object?> predicate) => new(column, predicate);
    public IReadOnlyList<object?>? Values { get; }
    public bool ExcludeValues { get; }
    private HashSet<object?>? _keys;

    private DrawingDataGridColumnFilter(DrawingDataGridColumn column, IEnumerable<object?> keys, bool exclude)
        : this(column, DrawingDataGridFilterOperator.IsNotNull)
    {
        Values = Array.AsReadOnly(keys.ToArray());
        ExcludeValues = exclude;
    }

    public static DrawingDataGridColumnFilter FromValues(DrawingDataGridColumn column, IEnumerable<object?> keys, bool exclude = false)
        => new(column, keys ?? throw new ArgumentNullException(nameof(keys)), exclude);

    public bool Matches(object? item, CultureInfo? culture = null)
    {
        var value = Accessor.Read(item);
        if (Values is not null)
        {
            var comparer = Column.DistinctEqualityComparer ?? EqualityComparer<object?>.Default;
            if (_keys is null || !ReferenceEquals(_keys.Comparer, comparer))
                _keys = new HashSet<object?>(Values, comparer);
            return _keys.Contains(value) != ExcludeValues;
        }
        if (_predicate is not null) return _predicate(value);
        if (Operator == DrawingDataGridFilterOperator.IsNull) return value is null;
        if (Operator == DrawingDataGridFilterOperator.IsNotNull) return value is not null;
        if (Operator is DrawingDataGridFilterOperator.Contains or DrawingDataGridFilterOperator.StartsWith or DrawingDataGridFilterOperator.EndsWith)
        {
            if (value is null) return false;
            var text = Accessor.Format(value, Column.StringFormat, culture ?? CultureInfo.CurrentCulture); var operand = (string)Value!;
            return Operator == DrawingDataGridFilterOperator.Contains ? text.IndexOf(operand, TextComparison) >= 0
                : Operator == DrawingDataGridFilterOperator.StartsWith ? text.StartsWith(operand, TextComparison) : text.EndsWith(operand, TextComparison);
        }
        if (Operator == DrawingDataGridFilterOperator.Equal) return Accessor.Compare(value, Value) == 0;
        if (Operator == DrawingDataGridFilterOperator.NotEqual) return Accessor.Compare(value, Value) != 0;
        if (value is null || Value is null) return false;
        var comparison = Accessor.Compare(value, Value);
        return Operator switch
        {
            DrawingDataGridFilterOperator.LessThan => comparison < 0,
            DrawingDataGridFilterOperator.LessThanOrEqual => comparison <= 0,
            DrawingDataGridFilterOperator.GreaterThan => comparison > 0,
            DrawingDataGridFilterOperator.GreaterThanOrEqual => comparison >= 0,
            DrawingDataGridFilterOperator.Between => comparison >= 0 && Accessor.Compare(value, UpperValue) <= 0,
            _ => false
        };
    }
}

/// <summary>Optional parsing independent of cell editability. Read-only columns can still filter typed values.</summary>
public interface IDrawingDataGridFilterValueParser
{ bool TryParseFilter(string text, CultureInfo culture, out object? value, out string? error); }

public sealed class DrawingDataGridFilterRequestedEventArgs(DrawingDataGridColumn column) : EventArgs
{
    public DrawingDataGridColumn Column { get; } = column;
    /// <summary>Set when the application opens its own filter editor.</summary>
    public bool Handled { get; set; }
}
