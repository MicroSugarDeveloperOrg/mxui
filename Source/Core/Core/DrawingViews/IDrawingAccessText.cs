namespace MicroSugar.Mxui.DrawControls;

/// <summary>Mnemonic-aware text. Text keeps its declaration; AccessKey is derived from it.</summary>
public interface IDrawingAccessText : IDrawingTextBlock
{
    string? AccessKey { get; }
    bool ShowAccessKey { get; set; }
}
