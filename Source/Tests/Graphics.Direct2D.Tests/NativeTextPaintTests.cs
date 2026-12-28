using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class NativeTextPaintTests
{
    [TestMethod]
    public void NativeGlyphOutlineCallbackDrawsLatinCjkAndBidiAtHighDpi()
    {
        using var device=new Direct3D11Device();IGpuSurfaceLease? output=null;
        using var backend=new Direct2DGpuDrawingBackend((lease,_)=>output=lease,device);
        var info=new RenderSurfaceInfo(new Size(400,100),800,200,2,1);
        using(var frame=backend.BeginGpuDraw(info,new(1,TimeSpan.Zero,TimeSpan.Zero)))
        {
            var text=(ITextStrokeDrawingContext)frame.Context;
            using var layout=text.CreateTextLayout(new("Outline 中文 אבג",new FontDescriptor("Arial",32)));
            text.StrokeTextLayout(layout,new Point(10,10),Colors.Red,new DrawingStrokeStyle(1.5));
        }
        var pixels=GpuPixelProbe.Read(device,output!);
        var ink=0;for(var i=0;i<pixels.Length;i+=4)if(pixels[i+2]>100&&pixels[i+3]>50)ink++;
        Assert.IsTrue(ink>200,$"Native glyph outlines must render real ink: {ink}.");
    }
    [TestMethod]
    public void ExternalSurfaceUploadHasIndependentLifetimeAndUsesNativePixels()
    {
        using var device=new Direct3D11Device();IGpuSurfaceLease? output=null;
        var backend=new Direct2DGpuDrawingBackend((lease,_)=>output=lease,device);
        var producer=new Image();
        try
        {
            using(var frame=backend.BeginGpuDraw(new(new Size(32,32),32,32,1,1),new(1,TimeSpan.Zero,TimeSpan.Zero)))
                Assert.IsTrue(((IExternalImageDrawingContext)frame.Context).DrawExternalImage(producer,new Rect(0,0,2,2),new Rect(0,0,32,32)));
            var pixels=GpuPixelProbe.Read(device,output!);Assert.AreEqual(255,pixels[(16*32+16)*4+2]);
            producer.Dispose();
            Assert.ThrowsExactly<ObjectDisposedException>(()=>producer.Last!.SetPixels([0,0,0,0],4));
            // A distinct frame can also outlive its drawing backend.
            using(var frame=backend.BeginGpuDraw(new(new Size(32,32),32,32,1,1),new(2,TimeSpan.Zero,TimeSpan.Zero)))
                ((IExternalImageDrawingContext)frame.Context).DrawExternalImage(producer,new Rect(0,0,2,2),new Rect(0,0,32,32));
            backend.Dispose();producer.Dispose();
        }
        finally {producer.Dispose();backend.Dispose();}
    }
    private sealed class Image:IExternalDrawingImage,IExternalImageSurfaceSource<Direct2DImageSurface>,IDisposable
    {
        private Direct2DImageSurface? _surface;
        internal Direct2DImageSurface? Last;
        public int PixelWidth=>2;public int PixelHeight=>2;
        public T? GetFeature<T>()where T:class=>this as T;
        public Direct2DImageSurface GetSurface(object deviceIdentity,Func<Direct2DImageSurface> allocate)
        { _surface??=allocate();Last=_surface;_surface.SetPixels([0,0,255,255,0,0,255,255,0,0,255,255,0,0,255,255],8);return _surface; }
        public void Dispose(){_surface?.Dispose();_surface=null;}
    }
}
