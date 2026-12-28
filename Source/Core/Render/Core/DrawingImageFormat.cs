namespace MicroSugar.Mxui.Rendering;

/// <summary>CPU pixel storage formats accepted by immediate-mode drawing resources.</summary>
public enum DrawingPixelFormat
{
    /// <summary>Eight-bit red, green, blue and alpha bytes in that order.</summary>
    Rgba32
}

/// <summary>Describes whether stored color channels already include alpha multiplication.</summary>
public enum DrawingAlphaMode
{
    /// <summary>Color channels are independent of alpha and are premultiplied only by native adapters that require it.</summary>
    Straight
}

/// <summary>Color interpretation used by immediate-mode image resources.</summary>
public enum DrawingColorSpace
{
    /// <summary>RGBA channel values are interpreted in the sRGB color space.</summary>
    Srgb
}

