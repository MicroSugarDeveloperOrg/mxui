using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional shape edge-antialiasing control (standard RenderOptions.EdgeMode). The mode applies to later fills and
/// strokes until the enclosing <see cref="IDrawingContext.Save"/> state is restored. Text is unaffected.
/// </summary>
public interface IEdgeModeDrawingContext : IDrawingContext
{
    void SetEdgeMode(EdgeMode mode);
}
