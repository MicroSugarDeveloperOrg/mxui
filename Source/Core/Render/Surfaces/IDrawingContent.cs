using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Handler-free drawing content that can be presented by a render host. UI-thread only.
/// Hosts borrow content; disposing a host must not dispose its content.</summary>
public interface IDrawingContent : IDrawingElement
{
    /// <summary>Create a renderer for the presentation. The host manages attach/detach.</summary>
    IRenderSurfaceRenderer CreateRenderer();
    /// <summary>Acquire an exclusive presentation lease, shared across all host adapters.
    /// Throw if disposed or already presented. Release permits subsequent presentation.
    /// Lease disposal must be idempotent and remain safe after content disposal.</summary>
    IDisposable AcquirePresentation();
}
