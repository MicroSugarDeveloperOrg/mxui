using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Uniform virtual wrap geometry; only viewport rows are realized by the owning items control.</summary>
public class DrawingVirtualizingWrapPanel : DrawingVirtualizingStackPanel
{
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingVirtualizingWrapPanel, double> ItemWidthProperty =
        BindableProperty<DrawingVirtualizingWrapPanel, double>.Create(nameof(ItemWidth), 120d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (p, _, _) => p.InvalidateWrap());
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingVirtualizingWrapPanel, double> ItemHeightProperty =
        BindableProperty<DrawingVirtualizingWrapPanel, double>.Create(nameof(ItemHeight), 32d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (p, _, _) => p.InvalidateWrap());
    public double ItemWidth { get => GetValue(ItemWidthProperty); set => SetValue(ItemWidthProperty, value); }
    public double ItemHeight { get => GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }
    private void InvalidateWrap() { NotifyLayoutChanged(); InvalidateMeasure(); }
    private int Columns(DrawingItemsLayoutContext context) => Math.Max(1, (int)Math.Min(int.MaxValue, Math.Floor((context.Viewport.Width + Spacing) / (ItemWidth + Spacing))));
    public override double GetTotalExtent(DrawingItemsLayoutContext context)
    { var rows = Math.Ceiling(context.ItemCount / (double)Columns(context)); return rows == 0 ? 0 : rows * (ItemHeight + Spacing) - Spacing; }
    public override Rect GetItemBounds(DrawingItemsLayoutContext context, int index)
    { var columns = Columns(context); return new(index % columns * (ItemWidth + Spacing), index / columns * (ItemHeight + Spacing), ItemWidth, ItemHeight); }
    public override DrawingItemRange GetRealizationRange(DrawingItemsLayoutContext context)
    {
        if (context.Viewport.Height == 0 || context.ItemCount == 0) return new(0, 0);
        var columns = Columns(context); var pitch = ItemHeight + Spacing;
        var first = (long)Math.Max(0, Math.Floor(context.VerticalOffset / pitch) - context.Overscan) * columns;
        var end = Math.Min(context.ItemCount, (long)(Math.Ceiling((context.VerticalOffset + context.Viewport.Height) / pitch) + context.Overscan) * columns);
        first = Math.Min(first, context.ItemCount); return new((int)first, (int)Math.Max(0, end - first));
    }
}
