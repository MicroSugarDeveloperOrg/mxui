namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional renderer-adapter capability. Produces owned, immutable RGBA pixels using
/// the selected drawing backend, without presenting or borrowing the host's shared frame.
/// Coordinates are snapshot-local DIPs with the supplied scales. Painter/context are not retained.</summary>
public interface IDrawingSnapshotFeature : IRenderSurfaceFeature
{
    DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter);
}

/// <summary>A snapshot backend that can shape text without capturing.</summary>
public interface IDrawingSnapshotTextSource
{
    /// <summary>Attempts to obtain an offscreen layout provider for the specified pixel scale.</summary>
    bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider);
}
