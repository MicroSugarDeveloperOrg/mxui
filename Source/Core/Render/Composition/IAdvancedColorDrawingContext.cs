namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>The actual working space of this drawing session, not a promise inferred from
/// a decoder or monitor. An HDR producer must check this before importing any pixels.</summary>
public interface IAdvancedColorDrawingContext
{
    GpuColorSpace WorkingColorSpace { get; }
}

/// <summary>Optional color description of an external GPU image. Absent means legacy BGRA8 sRGB.
/// The producer must describe the converted texture, rather than its compressed source.</summary>
public interface IExternalImageColorSource
{
    GpuColorSpace ColorSpace { get; }
    GpuPixelFormat PixelFormat { get; }
}
