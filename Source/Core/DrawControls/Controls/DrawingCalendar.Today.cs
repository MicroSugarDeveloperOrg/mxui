using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard Calendar.IsTodayHighlighted: false removes the :today mark from today's cell.
public partial class DrawingCalendar
{
    public static readonly BindableProperty<DrawingCalendar, bool> IsTodayHighlightedProperty =
        BindableProperty<DrawingCalendar, bool>.Create(nameof(IsTodayHighlighted), true, propertyChanged: static (c, _, _) => c.Refresh());
    /// <summary>Mark today's cell (the :today state; default true).</summary>
    public bool IsTodayHighlighted { get => GetValue(IsTodayHighlightedProperty); set => SetValue(IsTodayHighlightedProperty, value); }
}
