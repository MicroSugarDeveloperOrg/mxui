namespace MicroSugar.Mxui.RenderSample;

/// <summary>A sample page and its resources, owned by the shared RenderSampleApp.</summary>
public interface IRenderSampleScenario : IDisposable
{
    IVirtualView CreateView();
}
