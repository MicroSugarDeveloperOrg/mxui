using CoreAnimation;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.iOS.Rendering;

/// <summary>
/// Borrowed container layer, valid for the attached surface generation. Renderer owns its
/// sublayers, device and presentation; remove its sublayers during Detach. Do not remove,
/// dispose, transform or resize the container itself. A plain CALayer is not a Metal drawable.
/// Access on the UIKit main thread only.
/// </summary>
public interface IIOSLayerFeature : IRenderSurfaceFeature
{
    CALayer ContainerLayer { get; }
}
