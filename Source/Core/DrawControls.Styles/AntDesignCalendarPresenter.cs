using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Large calendar rows and compact picker cells share the Core's retained, functional dates.</summary>
public sealed class AntDesignCalendarPresenter : DrawingCalendarPresenter
{
    private static readonly BindableProperty<AntDesignCalendarPresenter, double> WidthMetric = BindableProperty<AntDesignCalendarPresenter, double>.Create("CalendarWidthMetric", 840d, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindableProperty<AntDesignCalendarPresenter, double> HeightMetric = BindableProperty<AntDesignCalendarPresenter, double>.Create("CalendarHeightMetric", 720d, options: BindablePropertyOptions.AffectsMeasure);
    public AntDesignCalendarPresenter() { SetDynamicResource(WidthMetric, AntDesignComponentTokens.CalendarFullscreenWidth.Name); SetDynamicResource(HeightMetric, AntDesignComponentTokens.CalendarFullscreenHeight.Name); }
    protected override Size MeasureOverride(Size constraint)
    {
        if (!CalendarAssist.GetIsFullscreen(this) || Rows != 7) return base.MeasureOverride(constraint);
        var width = double.IsPositiveInfinity(constraint.Width) ? GetValue(WidthMetric) : constraint.Width;
        var height = Math.Min(constraint.Height, GetValue(HeightMetric));
        foreach (var child in Children.Where(c => c.IsVisible && !c.IsDisposed)) child.Measure(width / 7, child is DrawingTextBlock ? 24 : Math.Max(0, (height - 24) / 6));
        return new Size(width, height);
    }
    protected override void ArrangeOverride(Size size)
    {
        if (!CalendarAssist.GetIsFullscreen(this) || Rows != 7) { base.ArrangeOverride(size); return; }
        var cells = Children.Where(c => c.IsVisible && !c.IsDisposed).ToArray(); var width = size.Width / 7; var row = Math.Max(0, (size.Height - 24) / 6);
        for (var i = 0; i < cells.Length; i++) cells[i].Arrange(i < 7 ? new Rect(i * width, 0, width, 24) : new Rect((i - 7) % 7 * width, 24 + (i - 7) / 7 * row, width, row));
    }
}
