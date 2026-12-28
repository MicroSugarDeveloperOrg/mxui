using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Ink = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class GdiTextLineCacheTests
{
    [TestMethod]
    public void RecreatedLayoutsReuseOnlyImmutableLinesAndKeepIndependentNativeLifetimes()
    {
        using var bitmap = new Bitmap(800, 500); using var graphics = Graphics.FromImage(bitmap);
        var effects = new DrawingRasterEffectCache(); var owner = new object(); var shapes = 0; var hits = 0;
        using var counters = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Text.Gdi.BuildLines") shapes++; if (sample.Stage == "Text.Gdi.LineCache.Hit") hits++; });
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(800, 500), 800, 500, 1, 1), owner, () => { }, effects);
        var context = (ITextLayoutContext)session.Context;
        TextLayoutRequest Request(double width = 300) => new("中文 abc e\u0301 שלום", new FontDescriptor(fontSize: 18), new Size(width, 70)) { PreferSharedMeasurements = true };
        var first = context.CreateTextLayout(Request()); using var second = context.CreateTextLayout(Request());
        Assert.AreEqual(1, shapes); Assert.AreEqual(1, hits); Assert.AreNotSame(first, second);
        var size = first.Metrics.Size; first.Dispose();
        context.DrawTextLayout(second, new Point(10, 10), Ink.Blue);
        Assert.AreEqual(size, second.Metrics.Size);
        var caret = ((ITextHitTestContext)context).GetCaretBounds(second, 2); Assert.IsTrue(caret.Height > 0);
        using var changed = context.CreateTextLayout(Request(140)); Assert.AreEqual(2, shapes);
        GdiTextLayout.ClearCachedLines(owner);
        context.DrawTextLayout(second, new Point(10, 90), Ink.Black);
        using var rebuilt = context.CreateTextLayout(Request()); Assert.AreEqual(3, shapes);
        Assert.AreEqual(size, rebuilt.Metrics.Size);
    }

    [TestMethod]
    public void SurfaceGenerationInvalidatesCachedLinesWithoutInvalidatingOtherLiveLayouts()
    {
        using var bitmap = new Bitmap(500, 300); using var graphics = Graphics.FromImage(bitmap);
        var effects = new DrawingRasterEffectCache(); var owner = new object(); var shapes = 0;
        using var counters = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Text.Gdi.BuildLines") shapes++; });
        var request = new TextLayoutRequest("Generation 中文", new FontDescriptor(fontSize: 16), new Size(250, 50)) { PreferSharedMeasurements = true };
        using (var one = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(500, 300), 500, 300, 1, 1), owner, () => { }, effects))
        { using var layout = ((ITextLayoutContext)one.Context).CreateTextLayout(request); }
        using (var two = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(500, 300), 500, 300, 1, 2), owner, () => { }, effects))
        {
            var context = (ITextLayoutContext)two.Context; using var layout = context.CreateTextLayout(request);
            context.DrawTextLayout(layout, new Point(10, 10), Ink.Black);
        }
        Assert.AreEqual(2, shapes);
    }
    [TestMethod]
    public void OrdinaryEditorRequestsDoNotEnterTheSharedLabelCache()
    {
        using var bitmap = new Bitmap(400, 200); using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(400, 200), 400, 200, 1, 1), () => { });
        var shapes = 0; var hits = 0;
        using var counters = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Text.Gdi.BuildLines") shapes++; if (sample.Stage == "Text.Gdi.LineCache.Hit") hits++; });
        var context = (ITextLayoutContext)session.Context;
        using var one = context.CreateTextLayout(new TextLayoutRequest("editor draft", new FontDescriptor(fontSize: 16)));
        using var two = context.CreateTextLayout(new TextLayoutRequest("editor draft", new FontDescriptor(fontSize: 16)));
        Assert.AreEqual(2, shapes); Assert.AreEqual(0, hits);
    }
}
