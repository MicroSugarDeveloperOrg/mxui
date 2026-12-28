namespace MicroSugar.Mxui.Rendering;

/// <summary>The worker writes its own producer image, never the consumer write
/// lease. A canceled output can retire immediately; late result disposal must
/// resolve producer synchronization without accessing the consumer UI/context.</summary>
public interface IGpuIndependentBackgroundProducerFeature : IRenderSurfaceFeature { }
