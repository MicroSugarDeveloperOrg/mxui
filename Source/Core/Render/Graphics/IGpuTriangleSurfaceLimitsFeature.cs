namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional host limits for a triangle output pool. Producers fit their
/// physical resolution before allocating slots; logical layout stays unchanged.
/// These are admission limits, not currently free memory or driver allocations.</summary>
public interface IGpuTriangleSurfaceLimitsFeature : IRenderSurfaceFeature
{
    int MaximumTrianglePixelDimension { get; }
    long MaximumTrianglePoolBytes { get; }
}

/// <summary>Optional same-queue producer with transient depth. A synchronous
/// default viewport may reuse one color target when its lease has no readers.
/// Zero means persistent depth or no capacity for a full-size target.</summary>
public interface IGpuTransientDepthFeature : IRenderSurfaceFeature
{
    bool UsesMemorylessDepth { get; }
    long SingleTargetBudgetBytes { get; }
}
