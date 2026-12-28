using System.Numerics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;
namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed partial class Render3DContractTests
{
    [TestMethod]
    public void CameraCenterRayPicksCubeAndInvalidCamerasFailEarly()
    {
        var camera=new Camera3D(new Vector3(0,0,3),Vector3.Zero,Vector3.UnitY);
        var cube=new Cube3DContent();
        Assert.IsTrue(cube.TryPick(camera.GetRay(new Point(100,100),new Size(200,200)),out var point));
        Assert.IsTrue(Math.Abs(point.Z-.5f)<.001f);Assert.IsTrue(Math.Abs(point.X)<.001f);
        Assert.IsFalse(cube.TryPick(camera.GetRay(new Point(0,0),new Size(200,200)),out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Camera3D(Vector3.Zero,Vector3.Zero,Vector3.UnitY));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Camera3D(new(0,0,1),Vector3.Zero,Vector3.UnitZ));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>camera.GetRay(new Point(0,0),new Size(double.PositiveInfinity,200)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Cube3DContent(Matrix4x4.CreateScale(0)));
    }
    [TestMethod]
    public void PoolBudgetIncludesDepthAndRetainsAspectAndGeneration()
    {
        var fitted=new Render3DViewportOptions(512).Fit(new RenderSurfaceInfo(new Size(1000,500),2000,1000,2,8));
        Assert.AreEqual(512,fitted.PixelWidth);Assert.AreEqual(256,fitted.PixelHeight);Assert.AreEqual(8L,fitted.Generation);
        Assert.AreEqual(.512,fitted.ScaleX,.0001);
        var square = new RenderSurfaceInfo(new Size(200,200),200,200,1,1);
        Assert.AreEqual(8, new Render3DViewportOptions(maximumBytes:1024).Fit(square).PixelWidth);
        Assert.AreEqual(0, new Render3DViewportOptions(maximumBytes:15).Fit(square).PixelWidth);
        Assert.AreEqual(2048, new Render3DViewportOptions().Fit(new(new Size(3000,100),3000,100,1,1)).PixelWidth);
        Assert.AreEqual(0,new Render3DViewportOptions().Fit(new RenderSurfaceInfo(Size.Zero,0,0,1,1)).PixelWidth);
        Assert.AreEqual(1, new Render3DViewportOptions(outputSlots:1, maximumBytes:8).Fit(square).PixelWidth);
        foreach (int count in new[] { -1, 4 })
            Assert.AreEqual("outputSlots", Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Render3DViewportOptions(outputSlots:count)).ParamName);
        foreach (int edge in new[] { -1, 16385 })
            Assert.AreEqual("maximumPixelDimension", Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Render3DViewportOptions(edge)).ParamName);
        Assert.AreEqual("maximumBytes", Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>new Render3DViewportOptions(maximumBytes:0)).ParamName);
    }
}
