using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard Calendar.HeaderBackground and AllowTapRangeSelection.
public partial class DrawingCalendar
{
    public static readonly BindableProperty<DrawingCalendar, Brush?> HeaderBackgroundProperty =
        BindableProperty<DrawingCalendar, Brush?>.Create(nameof(HeaderBackground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingCalendar, bool> AllowTapRangeSelectionProperty =
        BindableProperty<DrawingCalendar, bool>.Create(nameof(AllowTapRangeSelection), true, propertyChanged: static (calendar, _, _) => calendar._tapRangeArmed = false);
    /// <summary>Background of the header (month / year navigation); null leaves it transparent.</summary>
    public Brush? HeaderBackground { get => GetValue(HeaderBackgroundProperty); set => SetValue(HeaderBackgroundProperty, value); }
    /// <summary>In a range selection mode, a second tap selects the range from the first tapped date (no modifier needed).</summary>
    public bool AllowTapRangeSelection { get => GetValue(AllowTapRangeSelectionProperty); set => SetValue(AllowTapRangeSelectionProperty, value); }

    private bool _tapRangeArmed;
}
