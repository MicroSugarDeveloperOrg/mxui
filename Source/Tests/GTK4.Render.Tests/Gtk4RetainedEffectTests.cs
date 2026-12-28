using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class Gtk4RetainedEffectTests
{
    private const long Budget = 64L << 20;
    private static readonly Rect Bounds = new(40, 40, 552, 280);

    private static byte[] Paint(DrawingRasterEffectCache cache, EffectLayerKey key, bool shadow,
        out double ms, double sigma = 8, double shift = 0, int clip = 640, long generation = 1,
        double scale = 1, bool complex = false, bool unbounded = false)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 640, 360);
        using var native = new Cairo.Context(target);
        native.Translate(shift, 0);
        if (complex)
        {
            native.Arc(300, 160, 140, 0, Math.PI * 2);
            native.Clip();
        }
        var info = new RenderSurfaceInfo(new Size(640, 360), 640, 360, scale, scale, generation);
        using var session = new Gtk4DrawingSession(native, info, cache, () => { }, cache);
        session.ClipRectangle(new Rect(0, 0, clip, 360));
        var start = Stopwatch.GetTimestamp();
        using (shadow
            ? unbounded ? session.PushDropShadow(sigma, 4, 7, Colors.Black, Budget, key)
                        : session.PushDropShadow(sigma, 4, 7, Colors.Black, Budget, Bounds, key)
            : unbounded ? session.PushBlur(sigma, Budget, key) : session.PushBlur(sigma, Budget, Bounds, key))
        {
            session.FillRectangle(new Rect(56, 54, 392, 212), Colors.Blue);
            session.FillRectangle(new Rect(105, 64, 75, 160), Colors.Red);
        }
        target.Flush();
        ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return target.GetData().ToArray();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RetainedPixelsMatchFullCaptureAndDynamicFiltersAlwaysRecapture(bool shadow)
    {
        Gtk.Module.Initialize();
        using var owner = new DrawingPanel();
        var keyed = new DrawingRasterEffectCache();
        var baseline = new DrawingRasterEffectCache();
        var key = new EffectLayerKey(owner, 1);
        for (int i = -4; i < 32; ++i)
        {
            double sigma = i < 24 ? 8 : 8 + (i - 23) * .125;
            var original = Paint(baseline, default, shadow, out var originalMs, sigma);
            var actual = Paint(keyed, key, shadow, out var retainedMs, sigma);
            Assert.IsTrue(original.AsSpan().SequenceEqual(actual), $"Frame {i}");
            if (i >= 0) Console.WriteLine(FormattableString.Invariant($"pair {shadow} {i} {originalMs:F6} {retainedMs:F6} {keyed.Captures}"));
        }
        Assert.AreEqual(36L, baseline.Captures);
        Assert.AreEqual(9L, keyed.Captures);
    }

    [TestMethod]
    public void ReuseRequiresMatchingEpochSlotTransformClipScaleAndDevice()
    {
        Gtk.Module.Initialize();
        using var owner = new DrawingPanel();
        var cache = new DrawingRasterEffectCache();
        var key = new EffectLayerKey(owner, 1);
        Paint(cache, key, false, out _);
        Paint(cache, key, false, out _);
        Assert.AreEqual(1L, cache.Captures);
        Paint(cache, key, false, out _, shift: .5);
        Paint(cache, key, false, out _, clip: 300);
        Paint(cache, key, false, out _, generation: 2);
        Paint(cache, key, false, out _, scale: 1.25);
        Paint(cache, key, true, out _);
        Paint(cache, key, false, out _, complex: true);
        Paint(cache, key, false, out _, complex: true);
        Paint(cache, new EffectLayerKey(owner, 1, 1), false, out _);
        Paint(cache, new EffectLayerKey(owner, 2), false, out _);
        Assert.AreEqual(10L, cache.Captures);
        cache.Clear();
        Paint(cache, key, false, out _, unbounded: true);
        Paint(cache, key, false, out _, unbounded: true);
        Assert.AreEqual(11L, cache.Captures);
        cache.Clear();
        Paint(cache, key, false, out _, unbounded: true);
        Assert.AreEqual(12L, cache.Captures);
        // One 392 x 212 source with 24px blur margins fits, two do not.
        var limited = new DrawingRasterEffectCache(500000);
        Paint(limited, key, false, out _);
        Paint(limited, key, false, out _);
        Paint(limited, new EffectLayerKey(owner, 1, 1), false, out _);
        Paint(limited, key, false, out _);
        Assert.AreEqual(3L, limited.Captures);
        var small = new DrawingRasterEffectCache(64);
        Paint(small, key, false, out _);
        Paint(small, key, false, out _);
        Assert.AreEqual(2L, small.Captures);
    }
}
