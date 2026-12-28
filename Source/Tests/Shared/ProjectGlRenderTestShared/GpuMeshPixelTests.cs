using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Microsoft.VisualStudio.TestTools.UnitTesting;

#if MXUI_SKIA_GPU_TEST
namespace MicroSugar.Mxui.SkiaGpu.Tests;
#elif MXUI_GLES
namespace MicroSugar.Mxui.OpenGles.Tests;
#else
namespace MicroSugar.Mxui.OpenGl.Tests;
#endif
public sealed unsafe partial class Gpu2DPixelTests
{
    [TestMethod]
    public void IndexedMeshesImportIntoClipped2DWithoutLeakingDepthState() => Run((native, device) =>
    {
        using var lease = device.CreateGpuSurface(64, 64);
        float[] v = [-.9f, -.9f, .5f, 0, 0, 1, 1, 1, 1, 1, 0, 0, .9f, -.9f, .5f, 0, 0, 1, 1, 1, 1, 1, 1, 0, 0, .9f, .5f, 0, 0, 1, 1, 1, 1, 1, .5f, 1];
        var red = new GpuTextureData(1, 1, new byte[] { 255, 0, 0, 255 });
        var front = new GpuTriangleBatch(v, new uint[] { 0, 1, 2 }, Matrix4x4.CreateTranslation(0, 0, -.25f), new Vector4(0, 0, 1, 1));
        var back = new GpuTriangleBatch(v, new uint[] { 0, 1, 2 }, Matrix4x4.Identity, Vector4.One, red, ambient: 0, lightIntensity: .5f);
        // Verify a visible sampled texture and Lambert intensity before depth occludes it.
        Assert.IsTrue(lease.TryBeginWrite(out var textured));
        using (textured)
        {
            device.RenderTriangles(textured!, new[] { back }, Matrix4x4.Identity, true);
            textured!.Publish();
        }
        var litPixels = Draw(native, device, c =>
            Assert.IsTrue(((IGpuSurfaceDrawingContext)c).DrawGpuSurface(lease, new(20, 20, 64, 64))));
        Pixel(litPixels, 52, 52, 128, 0, 0, 255);
        Assert.IsTrue(lease.TryBeginWrite(out var writing));
        using (writing)
        {
            device.RenderTriangles(writing!, new[] { front, back }, Matrix4x4.Identity, true);
            writing!.Publish();
        }

        var pixels = Draw(native, device, c =>
        {
            c.FillRectangle(new(0, 0, 128, 128), Green);
            using (c.Save())
            {
                c.ClipRectangle(new(20, 20, 48, 64));
                Assert.IsTrue(((IGpuSurfaceDrawingContext)c).DrawGpuSurface(lease, new(20, 20, 64, 64)));
            }

            c.FillRectangle(new(96, 96, 16, 16), Red);
        });
        Pixel(pixels, 52, 52, 0, 0, 255, 255);
        Pixel(pixels, 76, 52, 0, 255, 0, 255);
        Pixel(pixels, 100, 100, 255, 0, 0, 255);
        using var readScope = lease.TryAcquireRead(out var reading) ? reading : throw new Exception("Missing GPU frame");
        Assert.IsFalse(lease.TryBeginWrite(out _));
        lease.Dispose();
        Assert.IsFalse(lease.IsValid);
    });
    [TestMethod]
    public void MeshCacheReusesPosesAndUploadsDynamicGeometryAndTexturesIndependently() => Run((native, device) =>
    {
        using var lease = device.CreateGpuSurface(64,64);
        float[] v = [-.9f,-.9f,.5f,0,0,1,1,1,1,1,0,0, .9f,-.9f,.5f,0,0,1,1,1,1,1,1,0, 0,.9f,.5f,0,0,1,1,1,1,1,.5f,1];
        var mesh = new GpuTriangleBatch(v,new uint[]{0,1,2},Matrix4x4.Identity,Vector4.One,
            new GpuTextureData(1,1,new byte[]{255,0,0,255}));
        Submit(mesh);
        var feature = (IGpuMeshDiagnosticsFeature)device;
        var d = feature.MeshDiagnostics;
        var geometry = d.GeometryUploads; var images = d.TextureUploads; var bytes = d.UploadedBytes;
        for(var i=0;i<8;i++) Submit(mesh.WithWorld(Matrix4x4.CreateTranslation(i*.005f,0,0)));
        Assert.AreEqual(geometry,d.GeometryUploads); Assert.AreEqual(images,d.TextureUploads); Assert.AreEqual(bytes,d.UploadedBytes);
        Assert.IsTrue(d.CacheHits>=16);
        var green = mesh.WithTexture(new GpuTextureData(1,1,new byte[]{0,255,0,255})); Submit(green);
        Assert.AreEqual(geometry,d.GeometryUploads); Assert.AreEqual(images+1,d.TextureUploads);
        var pixels = Draw(native,device,c=>Assert.IsTrue(((IGpuSurfaceDrawingContext)c).DrawGpuSurface(lease,new(20,20,64,64))));
        Pixel(pixels,52,52,0,255,0,255);
        for(var i=0;i<v.Length;i+=12) v[i]+=3;
        Submit(green.WithGeometry(v,green.Indices.Span));
        Assert.AreEqual(geometry+1,d.GeometryUploads); Assert.AreEqual(images+1,d.TextureUploads);
        pixels = Draw(native,device,c=>Assert.IsTrue(((IGpuSurfaceDrawingContext)c).DrawGpuSurface(lease,new(20,20,64,64))));
        Pixel(pixels,52,52,0,0,0,0);
        Assert.IsTrue(d.ResidentBytes>0); Assert.IsTrue(d.LastUploadDuration>=TimeSpan.Zero);
        void Submit(GpuTriangleBatch batch)
        {
            Assert.IsTrue(lease.TryBeginWrite(out var write));
            using(write) { device.RenderTriangles(write!,new[]{batch},Matrix4x4.Identity,true); write!.Publish(); }
        }
    });

    [TestMethod]
    public void TransparentModelsSortAndBlendPremultipliedPixelsWithoutWritingDepth() => Run((native,device)=>
    {
        using var lease=device.CreateGpuSurface(64,64);
        float[] v=[-.9f,-.9f,.5f,0,0,1,1,1,1,1,0,0, .9f,-.9f,.5f,0,0,1,1,1,1,1,1,0, 0,.9f,.5f,0,0,1,1,1,1,1,.5f,1];
        var near=new GpuTriangleBatch(v,new uint[]{0,1,2},Matrix4x4.CreateTranslation(0,0,-.25f),new(1,0,0,.5f),alphaMode:GpuMeshAlphaMode.Blend);
        var far=new GpuTriangleBatch(v,new uint[]{0,1,2},Matrix4x4.CreateTranslation(0,0,.25f),new(0,0,1,.5f),alphaMode:GpuMeshAlphaMode.Blend);
        Assert.IsTrue(lease.TryBeginWrite(out var writing));
        using(writing){device.RenderTriangles(writing!,new[]{near,far},Matrix4x4.Identity,true);writing!.Publish();}
        var pixels=Draw(native,device,c=>Assert.IsTrue(((IGpuSurfaceDrawingContext)c).DrawGpuSurface(lease,new(20,20,64,64))));
        Pixel(pixels,52,52,128,0,64,191);
        // Borrowed state must be usable for an ordinary 2D draw after a blend mesh.
        pixels=Draw(native,device,c=>c.FillRectangle(new(0,0,128,128),Green));
        Pixel(pixels,52,52,0,255,0,255);
    });

}
