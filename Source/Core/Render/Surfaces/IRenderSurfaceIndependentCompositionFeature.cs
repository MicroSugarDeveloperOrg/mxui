using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Platform-native animation which may still require the platform UI Looper.
/// Separate from the genuinely independent feature: querying this interface must not be taken
/// as proof of render-thread offload. Pixel publication and lifetime use the same layer contract.</summary>
public interface IRenderSurfaceNativeCompositionFeature : IRenderSurfaceFeature
{
    string Backend { get; }
    IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter);
}

/// <summary>Optional, genuinely platform-clocked decorative layers above a drawing surface.
/// Separate from the scene's interactive composition tree: layers have no input/semantics.
/// Never infer this capability from GPU drawing or retained command replay.</summary>
/// <remarks>Implement IIndependentCompositionCapabilitiesProvider for conservative group negotiation.
/// A declaration is not current readiness or a guarantee that pixel allocation will succeed.</remarks>
public interface IRenderSurfaceIndependentCompositionFeature : IRenderSurfaceFeature
{
    string Backend { get; }
    /// <summary>UI-thread only. Painter runs once to publish pixels, is not retained, and must
    /// not change the host layout/lifetime. Caller owns the returned layer. Surface unload/hiding,
    /// generation or DPI change invalidates it; recreate rather than using stale pixels.</summary>
    IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter);
}

/// <summary>Optional asynchronous GPU-target diagnostics. Readiness is distinct from a
/// registered backend; failure is not silently advertised as a hardware capability.</summary>
public interface IRenderSurfaceIndependentCompositionDiagnosticsFeature : IRenderSurfaceFeature
{
    string Backend { get; }
    bool IsReady { get; }
    Exception? RenderError { get; }
    long PresentedFrames { get; }
}

public interface IIndependentCompositionLayer : IDisposable
{
    bool IsDisposed { get; }
    long Generation { get; }
    Rect Bounds { get; }
    Exception? LastCallbackError { get; }
    /// <summary>Atomically replace bounds/pixels after painting succeeds; no per-frame painter.</summary>
    void Update(Rect bounds, Action<IDrawingContext> painter);
    /// <summary>Set a presentation baseline, canceling its current animation. Does not set bindings.</summary>
    void SetValue(CompositionProperty<double> property, double value);
    IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation);
}

/// <summary>Optional transactional repaint at unchanged bounds/DPI. Replaces pixels only;
/// running/paused/held curves, baselines and their common time origin remain untouched.
/// Painter is not retained. A failed repaint leaves the previous content and playback usable.</summary>
public interface IIndependentCompositionMutableContentLayer : IIndependentCompositionLayer
{
    void UpdateContent(Action<IDrawingContext> painter);
}
/// <summary>Preflight guarantee before allocating a layer. Every returned layer supports
/// transactional content replacement; it does not imply input-coordinate offload.</summary>
public interface IIndependentCompositionContentCapabilitiesProvider
{
    bool SupportsContentUpdates { get; }
}

/// <summary>Optional density-only replacement. Logical bounds, transforms and clocks stay
/// unchanged. Scale is relative to the owning host's DPI, independently on each axis.</summary>
public interface IIndependentCompositionRasterizationLayer : IIndependentCompositionMutableContentLayer
{
    Point RasterScale { get; }
    void RasterizeContent(Point scale, Action<IDrawingContext> painter);
}

public interface IIndependentCompositionAnimation : IDisposable
{
    bool IsCompleted { get; }
    bool IsCanceled { get; }
    bool IsPaused { get; }
    event EventHandler? Completed;
    void Pause();
    void Resume();
    /// <summary>Cancel and restore the pre-animation baseline, including held final values.</summary>
    new void Dispose();
}
