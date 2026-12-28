namespace MicroSugar.Mxui.Rendering;

/// <summary>A native table backend needs a bounded element for each realized cell,
/// rather than a presenter's optional batched cell ink. Offscreen data stays virtual.
/// Other backends retain their normal renderer/template choice.</summary>
public interface IDrawingNativeTablePresentationFeature : IRenderSurfaceFeature
{
    bool RequiresRealizedCellElements { get; }
}
