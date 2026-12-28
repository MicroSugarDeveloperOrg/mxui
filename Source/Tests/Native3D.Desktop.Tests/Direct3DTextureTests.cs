using System.Numerics;
using MicroSugar.Mxui.Graphics.Tests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Native3D.Tests;

[TestClass]
public sealed class Direct3DTextureTests
{
    [TestMethod]
    public void Real3DPixelsImportInto2DWithoutDeviceCopyAndIdleDoesNotRedraw()
    {
        using var device = new Direct3D11Device(); using var session = new Direct3D11Session();
        session.Attach(device); session.Resize(new(new Size(128, 96), 128, 96, 1, 1));
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        var cube = session.Render(frame)!; var pixels = GpuPixelProbe.Read(device, cube);
        Assert.IsTrue(pixels.Where((_, i) => i % 4 != 3).Count(value => value > 0) > 100, "Cube shader must produce actual colored pixels.");
        Assert.IsTrue(session.Diagnostics.HardwareAccelerated == true);
        var submissions = session.Diagnostics.SubmittedFrames;
        Assert.AreSame(cube, session.Render(frame)); Assert.AreEqual(submissions, session.Diagnostics.SubmittedFrames);
        // Warm idle path, then ensure it does not allocate a per-frame traversal/history.
        for (var i = 0; i < 10; i++) session.Render(frame);
        var idleBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) session.Render(frame);
        Assert.IsTrue(GC.GetAllocatedBytesForCurrentThread() - idleBytes <= 1024, "Idle producer must stay allocation-free apart from negligible runtime noise.");
        Assert.AreEqual(submissions, session.Diagnostics.SubmittedFrames);
        using var context = new Direct2DTextureContext(device); using var output = device.CreateGpuSurface(128, 96);
        Assert.IsTrue(output.TryBeginWrite(out var writing));
        using (writing)
        using (var target = context.CreateTarget(writing!))
        {
            using (var drawing = context.BeginDraw(target, writing!))
            {
                drawing.Clear(Vector4.Zero); Assert.IsTrue(drawing.DrawGpuSurface(cube, new Rect(0, 0, 128, 96)));
                drawing.FillRectangle(new Rect(0, 0, 8, 8), new(1, 0, 0, 1));
            }
            writing!.Publish();
        }
        var combined = GpuPixelProbe.Read(device, output);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, combined.Take(4).ToArray());
        var center = (48 * 128 + 64) * 4;
        CollectionAssert.AreEqual(pixels.Skip(center).Take(4).ToArray(), combined.Skip(center).Take(4).ToArray());
        session.Content = new Cube3DContent(Matrix4x4.CreateRotationY(.8f));
        var rotated = session.Render(frame)!; Assert.IsFalse(pixels.SequenceEqual(GpuPixelProbe.Read(device, rotated)));
        session.Content = null;
        Assert.IsTrue(GpuPixelProbe.Read(device, session.Render(frame)!).Where((_, i) => i % 4 != 3).All(v => v == 0));
        var beforeLogicalResize = session.Diagnostics.SubmittedFrames;
        session.Resize(new(new Size(256, 96), 128, 96, .5, 1, 1));
        session.Render(frame); Assert.AreEqual(beforeLogicalResize + 1, session.Diagnostics.SubmittedFrames);
        session.Resize(new(new Size(64, 64), 64, 64, 1, 2)); Assert.IsFalse(cube.IsValid);
        Assert.AreEqual(64, session.Render(frame)!.Descriptor.PixelWidth);
        session.Detach(); output.Dispose(); Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
    }
    [TestMethod]
    public void GeneralIndexedTextureAndLightingUseDepthInsteadOfSubmissionOrder()
    {
        using var device=new Direct3D11Device();using var pipeline=new Direct3D11Cube(device);using var lease=device.CreateGpuSurface(64,64);
        float[] vertices=[-.9f,-.9f,.5f,0,0,1,1,1,1,1,0,0,.9f,-.9f,.5f,0,0,1,1,1,1,1,1,0,0,.9f,.5f,0,0,1,1,1,1,1,.5f,1];
        var front=new GpuTriangleBatch(vertices,new uint[]{0,1,2},Matrix4x4.CreateTranslation(0,0,-.25f),Vector4.One,new GpuTextureData(1,1,new byte[]{255,0,0,255}),ambient:0,lightIntensity:.5f);
        var back=new GpuTriangleBatch(vertices,new uint[]{0,1,2},Matrix4x4.Identity,new Vector4(0,0,1,1));
        Assert.IsTrue(lease.TryBeginWrite(out var writing));using(writing){using var target=pipeline.CreateTarget(writing!);pipeline.Draw(target,Matrix4x4.Identity,64,64,true,new[]{front,back});writing!.Publish();}
        var pixels=GpuPixelProbe.Read(device,lease);var center=(32*64+32)*4;Assert.AreEqual(0,pixels[center]);Assert.AreEqual(0,pixels[center+1]);Assert.IsTrue(pixels[center+2]>=127&&pixels[center+2]<=128);Assert.AreEqual(255,pixels[center+3]);
        Assert.AreEqual(0,pixels[3],"Transparent untouched pixels must remain clear.");
    }
    [TestMethod]
    public void BusySlotsKeepLastReadyFrameWithoutOverwritingOrWaiting()
    {
        using var device = new Direct3D11Device(); using var session = new Direct3D11Session(new Render3DViewportOptions(outputSlots: 2));
        session.Attach(device); session.Resize(new(new Size(32, 32), 32, 32, 1, 1));
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        var first = session.Render(frame)!; Assert.IsTrue(first.TryAcquireRead(out var readFirst));
        using (readFirst)
        {
            session.Content = new Cube3DContent(Matrix4x4.CreateRotationY(.3f)); var second = session.Render(frame)!;
            Assert.AreNotSame(first, second); Assert.IsTrue(second.TryAcquireRead(out var readSecond));
            using (readSecond)
            {
                session.Content = new Cube3DContent(Matrix4x4.CreateRotationY(.6f));
                Assert.AreSame(second, session.Render(frame)); Assert.AreEqual(2L, session.Diagnostics.SubmittedFrames);
                Assert.AreEqual(1L, session.Diagnostics.SkippedBusyFrames);
            }
        }
        Assert.AreSame(first, session.Render(frame)); Assert.AreEqual(3L, session.Diagnostics.SubmittedFrames);
    }
    [TestMethod]
    public void ResidentMeshCacheKeepsCameraAndPoseUploadsStableAndReleasesOnDetach()
    {
        using var device = new Direct3D11Device(); using var session = new Direct3D11Session();
        session.Attach(device); session.Resize(new(new Size(64,64),64,64,1,1));
        var mesh = Mesh3DContent.CreateCube(texture:new GpuTextureData(1,1,new byte[]{255,0,0,255}));
        session.Content = mesh;
        var frame = new RenderFrame(1,TimeSpan.Zero,TimeSpan.Zero);
        GpuPixelProbe.Read(device,session.Render(frame)!);
        var diagnostics = session.Diagnostics.MeshUploads!;
        Assert.AreEqual(1L,diagnostics.GeometryUploads); Assert.AreEqual(1L,diagnostics.TextureUploads);
        var initialBytes = diagnostics.UploadedBytes;
        for(var i=0;i<8;i++)
        {
            session.Camera = new(new(2+i*.05f,2,3),Vector3.Zero,Vector3.UnitY);
            session.Content = mesh.WithWorld(Matrix4x4.CreateRotationY(i*.1f));
            GpuPixelProbe.Read(device,session.Render(frame)!);
        }
        Assert.AreEqual(1L,diagnostics.GeometryUploads); Assert.AreEqual(1L,diagnostics.TextureUploads);
        Assert.AreEqual(initialBytes,diagnostics.UploadedBytes);
        var green = mesh.WithTexture(new GpuTextureData(1,1,new byte[]{0,255,0,255}));
        session.Content = green;
        var pixels = GpuPixelProbe.Read(device,session.Render(frame)!);
        Assert.IsTrue(pixels.Where((_,i)=>i%4==1).Any(x=>x>0));
        Assert.AreEqual(1L,diagnostics.GeometryUploads); Assert.AreEqual(2L,diagnostics.TextureUploads);
        var vertices = mesh.Batch.Vertices.ToArray();for(var i=0;i<vertices.Length;i+=12)vertices[i]+=100;
        session.Content = green.WithGeometry(vertices,mesh.Batch.Indices.Span);
        pixels = GpuPixelProbe.Read(device,session.Render(frame)!);
        Assert.IsTrue(pixels.All(x=>x==0));
        Assert.AreEqual(2L,diagnostics.GeometryUploads); Assert.AreEqual(2L,diagnostics.TextureUploads);
        session.Resize(new(new Size(80,80),80,80,1,1));
        GpuPixelProbe.Read(device,session.Render(frame)!);
        Assert.AreEqual(2L,diagnostics.GeometryUploads, "Target resize must preserve immutable resources.");
        session.Detach(); Assert.AreEqual(0L,diagnostics.ResidentBytes); Assert.AreEqual(0,diagnostics.ResidentResources);
        Assert.AreEqual(0L,device.AllocatedSurfaceBytes);
    }

    [TestMethod]
    public void TransparentModelsSortAndBlendPremultipliedPixelsWithoutWritingDepth()
    {
        using var device=new Direct3D11Device();using var pipeline=new Direct3D11Cube(device);
        using var lease=device.CreateGpuSurface(64,64);
        float[] v=[-.9f,-.9f,.5f,0,0,1,1,1,1,1,0,0, .9f,-.9f,.5f,0,0,1,1,1,1,1,1,0, 0,.9f,.5f,0,0,1,1,1,1,1,.5f,1];
        var near=new GpuTriangleBatch(v,new uint[]{0,1,2},Matrix4x4.CreateTranslation(0,0,-.25f),new(1,0,0,.5f),alphaMode:GpuMeshAlphaMode.Blend);
        var far=new GpuTriangleBatch(v,new uint[]{0,1,2},Matrix4x4.CreateTranslation(0,0,.25f),new(0,0,1,.5f),alphaMode:GpuMeshAlphaMode.Blend);
        Assert.IsTrue(lease.TryBeginWrite(out var writing));
        using(writing){using var target=pipeline.CreateTarget(writing!);pipeline.Draw(target,Matrix4x4.Identity,64,64,true,new[]{near,far});writing!.Publish();}
        var pixels=GpuPixelProbe.Read(device,lease);var center=(32*64+32)*4;
        Assert.AreEqual(128,(int)pixels[center+2],1);Assert.AreEqual(64,(int)pixels[center],1);
        Assert.AreEqual(191,(int)pixels[center+3],1);Assert.AreEqual(0,pixels[center+1]);
    }

}
