namespace MicroSugar.Mxui.Rendering;

/// <summary>Specifies the byte order of a premultiplied raster pixel.</summary>
public enum RasterFrameChannelOrder
{
    /// <summary>Red, green, blue and alpha in memory order.</summary>
    Rgba32,
    /// <summary>Blue, green, red and alpha in memory order.</summary>
    Bgra32
}

/// <summary>
/// Optional presentation of a top-left premultiplied 32-bit raster frame in the host's channel order.
/// Pixels are borrowed for the duration of the call. A host that needs them afterward
/// must copy them into its own storage before returning.
/// </summary>
public interface IRenderSurfaceRasterFrameFeature : IRenderSurfaceFeature
{
    /// <summary>Gets the required premultiplied channel order.</summary>
    RasterFrameChannelOrder ChannelOrder { get; }
    /// <summary>Borrows the top-left pixel pointer only for this call. Rows are rowBytes apart. Returns false when the frame cannot be presented.</summary>
    bool TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes);
}
