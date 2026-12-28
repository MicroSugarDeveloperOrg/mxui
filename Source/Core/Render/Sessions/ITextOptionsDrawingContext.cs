using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional text rendering control (standard TextOptions). The options apply to later text draws until the enclosing
/// <see cref="IDrawingContext.Save"/> state is restored; members a backend cannot control keep its default.
/// </summary>
public interface ITextOptionsDrawingContext : IDrawingContext
{
    void SetTextOptions(DrawingTextOptions options);
}
