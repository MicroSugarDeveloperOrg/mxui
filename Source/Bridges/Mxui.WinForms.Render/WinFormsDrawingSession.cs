using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>The GDI+ session of WinForms surfaces and captures: adds glyph coverage, backdrop captures
/// and the application's default font.</summary>
internal sealed partial class WinFormsDrawingSession : GdiDrawingSession
{
    internal WinFormsDrawingSession(Graphics graphics, RenderSurfaceInfo info, Action onDisposed)
        : base(graphics, info, onDisposed) { }

    internal WinFormsDrawingSession(Graphics graphics, RenderSurfaceInfo info, object layoutOwner, Action onDisposed)
        : base(graphics, info, layoutOwner, onDisposed, new DrawingRasterEffectCache()) { }

    internal WinFormsDrawingSession(Graphics graphics, RenderSurfaceInfo info, object layoutOwner,
        Action onDisposed, DrawingRasterEffectCache effectCache, DrawingNativeImageCache<Bitmap>? imageCache = null, GdiPathCache? pathCache = null,
        TextLayoutScope? textScope = null)
        : base(graphics, info, layoutOwner, onDisposed, effectCache, imageCache, pathCache, textScope) { }

    private protected override Func<System.Drawing.FontFamily>? DefaultFamily => WinFormsFonts.DefaultFamily;

    /// <summary>Lays out text outside a session with the same fonts as a session.</summary>
    internal static GdiTextLayout CreateLayout(Graphics graphics, TextLayoutRequest request, object owner, long generation) =>
        GdiTextLayout.Create(graphics, request, owner, generation, WinFormsFonts.DefaultFamily);
}
