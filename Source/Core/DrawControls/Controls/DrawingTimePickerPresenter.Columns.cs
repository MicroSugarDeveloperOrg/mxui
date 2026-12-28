using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTimePickerPresenter
{
    private DrawingListBox? _hourList, _minuteList, _secondList, _periodList;
    private DrawingButton? _now;
    private bool _listSync;
    private (int Hour, int Minute, int Second, bool Twelve)? _listShape;
    private static readonly Func<object?, string?> ColumnSemanticName = static value => value switch
    {
        int number => number.ToString("00", System.Globalization.CultureInfo.InvariantCulture),
        string text => text,
        _ => null
    };
    private bool FromColumn(IDrawingElement? source) => new[] { _hourList, _minuteList, _secondList, _periodList }.Any(list => list is not null && DrawingInputOwnership.BelongsTo(source, list));
    private void AttachLists(DrawingTemplateAppliedEventArgs e)
    {
        _hourList = e.NameScope.Find<DrawingListBox>("PART_Hour"); _minuteList = e.NameScope.Find<DrawingListBox>("PART_Minute"); _secondList = e.NameScope.Find<DrawingListBox>("PART_Second");
        _periodList = e.NameScope.Find<DrawingListBox>("PART_PeriodList"); _now = e.NameScope.Find<DrawingButton>("PART_NowButton");
        foreach (var list in new[] { _hourList, _minuteList, _secondList, _periodList }) if (list is not null)
        {
            list.SemanticItemNameSelector ??= ColumnSemanticName;
            list.SelectionChanged += ColumnChanged;
        }
        if (_now is not null) _now.Click += Now;
    }
    private void Now(object? sender, ClickEventArgs e) => Owner?.SelectNow();
    private void SynchronizeLists(DrawingTimePicker owner)
    {
        if (_listSync || _hourList is null || _minuteList is null) return;
        var hourList = _hourList; var minuteList = _minuteList; var secondList = _secondList; var periodList = _periodList;
        bool Live() => !IsDisposed && !owner.IsDisposed && ReferenceEquals(Owner, owner) && ReferenceEquals(hourList, _hourList) && ReferenceEquals(minuteList, _minuteList) && !hourList.IsDisposed && !minuteList.IsDisposed;
        _listSync = true;
        using var update = DrawingUpdates.Begin(owner);
        try
        {
            var twelve = owner.ClockIdentifier == "12HourClock"; var time = owner.PendingTime ?? owner.SelectedTime ?? TimeSpan.Zero;
            var shape = (owner.HourIncrement, owner.MinuteIncrement, owner.SecondIncrement, twelve);
            if (_listShape != shape)
            {
                _listShape = shape;
                _hourList.ItemsSource = Enumerable.Range(0, twelve ? 12 : 24).Where(h => h % owner.HourIncrement == 0).Select(h => twelve && h == 0 ? 12 : h).OrderBy(h => h).ToArray();
                if (!Live()) return;
                _minuteList.ItemsSource = Enumerable.Range(0, 60).Where(m => m % owner.MinuteIncrement == 0).ToArray();
                if (!Live()) return;
                if (_secondList is not null) _secondList.ItemsSource = Enumerable.Range(0, 60).Where(s => s % owner.SecondIncrement == 0).ToArray();
                if (!Live()) return;
                if (!Live()) return;
            foreach (var list in new[] { _hourList, _minuteList, _secondList }) if (list is not null && list.ItemTemplate is null) list.ItemTemplate = new DrawingDataTemplate(value => new DrawingTextBlock { Text = value is int n ? n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) : "" });
            }
            if (!Live()) return;
            int Hour(int value) => twelve ? value % 12 + (time.Hours >= 12 ? 12 : 0) : value;
            _hourList.ItemEnabledSelector = value => value is int h && owner.DisabledHours?.Invoke(Hour(h)) != true;
            if (!Live()) return;
            _minuteList.ItemEnabledSelector = value => value is int m && owner.DisabledMinutes?.Invoke(time.Hours, m) != true;
            if (!Live()) return;
            if (_secondList is not null) _secondList.ItemEnabledSelector = value => value is int s && owner.DisabledSeconds?.Invoke(time.Hours, time.Minutes, s) != true;
            if (!Live()) return;
            _hourList.SelectedItem = twelve ? (time.Hours % 12 == 0 ? 12 : time.Hours % 12) : time.Hours;
            if (!Live()) return;
            _minuteList.SelectedItem = time.Minutes;
            if (!Live()) return;
            if (_secondList is not null) _secondList.SelectedItem = time.Seconds;
            if (!Live()) return;
            if (_periodList is not null) { _periodList.ItemsSource ??= new[] { "AM", "PM" }; _periodList.SelectedIndex = time.Hours >= 12 ? 1 : 0; }
            if (!Live()) return;
            foreach (var list in new[] { _hourList, _minuteList, _secondList, _periodList }) if (list is not null && list.SelectedIndex >= 0) list.ScrollIntoView(list.SelectedIndex);

        }
        finally { _listSync = false; }
    }
    private void ColumnChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_listSync || Owner is not { IsDisposed: false, IsInputEnabled: true, IsReadOnly: false, IsDropDownOpen: true } owner) return;
        var previous = owner.PendingTime ?? owner.SelectedTime ?? TimeSpan.Zero;
        var hour = _hourList?.SelectedItem is int h ? h : previous.Hours;
        if (owner.ClockIdentifier == "12HourClock") hour = hour % 12 + ((_periodList?.SelectedIndex ?? (previous.Hours >= 12 ? 1 : 0)) == 1 ? 12 : 0);
        var minute = _minuteList?.SelectedItem is int m ? m : previous.Minutes;
        var second = owner.UseSeconds && _secondList?.SelectedItem is int s ? s : 0;
        owner.PendingTime = new TimeSpan(hour, minute, second);
    }
    private void DetachLists()
    {
        foreach (var list in new[] { _hourList, _minuteList, _secondList, _periodList }) if (list is not null)
        {
            list.SelectionChanged -= ColumnChanged;
            if (ReferenceEquals(list.SemanticItemNameSelector, ColumnSemanticName)) list.SemanticItemNameSelector = null;
        }
        if (_now is not null) _now.Click -= Now;
        _hourList = _minuteList = _secondList = _periodList = null; _now = null; _listShape = null;
    }
}
