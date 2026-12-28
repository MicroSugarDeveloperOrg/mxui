namespace MicroSugar.Mxui.DrawControls;

/// <summary>Creates a fresh visual tree for a templated drawing control without runtime code generation.</summary>
public interface IDrawingTemplate
{
    IDrawingElement Create(IDrawingTemplatedControl owner);
}
