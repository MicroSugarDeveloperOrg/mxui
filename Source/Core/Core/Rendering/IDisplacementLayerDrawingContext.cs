using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional bounded backdrop layer. Failure leaves the context unchanged.</summary>
public interface IDisplacementLayerDrawingContext
{
    bool TryPushDisplacement(Rect bounds, double pixelsPerDip, IDisplacementMap map,
        long budgetBytes, out IDrawingState? state);
}

/// <summary>Immutable inverse mapping sampled at physical pixel centres.</summary>
public interface IDisplacementMap
{
    int Width { get; }
    int Height { get; }
    void CopyRow(int y, Span<DisplacementSample> destination);
}

/// <summary>Signed source offset in DIP and a straight-alpha reflection.</summary>
public readonly record struct DisplacementSample(float OffsetX, float OffsetY, Color Highlight);
