extern alias FoundationRender;
using TextBidiLevels = FoundationRender::MicroSugar.Mxui.Rendering.TextBidiLevels;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TextBidiLevelsTests
{
    [TestMethod]
    public void NeutralsDigitsOverridesAndIsolatesResolveInTheirWholeContext()
    {
        foreach (var (text, expected) in new[] {
            ("A אב - גד Z", new sbyte[] {0,0,1,1,1,1,1,1,1,0,0}),
            ("A \u202eXY - Z\u202c B", new sbyte[] {0,0,0,1,1,1,1,1,1,1,0,0}),
            ("אב 12 - 34 גד", new sbyte[] {1,1,1,2,2,1,1,1,2,2,1,1,1}) })
        {
            var bidi = new TextBidiLevels(text, TextLayoutDirection.Auto);
            CollectionAssert.AreEqual(expected, bidi.Levels, text);
        }
        Assert.AreEqual((sbyte)0, new TextBidiLevels("\u2067אב\u2069 A", TextLayoutDirection.Auto).BaseLevel);
        Assert.AreEqual((sbyte)1, new TextBidiLevels("\u2066AB\u2069 אב", TextLayoutDirection.Auto).BaseLevel);
        var supplementary = new TextBidiLevels("A 😀 אב", TextLayoutDirection.Auto);
        Assert.AreEqual(supplementary.Levels[2], supplementary.Levels[3]);
        Assert.AreEqual((sbyte)0, new TextBidiLevels("", TextLayoutDirection.Auto).BaseLevel);
    }
    [TestMethod]
    public void BitmapFittingPreservesTransformAndLogicalGeometry()
    {
        var origin = new Point(2.3, 4.7);
        var transform = new DrawingTransform(1.5, 0, 0, 2, 0.2, -0.3);
        var fitted = DrawingGlyphBitmapPlacement.Fit(origin, transform, 1.5, 2);
        var physical = transform.TransformPoint(fitted);
        Assert.AreEqual(Math.Round(physical.X), physical.X, 0.000001);
        Assert.AreEqual(Math.Round(physical.Y), physical.Y, 0.000001);
        Assert.IsTrue(Math.Abs(fitted.X - origin.X) <= 0.5 / 1.5);
        Assert.IsTrue(Math.Abs(fitted.Y - origin.Y) <= 0.5 / 2);
        Assert.AreEqual(origin, DrawingGlyphBitmapPlacement.Fit(origin, DrawingTransform.Rotation(0.3), 1.5, 2));
        Assert.AreEqual(origin, DrawingGlyphBitmapPlacement.Fit(origin, DrawingTransform.Scaling(3, 4), 1.5, 2));
    }
    [TestMethod]
    public void GlyphRasterScalesCoverZoomMirrorRotationAndSkewWithoutChangingDpiPitch()
    {
        Assert.AreEqual((1.5, 1.25), DrawingGlyphBitmapPlacement.RasterScale(new(1.5,0,0,1.25,20,30),1.5,1.25));
        Assert.AreEqual((3d,4d), DrawingGlyphBitmapPlacement.RasterScale(DrawingTransform.Scaling(-3,4),1,1));
        Assert.AreEqual((2d,2d), DrawingGlyphBitmapPlacement.RasterScale(DrawingTransform.Rotation(.37).Concat(DrawingTransform.Scaling(2,2)),1,1));
        var a=DrawingGlyphBitmapPlacement.RasterScale(DrawingTransform.Scaling(2.01,3.03),1,1);
        Assert.AreEqual((2.125,3.125),a);
        Assert.AreEqual(a, DrawingGlyphBitmapPlacement.RasterScale(DrawingTransform.Scaling(2.02,3.04),1,1));
        var skew=new DrawingTransform(2,1,3,4,0,0);
        var scale=DrawingGlyphBitmapPlacement.RasterScale(skew,1,1);
        for(var i=0;i<360;i++)
        {
            var angle=i*Math.PI/180;var x=Math.Cos(angle)/scale.X;var y=Math.Sin(angle)/scale.Y;
            Assert.IsTrue(Math.Sqrt(Math.Pow(skew.M11*x+skew.M21*y,2)+Math.Pow(skew.M12*x+skew.M22*y,2))<=1.000001);
        }
    }
    [TestMethod]
    public void SoftWrapRetainsParagraphLevelsAndNormalizesFsiFromTheWholeIsolate()
    {
        var value="A \u202eXY \u202dabc def\u202c UV W\u202c B";
        var bidi=new TextBidiLevels(value,TextLayoutDirection.Auto);
        var start=value.IndexOf("def",StringComparison.Ordinal);
        Assert.AreEqual("\u202e\u202d",bidi.Prefix(start));
        CollectionAssert.AreEqual(bidi.Levels.Skip(start).Take(3).ToArray(),bidi.LineLevels(start,3));
        var blank=value.IndexOf(" W",StringComparison.Ordinal);
        Assert.AreEqual(bidi.BaseLevel,bidi.LineLevels(blank,1)[0]);
        var fsi=new TextBidiLevels("A \u2068  \u2066AB\u2069 אב\u2069 Z",TextLayoutDirection.Auto);
        Assert.AreEqual('\u2067',fsi.NativeText[2]);
        Assert.AreEqual((sbyte)0,fsi.BaseLevel);
        Assert.AreEqual("\u2067",fsi.Prefix(5));
    }

}
