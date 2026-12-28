namespace MicroSugar.Mxui.DrawControls;

/// <summary>Ordered implicit data templates, independent of native rendering or handlers.</summary>
public interface IDrawingDataTemplateHost
{
    DrawingDataTemplateCollection DataTemplates { get; }
}
