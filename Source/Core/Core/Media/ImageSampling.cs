namespace MicroSugar.Mxui.Media;

/// <summary>Sampling requested when image pixels are mapped to logical coordinates.
/// Shared by native and drawing image consumers.</summary>
public enum ImageSampling
{
    /// <summary>Interpolate neighboring pixels. The default for photographs and icons.</summary>
    Linear,

    /// <summary>Select the nearest source pixel without blending. Useful for pixel art.</summary>
    Nearest,

    /// <summary>The backend's best smoothing for downscaling and upscaling (cubic where available; linear otherwise).
    /// Standard BitmapInterpolationMode.HighQuality.</summary>
    HighQuality,
}
