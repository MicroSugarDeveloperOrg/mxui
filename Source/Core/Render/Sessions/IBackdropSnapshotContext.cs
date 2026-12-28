namespace MicroSugar.Mxui.Rendering;

/// <summary>Independent bitmap painter for a bounded, downsampled scene backdrop.</summary>
public interface IBackdropSnapshotContext : IImageDrawingContext
{
    IDrawingSnapshotFeature BackdropSnapshot { get; }
}

// Exposing a general snapshot feature here would change native composition publication.
internal sealed class GlassSnapshotFeature(IDrawingSnapshotFeature backend) : IRenderSurfaceFeature
{
    public IDrawingSnapshotFeature Backend { get; } = backend;
}
