using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Optional default-theme indentation layout. A replacement template can omit or replace it.</summary>
public class DrawingTreeDataGridIndentPresenter : DrawingControl
{
    public static readonly BindableProperty<DrawingTreeDataGridIndentPresenter, int> IndentProperty = BindableProperty<DrawingTreeDataGridIndentPresenter, int>.Create(nameof(Indent), 0, validateValue: static (_, value) => value >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public int Indent { get => GetValue(IndentProperty); set => SetValue(IndentProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridIndentPresenter, double> UnitProperty = BindableProperty<DrawingTreeDataGridIndentPresenter, double>.Create(nameof(Unit), 0d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value) && !double.IsNaN(value), options: BindablePropertyOptions.AffectsMeasure);
    public double Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    protected override Size MeasureOverride(Size constraint) => new(Math.Min(constraint.Width, Indent * Unit), 0);
}
