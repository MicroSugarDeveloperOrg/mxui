using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// A scene-owned lease that observes a drawing property for style and template
/// changes. Dispose the lease to stop observing and withdraw its animation.
/// </summary>
public interface IDrawingTransitionWatch : IDisposable
{
    IDrawingElement Target { get; }
    BindableProperty Property { get; }
    bool IsDisposed { get; }
}
