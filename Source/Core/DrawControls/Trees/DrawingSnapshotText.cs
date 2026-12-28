using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Text layouts while <see cref="DrawingScene.CaptureToImage"/> or a visual brush copies a mounted scene,
/// for custom controls that cache their own layouts. A layout belongs to one render host and generation, so a cached on-screen layout must never be drawn
/// into a capture, and a capture must not replace the cache.</summary>
/// <example><code>
/// if (DrawingSnapshotText.TryGetLayout(text, request, out var layout)) return layout;
/// return _cached ??= text.CreateTextLayout(request);
/// </code></example>
public static class DrawingSnapshotText
{
    /// <summary>Whether <paramref name="context"/> draws such a copy instead of the mounted surface.
    /// False for <see cref="DrawingScene.RenderToImage"/>: an unmounted scene has no other surface.</summary>
    public static bool IsCapturing(ITextLayoutContext context) =>
        SnapshotTextLayouts.For(context ?? throw new ArgumentNullException(nameof(context))) is not null;

    /// <summary>During a capture, returns a layout owned by that capture; the caller must not cache or dispose it.
    /// Returns false otherwise, where the control uses its own cache.</summary>
    public static bool TryGetLayout(ITextLayoutContext context, TextLayoutRequest request,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TextLayout? layout)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (request is null) throw new ArgumentNullException(nameof(request));
        layout = SnapshotTextLayouts.For(context)?.Get(request);
        return layout is not null;
    }
}
