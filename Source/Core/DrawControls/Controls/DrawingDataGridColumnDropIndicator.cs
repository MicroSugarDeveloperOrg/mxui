using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional template-owned ink at a column insertion boundary.
/// The grid presenter supplies geometry and state; the template supplies all
/// visual content, thickness, color and visibility. This decoration never takes input.</summary>
public sealed class DrawingDataGridColumnDropIndicator : DrawingTemplatedControl
{
    static DrawingDataGridColumnDropIndicator()
    {
        IsHitTestVisibleProperty.OverrideMetadata<DrawingDataGridColumnDropIndicator, bool>(false, coerceValue: static (_, _) => false);
        FocusableProperty.OverrideMetadata<DrawingDataGridColumnDropIndicator, bool>(false, coerceValue: static (_, _) => false);
    }
    private static readonly BindablePropertyKey<DrawingDataGridColumnDropIndicator, DrawingDataGrid?> OwnerGridKey =
        BindableProperty<DrawingDataGridColumnDropIndicator, DrawingDataGrid?>.CreateReadOnly(nameof(OwnerGrid), null);
    public static readonly BindableProperty<DrawingDataGridColumnDropIndicator, DrawingDataGrid?> OwnerGridProperty = OwnerGridKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDataGridColumnDropIndicator, bool> IsActiveKey =
        BindableProperty<DrawingDataGridColumnDropIndicator, bool>.CreateReadOnly(nameof(IsActive), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingDataGridColumnDropIndicator, bool> IsActiveProperty = IsActiveKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDataGridColumnDropIndicator, int> TargetColumnIndexKey =
        BindableProperty<DrawingDataGridColumnDropIndicator, int>.CreateReadOnly(nameof(TargetColumnIndex), -1);
    public static readonly BindableProperty<DrawingDataGridColumnDropIndicator, int> TargetColumnIndexProperty = TargetColumnIndexKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDataGridColumnDropIndicator, double> PositionKey =
        BindableProperty<DrawingDataGridColumnDropIndicator, double>.CreateReadOnly(nameof(Position), 0, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingDataGridColumnDropIndicator, double> PositionProperty = PositionKey.BindableProperty;

    public DrawingDataGrid? OwnerGrid => GetValue(OwnerGridProperty);
    public bool IsActive => GetValue(IsActiveProperty);
    public int TargetColumnIndex => GetValue(TargetColumnIndexProperty);
    /// <summary>Logical insertion boundary in presenter-local DIP, before skin thickness/clamping.</summary>
    public double Position => GetValue(PositionProperty);
    protected override bool DrawOwnBackground => false;
    private bool _updating;
    private (int Target, double Position)? _pendingUpdate;

    internal void Attach(DrawingDataGrid? owner) => SetValue(OwnerGridKey, owner);
    internal void Update(int target, double position)
    {
        _pendingUpdate = (target, position);
        if (_updating) return;
        _updating = true;
        try
        {
            while (_pendingUpdate is { } next && !IsDisposed)
            {
                _pendingUpdate = null;
                // A notification can cancel/detach synchronously. Finish that
                // property assignment before applying the newer state: nesting
                // a write to the same bindable property can otherwise lose it.
                SetValue(TargetColumnIndexKey, next.Target);
                if (_pendingUpdate.HasValue || IsDisposed) continue;
                SetValue(PositionKey, next.Position);
                if (_pendingUpdate.HasValue || IsDisposed) continue;
                SetValue(IsActiveKey, next.Target >= 0);
            }
        }
        finally { _updating = false; _pendingUpdate = null; }
    }
    // Adornment must never contribute to the virtualized viewport's desired size.
    protected override Size MeasureOverride(Size constraint) { base.MeasureOverride(constraint); return Size.Zero; }
    protected override void ArrangeOverride(Size size)
    {
        if (TemplateRoot is not { } root) return;
        root.Measure(size.Width, size.Height);
        var width = Math.Min(size.Width, root.DesiredSize.Width);
        root.Arrange(new Rect(Math.Max(0, Math.Min(Math.Max(0, size.Width - width), Position)), 0, width, size.Height));
    }
}
