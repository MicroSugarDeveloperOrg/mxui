namespace MicroSugar.Mxui.Rendering;

/// <summary>A native failure with an explicit recovery contract; argument errors and
/// unsupported transports are deliberately not classified by their message text.</summary>
public enum GpuRenderingFailure { DeviceLost, SurfaceLost, SynchronizationFailed, AdapterUnavailable }

public class GpuRenderingException : InvalidOperationException
{
    public GpuRenderingFailure Failure { get; }
    /// <summary>The borrowed 2D device/context must be replaced by its owner.</summary>
    public bool ConsumerDeviceLost { get; }
    public GpuRenderingException(GpuRenderingFailure failure, string message,
        bool consumerDeviceLost = false, Exception? inner = null) : base(message, inner)
    { Failure = failure; ConsumerDeviceLost = consumerDeviceLost; }
}
