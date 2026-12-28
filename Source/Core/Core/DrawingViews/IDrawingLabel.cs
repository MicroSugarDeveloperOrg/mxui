namespace MicroSugar.Mxui.DrawControls;

/// <summary>A content label whose mnemonic focuses a drawing target in the same mounted scene.</summary>
public interface IDrawingLabel : IDrawingContentControl
{
    IDrawingElement? Target { get; set; }
}
