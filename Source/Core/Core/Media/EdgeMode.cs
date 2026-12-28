namespace MicroSugar.Mxui.Media;

/// <summary>Edge rendering of vector shapes (standard EdgeMode).</summary>
public enum EdgeMode
{
    /// <summary>The backend default (antialiased).</summary>
    Unspecified,
    /// <summary>Shape edges are antialiased.</summary>
    Antialias,
    /// <summary>Shape edges snap to whole pixels without blending (crisp hairlines, pixel-art geometry).</summary>
    Aliased
}
