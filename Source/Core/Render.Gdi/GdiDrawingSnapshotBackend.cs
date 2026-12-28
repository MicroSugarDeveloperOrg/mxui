using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.Gdi;

/// <summary>Draws scenes to images with GDI+. No window, WinForms, Skia or GPU device is required.</summary>
public sealed class GdiDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
{
    /// <inheritdoc />
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        base.TryGetTextLayoutProvider(pixelScale, out _);
        provider = new GdiSnapshotTextProvider(pixelScale, null);
        return true;
    }

    /// <inheritdoc />
    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter) =>
        FromPremultipliedPixels(info, Capture(info, painter, static (graphics, info) => new GdiDrawingSession(graphics, info, static () => { })), bgra: true);

    internal static byte[] Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter, Func<Graphics, RenderSurfaceInfo, GdiDrawingSession> begin)
    {
        using var bitmap = new Bitmap(info.PixelWidth, info.PixelHeight, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var session = begin(graphics, info))
        { graphics.Clear(System.Drawing.Color.Transparent); painter(session.Context); }
        var pixels = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
        var data = bitmap.LockBits(new Rectangle(0, 0, info.PixelWidth, info.PixelHeight), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try { for (var y = 0; y < info.PixelHeight; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * info.PixelWidth * 4, info.PixelWidth * 4); }
        finally { bitmap.UnlockBits(data); }
        return pixels;
    }
}

internal class GdiSnapshotTextProvider(double scale, Func<FontFamily>? defaultFamily) : ITextLayoutProvider
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly TextLayoutScope _scope = new(new RenderSurfaceInfo(MicroSugar.Mxui.Size.Zero, 0, 0, scale, 0));
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("The snapshot provider belongs to its layout thread.");
        using var bitmap = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.PageUnit = GraphicsUnit.Pixel;
        graphics.ScaleTransform((float)scale, (float)scale);
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        TextLayout Shape(TextLayoutRequest value) => GdiTextLayout.Create(graphics, value, this, 0, defaultFamily)
            .BindGeometry(_scope, graphics, scale, scale);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    public ITextFormatter CreateTextFormatter(TextLayoutRequest paragraph) =>
        new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));
}
