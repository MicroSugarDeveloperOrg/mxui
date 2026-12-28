using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui;

public enum CalendarSelectionMode { None, SingleDate, SingleRange, MultipleRange }
public enum CalendarMode { Month, Year, Decade }

/// <summary>Date-only, unique selection shared by native and drawing calendars.
/// Replace validates the entire selection before publishing one reset.</summary>
[XamlCollection("dates")]
public sealed class DateCollection : ObservableCollection<DateTime>
{
    private readonly Func<DateTime, bool>? _validate;
    private readonly Action<IReadOnlyList<DateTime>>? _validateSelection;
    public DateCollection() { }
    public DateCollection(Func<DateTime, bool> validate) : this(validate, null) { }
    public DateCollection(Func<DateTime, bool> validate, Action<IReadOnlyList<DateTime>>? validateSelection)
    { _validate = validate ?? throw new ArgumentNullException(nameof(validate)); _validateSelection = validateSelection; }
    protected override void InsertItem(int index, DateTime item)
    { item = item.Date; Validate(item); if (!Contains(item)) { _validateSelection?.Invoke(this.Append(item).OrderBy(date => date).ToArray()); base.InsertItem(index, item); } }
    protected override void SetItem(int index, DateTime item)
    { item = item.Date; Validate(item); if (this[index] != item && Contains(item)) throw new ArgumentException("Duplicate selected date."); _validateSelection?.Invoke(this.Select((date, position) => position == index ? item : date).OrderBy(date => date).ToArray()); base.SetItem(index, item); }
    protected override void RemoveItem(int index)
    { _validateSelection?.Invoke(this.Where((_, position) => position != index).OrderBy(date => date).ToArray()); base.RemoveItem(index); }
    private void Validate(DateTime item) { if (_validate?.Invoke(item) == false) throw new ArgumentException("This date cannot be selected."); }
    public void Replace(IEnumerable<DateTime> dates)
    {
        if (dates is null) throw new ArgumentNullException(nameof(dates));
        var next = dates.Select(date => date.Date).Distinct().OrderBy(date => date).ToArray();
        foreach (var date in next) Validate(date);
        _validateSelection?.Invoke(next);
        if (this.SequenceEqual(next)) return;
        CheckReentrancy(); Items.Clear(); foreach (var date in next) Items.Add(date);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
