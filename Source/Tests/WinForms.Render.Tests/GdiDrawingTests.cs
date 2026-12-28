using System.Drawing;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class GdiDrawingTests
{
    private static readonly RenderSurfaceInfo Info = new(new MicroSugar.Mxui.Size(300, 200), 450, 300, 1.5, 0);

    // Large fills, repeated grid lines and text in a full-surface opacity layer: every screen-only fast path.
    private static void Paint(IDrawingContext context)
    {
        context.FillRectangle(new Rect(4.3, 5.2, 290.4, 188.7), Colors.LightGray);
        var grid = new DrawingPathBuilder();
        for (var x = 2; x < 298; x += 6) { grid.MoveTo(x, 2); grid.LineTo(x, 198); }
        for (var y = 2; y < 198; y += 6) { grid.MoveTo(2, y); grid.LineTo(298, y); }
        ((IPathClipDrawingContext)context).StrokePath(grid.Build(), Colors.Red);
        using var layer = ((IOpacityLayerDrawingContext)context).PushOpacity(.8);
        var text = (ITextLayoutContext)context;
        using var layout = text.CreateTextLayout(new TextLayoutRequest("Mxui 中文 GDI+"));
        text.DrawTextLayout(layout, new MicroSugar.Mxui.Point(20, 60), Colors.Black);
    }

    private static byte[] Draw(GdiDrawingPurpose purpose)
    {
        using var bitmap = new Bitmap(Info.PixelWidth, Info.PixelHeight, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var session = GdiDrawing.Begin(graphics, Info, purpose)) Paint(session.Context);
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new byte[data.Stride * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return pixels;
        }
        finally { bitmap.UnlockBits(data); }
    }

    [TestMethod]
    public void ScreenCaptureWithoutWinFormsMatchesTheWinFormsBackend() =>
        CollectionAssert.AreEqual(new WinFormsDrawingSnapshotBackend().Capture(Info, Paint).CopyRgba32Pixels(),
            new GdiDrawingSnapshotBackend().Capture(Info, Paint).CopyRgba32Pixels());

    [TestMethod]
    public void PrintingSendsGridLinesToTheDriverInsteadOfAMask()
    {
        var masks = 0;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage.StartsWith("Gdi.Grid.", StringComparison.Ordinal)) masks++; });
        var screen = Draw(GdiDrawingPurpose.Screen); Assert.IsGreaterThan(0, masks);
        masks = 0;
        var print = Draw(GdiDrawingPurpose.Print); Assert.AreEqual(0, masks);
        Assert.IsTrue(screen.Any(value => value != 0)); Assert.IsTrue(print.Any(value => value != 0));
    }

    [TestMethod]
    public void DisposingTheSessionLeavesTheCallersGraphicsUsableAndUnchanged()
    {
        using var bitmap = new Bitmap(40, 40);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.TranslateTransform(3, 4);
        using (var session = GdiDrawing.Begin(graphics, new RenderSurfaceInfo(new MicroSugar.Mxui.Size(20, 20), 40, 40, 2, 0)))
            session.Context.ConcatTransform(DrawingTransform.Translation(7, 8));
        using var transform = graphics.Transform;
        Assert.AreEqual(3f, transform.OffsetX); Assert.AreEqual(4f, transform.OffsetY); Assert.AreEqual(1f, transform.Elements[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GdiDrawing.Begin(graphics, Info, (GdiDrawingPurpose)9));
    }
}
