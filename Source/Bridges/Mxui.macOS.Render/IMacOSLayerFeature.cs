using CoreAnimation;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Borrowed container layer. Renderer owns its sublayers, graphics device and presentation.
/// Remove renderer-owned sublayers during Detach; do not dispose, transform or resize this container.
/// The container is not a Metal drawable. Use only on the AppKit main thread.</summary>
public interface IMacOSLayerFeature : IRenderSurfaceFeature
{
    CALayer ContainerLayer { get; }
}
