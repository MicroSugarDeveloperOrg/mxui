using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard CalendarDatePicker.DisplayDate / IsTodayHighlighted for the drop-down calendar.
public partial class DrawingDatePicker
{
    public static readonly BindableProperty<DrawingDatePicker, DateTime?> DisplayDateProperty =
        BindableProperty<DrawingDatePicker, DateTime?>.Create(nameof(DisplayDate), null, coerceValue: static (_, d) => d?.Date,
            propertyChanged: static (p, _, _) => p.SyncCalendar(resetDisplay: true));
    public static readonly BindableProperty<DrawingDatePicker, bool> IsTodayHighlightedProperty =
        BindableProperty<DrawingDatePicker, bool>.Create(nameof(IsTodayHighlighted), true, propertyChanged: static (p, _, _) => p.SyncCalendar());
    /// <summary>The month the drop-down calendar shows while no date is selected (null: today).</summary>
    public DateTime? DisplayDate { get => GetValue(DisplayDateProperty); set => SetValue(DisplayDateProperty, value); }
    /// <summary>Mark today in the drop-down calendar (default true).</summary>
    public bool IsTodayHighlighted { get => GetValue(IsTodayHighlightedProperty); set => SetValue(IsTodayHighlightedProperty, value); }
}
