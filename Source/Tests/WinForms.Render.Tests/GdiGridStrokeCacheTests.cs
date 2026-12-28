using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.WinForms.Rendering;
using DrawingColor=MicroSugar.Mxui.Media.Color;
namespace MicroSugar.Mxui.WinForms.Render.Tests;
[TestClass]
public sealed class GdiGridStrokeCacheTests
{
    private static DrawingPath Grid(bool reference=false)
    {
        var builder=new DrawingPathBuilder();if(reference)builder.MoveTo(0,0); // Same native geometry, ineligible for grid caching.
        for(var x=.25;x<1280;x+=12)builder.MoveTo(x,0).LineTo(x,780);
        for(var y=.5;y<780;y+=12)builder.MoveTo(0,y).LineTo(1280,y);
        return builder.Build();
    }
    [TestMethod]
    [DataRow(1d,64)] [DataRow(1.5d,64)] [DataRow(2d,173)] [DataRow(1.25d,255)]
    public void ReplayKeepsCoverageWithinOneChannelLevelAcrossClipsTransformsAndTransparentBackdrop(double scale,int alpha)
    {
        using var cache=new GdiPathCache();var path=Grid();var reference=Grid(true);
        using var a=new Bitmap((int)(1280*scale),(int)(780*scale));using var b=new Bitmap(a.Width,a.Height);
        var info=new RenderSurfaceInfo(new(1280,780),a.Width,a.Height,scale,scale,1);
        void Paint(Bitmap target,DrawingPath geometry,int frame)
        {
            using var g=Graphics.FromImage(target);g.Clear(Color.FromArgb(127,123,87,54));
            using(var backdrop=new SolidBrush(Color.FromArgb(153,17,97,204)))g.FillEllipse(backdrop,37,53,a.Width/2,a.Height/2);
            using var session=new WinFormsDrawingSession(g,info,new object(),()=>{},new DrawingRasterEffectCache(),pathCache:cache);
            using var saved=session.Save();
            session.ClipRectangle(new(3.2,4.1,1268.7,768.5));
            if(frame%2!=0) session.ClipPath(new DrawingPathBuilder().MoveTo(4,6).LineTo(1270,14).LineTo(1200,776).LineTo(11,731).Close().Build());
            session.ConcatTransform(DrawingTransform.Translation(frame<2?.25:1.5,frame<2?.5:2.25));
            session.StrokePath(geometry,DrawingColor.FromArgb((byte)(frame<3?alpha:255),25,(byte)(frame<3?45:97),80),new DrawingStrokeStyle(1,DrawingLineCap.Flat,DrawingLineJoin.Round));
        }
        for(var frame=0;frame<4;frame++)
        {
            Paint(a,path,frame);Paint(b,reference,frame);Equal(a,b);
            Assert.IsTrue(cache.GridStrokes.Bytes<=16*1024*1024);
        }
        Assert.AreEqual(1L,cache.GridStrokes.Creations);
        Assert.AreEqual(3L,cache.GridStrokes.Rasterizations,"Clip changes must reuse the mask; transform and color changes must not.");
        cache.Dispose();Assert.AreEqual(0L,cache.GridStrokes.Bytes);
    }
    [PerformanceBudget, TestMethod]
    public void WarmLargeGridReplayMeetsBudgetAndDoesNotGrowCache()
    {
        using var cache=new GdiPathCache();using var bitmap=new Bitmap(1280,780);using var graphics=Graphics.FromImage(bitmap);
        var path=Grid();var reference=Grid(true);var info=new RenderSurfaceInfo(new(1280,780),1280,780,1,1,1);
        void Paint(DrawingPath geometry)
        {
            graphics.Clear(Color.White);
            using var session=new WinFormsDrawingSession(graphics,info,new object(),()=>{},new DrawingRasterEffectCache(),pathCache:cache);
            session.StrokePath(geometry,DrawingColor.FromArgb(64,25,45,80),new DrawingStrokeStyle(1));
        }
        Paint(path);Paint(reference);
        var watch=Stopwatch.StartNew();for(var i=0;i<10;i++)Paint(reference);watch.Stop();var direct=watch.Elapsed.TotalMilliseconds;
        watch.Restart();for(var i=0;i<10;i++)Paint(path);watch.Stop();
        Console.WriteLine($"Full 1280x780 grid /10 native={direct:F3}ms replay={watch.Elapsed.TotalMilliseconds:F3}ms, cache={cache.GridStrokes.Bytes:N0} bytes");
        Assert.AreEqual(1L,cache.GridStrokes.Creations);Assert.IsTrue(watch.Elapsed.TotalMilliseconds<direct*.75);
    }
    [TestMethod]
    public void UnsupportedStrokeAndTransformStayVectorAndOversizedTargetReleasesMask()
    {
        using var cache=new GdiPathCache();using var bitmap=new Bitmap(1280,780);using var graphics=Graphics.FromImage(bitmap);
        var path=Grid();using var native=WinFormsDrawingSession.CreatePath(path);
        graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen=new Pen(Color.Black,1);
        Assert.IsTrue(cache.GridStrokes.TryDraw(path,native,graphics,pen,1280,780));
        pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
        Assert.IsFalse(cache.GridStrokes.TryDraw(path,native,graphics,pen,1280,780));
        pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Solid;graphics.RotateTransform(20);
        Assert.IsFalse(cache.GridStrokes.TryDraw(path,native,graphics,pen,1280,780));graphics.ResetTransform();
        Assert.IsFalse(cache.GridStrokes.TryDraw(path,native,graphics,pen,10000,10000));
        Assert.AreEqual(0L,cache.GridStrokes.Bytes);
    }    private static void Equal(Bitmap a,Bitmap b)
    {
        var rect=new Rectangle(0,0,a.Width,a.Height);var da=a.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);var db=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        var max=0;
        try{var ra=new byte[a.Width*4];var rb=new byte[ra.Length];for(var y=0;y<a.Height;y++){Marshal.Copy(da.Scan0+y*da.Stride,ra,0,ra.Length);Marshal.Copy(db.Scan0+y*db.Stride,rb,0,rb.Length);for(var i=0;i<ra.Length;i++)max=Math.Max(max,Math.Abs(ra[i]-rb[i]));}}
        finally{a.UnlockBits(da);b.UnlockBits(db);}
        Console.WriteLine($"Maximum channel difference={max}");Assert.IsTrue(max<=1);
    }
}
