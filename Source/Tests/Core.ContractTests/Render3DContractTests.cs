using System.Numerics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed partial class Render3DContractTests
{
    [TestMethod]
    public void NativeRequestRejectsUnimplementedPropertiesAndOversizedPixels()
    {
        // CenterPoint is the fixed projection center of an independent layer: a value is valid, a moving center is not.
        IndependentDoubleAnimation.ValidateValue(CompositionVisual.CenterPointXProperty,0);
        Assert.ThrowsExactly<ArgumentException>(()=>new IndependentDoubleAnimation(CompositionVisual.CenterPointXProperty,0,1,TimeSpan.FromSeconds(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>IndependentDoubleAnimation.ValidateBounds(new Rect(0,0,double.PositiveInfinity,10),new RenderSurfaceInfo(new Size(10,10),10,10,1,1)));
        var pixels=IndependentDoubleAnimation.ValidateBounds(new Rect(0,0,3.1,4.1),new RenderSurfaceInfo(new Size(10,10),20,30,2,3,1));
        Assert.AreEqual(7,pixels.PixelWidth);Assert.AreEqual(13,pixels.PixelHeight);
    }
}
