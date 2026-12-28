namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional matching contract; existing explicit data templates remain source-compatible.</summary>
public interface IDrawingTypedDataTemplate : IDrawingDataTemplate
{
    Type? DataType { get; }
    bool Match(object? item);
}
