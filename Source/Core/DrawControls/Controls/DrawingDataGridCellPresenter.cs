using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional lightweight cell-template part. Scalar text needs no generated TextBlock tree;
/// rich content and editors retain the normal ContentPresenter ownership path.</summary>
public class DrawingDataGridCellPresenter : DrawingContentPresenter
{
    public override Type? ChildClipStateOwner => typeof(DrawingDataGridCellPresenter);
    protected override bool UsesDirectText => true;
    private TextLayout? _layout;
    private long _fontRevision, _layoutFontRevision = -1;
    protected override void OnBindablePropertyContributorsChanged(BindableProperty property)
    {
        if (IsFont(property)) _fontRevision++;
        base.OnBindablePropertyContributorsChanged(property);
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if (IsFont(property)) _fontRevision++;
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
    }
    private static bool IsFont(BindableProperty property) => property == FontFamilyProperty || property == FontSizeProperty ||
        property == FontWeightProperty || property == FontStyleProperty;
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (PresentedContent is not null || (Owner?.Content ?? Content) is not string value)
        { if (SnapshotTextLayouts.IsActive) return; _layout?.Dispose(); _layout = null; return; }
        if (value.Length == 0) { if (SnapshotTextLayouts.IsActive) return; _layout?.Dispose(); _layout = null; return; }
        if (context is not ITextLayoutContext text) throw new NotSupportedException("A DataGrid text cell requires text layout support.");
        var padding = Padding; var border = LayoutBorderThickness;
        var width = Math.Max(0, LayoutRect.Width - padding.Horizontal - border.Horizontal);
        var height = Math.Max(0, LayoutRect.Height - padding.Vertical - border.Vertical);
        var alignment = HorizontalContentAlignment switch { HorizontalAlignment.Center => TextLayoutAlignment.Center, HorizontalAlignment.Right => TextLayoutAlignment.End, _ => TextLayoutAlignment.Start };
        var autoCell = Owner is DrawingDataGridCell { MeasuresAutoHeight: true } cell ? cell : null;
        var constraint = new Size(width, autoCell is null ? height : double.PositiveInfinity);
        var revision = _fontRevision;
        var retained = _layout?.Request;
        var request = retained is not null && _layoutFontRevision == revision &&
            retained.Text == value && retained.Constraint.Equals(constraint) && retained.Alignment == alignment
            ? retained : new TextLayoutRequest(value, EffectiveFont, constraint, TextLayoutWrapping.NoWrap, alignment, TextLayoutTrimming.CharacterEllipsis);
        TextLayout layout;
        if (SnapshotTextLayouts.For(text) is { } snapshot) layout = snapshot.Get(request);
        else
        {
            if (_layout is null || !_layout.Request.Equals(request))
            {
                using var measurement = RenderPerformanceDiagnostics.Begin("Text.Layout.Cell", nameof(DrawingDataGridCellPresenter));
                var next = text.CreateTextLayout(request); _layout?.Dispose(); _layout = next;
            }
            _layoutFontRevision = revision;
            autoCell?.ReportNaturalHeight(_layout.Metrics.Size.Height + padding.Vertical + border.Vertical);
            layout = _layout;
        }
        var y = VerticalContentAlignment switch { VerticalAlignment.Bottom => Math.Max(0, height - layout.Metrics.Size.Height), VerticalAlignment.Center => Math.Max(0, (height - layout.Metrics.Size.Height) / 2), _ => 0 };
        if ((Owner?.Foreground ?? Foreground) is { } brush) DrawingTextBrush.Draw(text, layout, new Point(border.Left + padding.Left, border.Top + padding.Top + y), brush,Owner??(DrawingElement)this);
    }
    protected override void OnReleaseDrawingResources() { _layout?.Dispose(); _layout = null; base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { _layout?.Dispose(); _layout = null; base.OnDispose(); }
}
