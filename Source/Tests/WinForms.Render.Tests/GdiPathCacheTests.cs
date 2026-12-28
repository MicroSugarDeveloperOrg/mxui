using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Colors = MicroSugar.Mxui.Media.Colors;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class GdiPathCacheTests
{
    [TestMethod]
    [DataRow(1d, 0d, false)]
    [DataRow(1.25d, 0.25d, true)]
    [DataRow(1.5d, -0.6d, false)]
    [DataRow(2d, 1.5d, true)]
    public void LargeOpaqueFillMatchesNativeCoverage(double scale, double offset, bool hole)
    {
        using var expected = new Bitmap(820, 740);
        using var actual = new Bitmap(820, 740);
        foreach (var bitmap in new[] { expected, actual })
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(System.Drawing.Color.FromArgb(100, 3, 12, 33));
            if (hole) graphics.ExcludeClip(new Rectangle(28, 32, 90, 110));
            var info = new RenderSurfaceInfo(new Size(820 / scale, 740 / scale), 820, 740, scale, scale, 1);
            using var session = new WinFormsDrawingSession(graphics, info, () => { });
            session.ConcatTransform(DrawingTransform.Translation(offset, 3.25));
            session.ClipRectangle(new(1.25, 2, 500, 440));
            if (bitmap == actual)
                session.FillRectangle(new Rect(0.5, 4, 360.25, 340), Colors.Blue);
            else
                graphics.FillRectangle(System.Drawing.Brushes.Blue, 0.5f, 4, 360.25f, 340);
            // The following draw must retain the original transform, clip and AA.
            graphics.FillEllipse(System.Drawing.Brushes.Red, 20, 40, 121, 66);
        }
        for (int y = 0; y < actual.Height; ++y)
            for (int x = 0; x < actual.Width; ++x)
                if (expected.GetPixel(x, y) != actual.GetPixel(x, y))
                    Assert.Fail($"Unexpected coverage at {x},{y} (scale {scale})");
    }

    private static DrawingPath Box(double inset) => new DrawingPathBuilder().MoveTo(inset, inset).LineTo(40-inset, inset).LineTo(40-inset, 40-inset).LineTo(inset, 40-inset).Close().Build();
    [TestMethod]
    [DataRow(1d, 255, true)] [DataRow(1.5d, 255, true)] [DataRow(2d, 128, true)]
    [DataRow(1d, 255, false)] [DataRow(1.5d, 255, false)]
    public void CachedRectangleStrokeMatchesNativePathWithTransformOverlapAndClip(double scale, int alpha, bool overlap)
    {
        var fast=new DrawingPathBuilder();var reference=new DrawingPathBuilder().MoveTo(0,0);
        foreach(var builder in new[]{fast,reference})foreach(var x in new[]{0d, overlap ? 73.25 : 173.25, overlap ? 145.5 : 345.5})
            builder.MoveTo(x,0).LineTo(x+120,0).LineTo(x+120,90).LineTo(x,90).Close();
        using var first=new Bitmap(200,200);using var second=new Bitmap(200,200);
        var info=new RenderSurfaceInfo(new Size(200/scale,200/scale),200,200,scale,scale,1);
        using var cache=new GdiPathCache();var transform=DrawingTransform.Translation(12.25,20.5).Concat(DrawingTransform.Scaling(.5,.5));
        void Paint(Bitmap bitmap, DrawingPath path)
        {
            using var graphics=Graphics.FromImage(bitmap);graphics.Clear(System.Drawing.Color.White);
            using var session=new WinFormsDrawingSession(graphics,info,new object(),()=>{},new DrawingRasterEffectCache(),pathCache:cache);
            session.ClipRectangle(new(3,4,90,70));session.ConcatTransform(transform);
            session.StrokePath(path,MicroSugar.Mxui.Media.Color.FromArgb((byte)alpha,12,48,80),new DrawingStrokeStyle(7.5,DrawingLineCap.Flat,DrawingLineJoin.Bevel));
        }
        Paint(first,fast.Build());Paint(second,reference.Build());
        for(var y=0;y<200;y++)for(var x=0;x<200;x++)if(first.GetPixel(x,y)!=second.GetPixel(x,y))Assert.Fail($"Cached rectangle stroke differs at {x},{y}, DPI={scale}, alpha={alpha}");
    }
    [TestMethod]
    public void CompoundRectanglesAndNativeRectangleBatchHaveEqualPixels()
    {
        var rectangles=Enumerable.Range(0,1500).Select(i=>new RectangleF(4+i%42*30,8+i/42*20,20,12)).ToArray();
        using var path=new System.Drawing.Drawing2D.GraphicsPath();path.AddRectangles(rectangles);
        using var first=new Bitmap(1280,780);using var second=new Bitmap(1280,780);
        using var pen=new Pen(System.Drawing.Color.Black,1){LineJoin=System.Drawing.Drawing2D.LineJoin.Bevel};
        using(var a=Graphics.FromImage(first))using(var b=Graphics.FromImage(second))
        {
            a.SmoothingMode=b.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            a.Clear(System.Drawing.Color.White);b.Clear(System.Drawing.Color.White);
            var watch=Stopwatch.StartNew();for(var i=0;i<3;i++)a.DrawPath(pen,path);watch.Stop();var pathMs=watch.Elapsed.TotalMilliseconds;
            watch.Restart();for(var i=0;i<3;i++)b.DrawRectangles(pen,rectangles);watch.Stop();
            Console.WriteLine($"1500 rectangle outlines /3: path={pathMs:F3}ms, rectangles={watch.Elapsed.TotalMilliseconds:F3}ms");
        }
        for(var y=0;y<780;y++)for(var x=0;x<1280;x++)if(first.GetPixel(x,y)!=second.GetPixel(x,y))Assert.Fail($"Rectangle outline differs at {x},{y}");
    }
    [TestMethod]
    public void ReuseAcrossFramesKeepsFillRuleAndDpiAndClipIndependent()
    {
        var builder = new DrawingPathBuilder();
        foreach (var inset in new[] { 0, 10 }) builder.MoveTo(inset, inset).LineTo(40-inset, inset).LineTo(40-inset, 40-inset).LineTo(inset, 40-inset).Close();
        var path = builder.Build();
        using var cache = new GdiPathCache(); using var bitmap = new Bitmap(100,100); using var graphics = Graphics.FromImage(bitmap);
        foreach (var scale in new[] { 1d, 2d, 1d }) foreach (var rule in new[] { DrawingFillRule.EvenOdd, DrawingFillRule.NonZero })
        {
            graphics.Clear(System.Drawing.Color.White);
            using (var session = new WinFormsDrawingSession(graphics, new(new Size(100/scale,100/scale),100,100,scale,scale,1), new object(), () => {}, new DrawingRasterEffectCache(), pathCache: cache))
            {
                using var state = session.Save(); session.ConcatTransform(DrawingTransform.Translation(2,2));
                session.ClipRectangle(new(0,0,35,35)); session.FillPath(path, Colors.Red, rule);
            }
            Assert.AreEqual(rule == DrawingFillRule.EvenOdd ? System.Drawing.Color.White.ToArgb() : System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel((int)(22*scale),(int)(22*scale)).ToArgb());
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel((int)(7*scale),(int)(7*scale)).ToArgb());
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel((int)(39*scale),(int)(7*scale)).ToArgb());
        }
        Assert.AreEqual(2L, cache.Creations); Assert.AreEqual(2,cache.Count);
        using var secondOwner = new GdiPathCache(); using var other = secondOwner.Acquire(path,DrawingFillRule.NonZero);
        Assert.AreEqual(1L,secondOwner.Creations); Assert.AreEqual(2L,cache.Creations);
    }
    [TestMethod]
    public void LruEvictionAndOversizedPathsReleaseNativeResources()
    {
        var cache = new GdiPathCache(2,10); var a=Box(1); var b=Box(2); var c=Box(3);
        System.Drawing.Drawing2D.GraphicsPath evicted;
        using(var lease=cache.Acquire(a,DrawingFillRule.NonZero)) evicted=lease.Value;
        using(var lease=cache.Acquire(b,DrawingFillRule.NonZero)) {}
        using(var lease=cache.Acquire(c,DrawingFillRule.NonZero)) {}
        Assert.AreEqual(2,cache.Count); Assert.AreEqual(10,cache.CommandCount);
        Assert.ThrowsExactly<ArgumentException>(() => _ = evicted.PointCount);
        var large = new DrawingPathBuilder().MoveTo(0,0); for(var i=0;i<20;i++) large.LineTo(i,i);
        System.Drawing.Drawing2D.GraphicsPath temporary;
        using(var lease=cache.Acquire(large.Build(),DrawingFillRule.NonZero)) temporary=lease.Value;
        Assert.AreEqual(2,cache.Count); Assert.ThrowsExactly<ArgumentException>(() => _ = temporary.PointCount);
        // LongRunning on the default scheduler uses a dedicated thread, even when waited synchronously.
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            Task.Factory.StartNew(
                () =>
                {
                    using var lease = cache.Acquire(a, DrawingFillRule.NonZero);
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).GetAwaiter().GetResult());
        cache.Dispose(); cache.Dispose(); Assert.AreEqual(0,cache.Count);
        Assert.ThrowsExactly<ObjectDisposedException>(() => cache.Acquire(a,DrawingFillRule.NonZero));
    }
    [TestMethod]
    public void RepeatedOverviewNativePathConversionIsAvoided()
    {
        var builder = new DrawingPathBuilder(); for(var i=0;i<512;i++) builder.MoveTo(i,0).LineTo(i,600);
        var path=builder.Build(); using var cache=new GdiPathCache();
        using(var warm=cache.Acquire(path,DrawingFillRule.NonZero)) {}
        var watch=Stopwatch.StartNew(); for(var i=0;i<500;i++) using(WinFormsDrawingSession.CreatePath(path)) {} watch.Stop(); var uncached=watch.Elapsed.TotalMilliseconds;
        watch.Restart(); for(var i=0;i<500;i++) using(cache.Acquire(path,DrawingFillRule.NonZero)) {} watch.Stop();
        Console.WriteLine($"512 segments / 500 conversions: uncached {uncached:F3} ms; cached {watch.Elapsed.TotalMilliseconds:F3} ms");
        Assert.AreEqual(1L,cache.Creations);
    }
}
