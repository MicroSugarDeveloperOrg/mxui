using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingDataGridColumn
{
    public static readonly BindableProperty<DrawingDataGridColumn, IEqualityComparer<object?>?> DistinctEqualityComparerProperty =
        BindableProperty<DrawingDataGridColumn, IEqualityComparer<object?>?>.Create(nameof(DistinctEqualityComparer), null);
    public IEqualityComparer<object?>? DistinctEqualityComparer { get => GetValue(DistinctEqualityComparerProperty); set => SetValue(DistinctEqualityComparerProperty, value); }

    public static readonly BindableProperty<DrawingDataGridColumn, IComparer<object?>?> DistinctComparerProperty =
        BindableProperty<DrawingDataGridColumn, IComparer<object?>?>.Create(nameof(DistinctComparer), null);
    public IComparer<object?>? DistinctComparer { get => GetValue(DistinctComparerProperty); set => SetValue(DistinctComparerProperty, value); }

    public static readonly BindableProperty<DrawingDataGridColumn, Func<object?, string>?> DistinctLabelProperty =
        BindableProperty<DrawingDataGridColumn, Func<object?, string>?>.Create(nameof(DistinctLabel), null);
    public Func<object?, string>? DistinctLabel { get => GetValue(DistinctLabelProperty); set => SetValue(DistinctLabelProperty, value); }
}
