using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed partial class GdiRetainedEffectTests
{
    [TestMethod, DataRow(16 * 1024 * 1024), DataRow(1)]
    public void RetainedFiltersMatchFreshPixelsAcrossClipTransformAndEpochChanges(int capacityBytes)
    {
        using var owner = new DrawingPanel();
        var cache = new DrawingRasterEffectCache(capacityBytes);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(1280, 820), 1600, 1025, 1.25, 1);
        uint epoch = 1;
        for (var step = 0; step < 6; step++)
        {
            if (step == 5) epoch++;
            using var actual = new Bitmap(info.PixelWidth, info.PixelHeight);
            using var expected = new Bitmap(info.PixelWidth, info.PixelHeight);
            var before = cache.Captures;
            Paint(actual, cache, true);
            Paint(expected, new DrawingRasterEffectCache(), false);
            CollectionAssert.AreEqual(Pixels(expected), Pixels(actual), $"step {step}");
            if (step == 1 && capacityBytes > 1) Assert.AreEqual(before, cache.Captures, "Stable layers skip readback.");
            if (step >= 2 || capacityBytes == 1) Assert.IsTrue(cache.Captures > before, "Changed or over-budget layers cannot reuse pixels.");

            void Paint(Bitmap target, DrawingRasterEffectCache effects, bool keyed)
            {
                using var graphics = Graphics.FromImage(target);
                graphics.Clear(System.Drawing.Color.White);
                using var session = new WinFormsDrawingSession(graphics, info, owner, () => { }, effects);
                var context = session.Context;
                context.ConcatTransform(DrawingTransform.Translation(step >= 4 ? 120.8 : step == 3 ? 90.4 : 40.4, 50.2));
                context.ClipRectangle(new Rect(0, 0, step == 2 ? 90 : 160, 120));
                var bounds = new Rect(-12, -12, 164, 104);
                using var outer = keyed
                    ? ((IElementKeyedRasterEffectLayerDrawingContext)context).PushBlur(2, 32 * 1024 * 1024, bounds, new(owner, epoch, 0))
                    : ((IBoundedRasterEffectLayerDrawingContext)context).PushBlur(2, 32 * 1024 * 1024, bounds);
                using var inner = keyed
                    ? ((IElementKeyedRasterEffectLayerDrawingContext)context).PushBlur(2, 32 * 1024 * 1024, bounds, new(owner, epoch, 1))
                    : ((IBoundedRasterEffectLayerDrawingContext)context).PushBlur(2, 32 * 1024 * 1024, bounds);
                context.FillRectangle(new Rect(10, 10, 120, 60), step == 5 ? Colors.Blue : Colors.Red);
            }
        }
    }

    [TestMethod]
    public void BoundedOpacityMatchesFullSurfaceWithFractionalDpiNestedLayersAndClipping()
    {
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(1280, 820), 1600, 1025, 1.25, 1);
        using var expected = new Bitmap(info.PixelWidth, info.PixelHeight);
        using var actual = new Bitmap(info.PixelWidth, info.PixelHeight);
        Paint(expected, false); Paint(actual, true);
        CollectionAssert.AreEqual(Pixels(expected), Pixels(actual));
        foreach (var bounded in new[] { false, true })
        {
            var timings = new List<double>();
            for (var i = 0; i < 12; i++)
            {
                var timer = Stopwatch.StartNew(); Paint(actual, bounded);
                timings.Add(timer.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"GDI opacity microbenchmark 1280x820 DIP @125%, bounded={bounded}: {timings.OrderBy(value => value).ElementAt(6):F2}ms/frame");
        }
        void Paint(Bitmap bitmap, bool bounded)
        {
            using var graphics = Graphics.FromImage(bitmap); graphics.Clear(System.Drawing.Color.Black);
            using var session = new WinFormsDrawingSession(graphics, info, () => { });
            var context = session.Context;
            context.ConcatTransform(DrawingTransform.Translation(80.4, 45.2));
            context.ClipRectangle(new Rect(5, 0, 100, 100));
            using var group = bounded
                ? ((IBoundedOpacityLayerDrawingContext)context).PushOpacity(.6, new Rect(0, 0, 140, 100))
                : ((IOpacityLayerDrawingContext)context).PushOpacity(.6);
            context.FillRectangle(new Rect(0, 0, 100, 70), Colors.Red);
            using var nested = bounded
                ? ((IBoundedOpacityLayerDrawingContext)context).PushOpacity(.5, new Rect(20, 10, 100, 70))
                : ((IOpacityLayerDrawingContext)context).PushOpacity(.5);
            context.FillRectangle(new Rect(20, 10, 100, 70), DrawingColor.FromArgb(220, 0, 0, 255));
        }
    }
}
