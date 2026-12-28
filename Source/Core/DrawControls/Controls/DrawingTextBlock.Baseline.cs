namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTextBlock : IDrawingBaselineProvider
{
    /// <summary>Exact first baseline from the active rendering backend; never an estimated font fraction.</summary>
    public double? BaselineOffset => _layout?.Metrics.FirstBaseline;
}
