using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Selector contrast of the colour pickers (standard :dark-selector / :light-selector).</summary>
internal static class DrawingColorSelectorContrast
{
    /// <summary>A light colour (relative luminance over a light background, by alpha, above one half) takes a dark selector.</summary>
    internal static bool NeedsDarkSelector(Color color)
    {
        static double Linear(byte channel) { var c = channel / 255d; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var luminance = 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        var alpha = color.A / 255d;
        return luminance * alpha + (1 - alpha) > 0.5;
    }
}
