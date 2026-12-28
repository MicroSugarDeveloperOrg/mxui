namespace MicroSugar.Mxui.Rendering;

/// <summary>Actual host frame source, separate from renderer and independent-layer clocks.
/// A compatibility timer is reported explicitly and never changes the drawing backend.</summary>
public interface IRenderSurfaceFrameClockFeature : IRenderSurfaceFeature
{
    string FrameClock { get; }
    bool IsDisplaySynchronized { get; }
    Exception? SynchronizationError { get; }
}
