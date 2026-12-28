namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Column themes are scoped to this optional template root.</summary>
public sealed class AntDesignTimePickerLayout : DrawingPanel
{
    private static readonly MicroSugar.Mxui.Data.BindableProperty<AntDesignTimePickerLayout, double> ColumnMetric = MicroSugar.Mxui.Data.BindableProperty<AntDesignTimePickerLayout, double>.Create("TimeColumnMetric", 56d, options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsMeasure);
    private bool _revealSelection = true;
    private (bool Seconds, bool Twelve)? _shape;
    public AntDesignTimePickerLayout()
    { SetDynamicResource(ColumnMetric, AntDesignComponentTokens.TimeColumnWidth.Name); Resources.MergedDictionaries.Add(DrawingTimePickerColumnsResources.Create()); Loaded += (_, _) => _revealSelection = true; Unloaded += (_, _) => _revealSelection = true; }
    protected override Size MeasureOverride(Size constraint)
    {
        var owner = DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingTimePickerPresenter;
        var width = Math.Min(constraint.Width, GetValue(ColumnMetric) * (2 + (owner?.UseSeconds == true ? 1 : 0) + (owner?.IsTwelveHourClock == true ? 1 : 0)));
        double height = 0;
        foreach (var child in Children) { child.Measure(width, constraint.Height); height = Math.Max(height, child.DesiredSize.Height); }
        return new Size(width, height);
    }
    protected override void ArrangeOverride(Size size)
    {
        foreach (var child in Children) child.Arrange(new Rect(0, 0, size.Width, size.Height));
        if (DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is not DrawingTimePickerPresenter owner) return;
        var shape = (owner.UseSeconds, owner.IsTwelveHourClock);
        if (!_revealSelection && _shape == shape) return;
        _revealSelection = false; _shape = shape;
        // The initial zero-height viewport cannot reveal a selected row. Repeat once after the real viewport is known.
        foreach (var name in new[] { "PART_Hour", "PART_Minute", "PART_Second", "PART_PeriodList" })
            if (owner.TemplateNameScope?.Find<DrawingListBox>(name) is { IsVisible: true, SelectedIndex: >= 0 } list) list.ScrollIntoView(list.SelectedIndex);
    }
}
