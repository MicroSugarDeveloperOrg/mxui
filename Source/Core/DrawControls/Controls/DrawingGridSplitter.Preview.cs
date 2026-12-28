using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard GridSplitter.ShowsPreview / PreviewContent: while previewing, dragging only moves a preview (the template's
// DrawingGridSplitterPreview) by PreviewOffset; the tracks resize once when the drag is released.
[DrawingPseudoClasses("previewing")]
public partial class DrawingGridSplitter
{
    public static readonly BindableProperty<DrawingGridSplitter, bool> ShowsPreviewProperty =
        BindableProperty<DrawingGridSplitter, bool>.Create(nameof(ShowsPreview), false);
    public static readonly BindableProperty<DrawingGridSplitter, object?> PreviewContentProperty =
        BindableProperty<DrawingGridSplitter, object?>.Create(nameof(PreviewContent), null);
    private static readonly BindablePropertyKey<DrawingGridSplitter, double> PreviewOffsetKey =
        BindableProperty<DrawingGridSplitter, double>.CreateReadOnly(nameof(PreviewOffset), 0d);
    private static readonly BindablePropertyKey<DrawingGridSplitter, bool> IsPreviewingKey =
        BindableProperty<DrawingGridSplitter, bool>.CreateReadOnly(nameof(IsPreviewing), false);
    /// <summary>Show a preview while dragging and resize on release (default false: resize live).</summary>
    public bool ShowsPreview { get => GetValue(ShowsPreviewProperty); set => SetValue(ShowsPreviewProperty, value); }
    /// <summary>Content of the drag preview (the theme supplies the default look).</summary>
    public object? PreviewContent { get => GetValue(PreviewContentProperty); set => SetValue(PreviewContentProperty, value); }
    public static readonly BindableProperty<DrawingGridSplitter, double> PreviewOffsetProperty = PreviewOffsetKey.BindableProperty;
    public static readonly BindableProperty<DrawingGridSplitter, bool> IsPreviewingProperty = IsPreviewingKey.BindableProperty;
    /// <summary>Physical distance the splitter would move if released now (after limits and DragIncrement).</summary>
    public double PreviewOffset => GetValue(PreviewOffsetProperty);
    public bool IsPreviewing => GetValue(IsPreviewingProperty);

    private void Preview(double offset)
    {
        if (_drag is not { } drag || Grid is not { } grid) return;
        var moved = Resolve(offset) is { } first ? first - drag.FirstSize : 0;
        if (drag.Columns && DrawingFlowLayout.IsRightToLeft(grid)) moved = -moved;
        SetValue(PreviewOffsetKey, moved);
        if (!IsPreviewing) { SetValue(IsPreviewingKey, true); NotifyStyleChanged(); }
    }
    private void EndPreview()
    {
        if (!IsPreviewing) return;
        SetValue(IsPreviewingKey, false); SetValue(PreviewOffsetKey, 0d); NotifyStyleChanged();
    }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsPreviewing) yield return "previewing";
    }
}

/// <summary>Template part that shows a GridSplitter's drag preview: it follows the splitter's PreviewOffset along the
/// resize axis with a framework-owned transform (RenderTransform stays free), and never takes input.</summary>
public sealed class DrawingGridSplitterPreview : DrawingContentPresenter
{
    private DrawingGridSplitter? _owner;
    public DrawingGridSplitterPreview() => IsHitTestVisible = false;
    // The owning splitter is this part's template owner; re-resolve it whenever the part is (re)attached.
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Rebind(); }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Rebind(); }
    private void Rebind()
    {
        var owner = IsDisposed || VisualRoot is null ? null : DrawingTree.GetTemplateOwner(this) as DrawingGridSplitter;
        if (ReferenceEquals(owner, _owner)) { Follow(); return; }
        if (_owner is not null) _owner.PropertyChanged -= OwnerChanged;
        _owner = owner;
        if (_owner is not null) _owner.PropertyChanged += OwnerChanged;
        Follow();
    }
    private void OwnerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(DrawingGridSplitter.PreviewOffset)) Follow(); }
    private void Follow()
    {
        var offset = _owner?.PreviewOffset ?? 0;
        SetHostTransform(_owner is { ResizesColumns: true } ? DrawingTransform.Translation(offset, 0) : DrawingTransform.Translation(0, offset));
    }
    protected override void OnDispose()
    {
        if (_owner is not null) _owner.PropertyChanged -= OwnerChanged;
        _owner = null; base.OnDispose();
    }
}
