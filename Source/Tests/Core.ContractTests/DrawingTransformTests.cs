using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTransformTests
{
    [TestMethod]
    public void ConcatenationUsesCurrentTimesNew()
    {
        var translate = DrawingTransform.Translation(10, 20);
        var scale = DrawingTransform.Scaling(2, 3);
        Assert.AreEqual(new Point(12, 26), translate.Concat(scale).TransformPoint(new Point(1, 2)));
        Assert.AreEqual(new Point(22, 66), scale.Concat(translate).TransformPoint(new Point(1, 2)));
    }
    [TestMethod]
    public void RotationUsesRadiansAndYDownOrientation()
    {
        var p = DrawingTransform.Rotation(Math.PI / 2).TransformPoint(new Point(2, 0));
        Assert.AreEqual(0, p.X, 1e-12);
        Assert.AreEqual(2, p.Y, 1e-12);
    }
    [TestMethod]
    public void InverseRestoresPointsAcrossTranslationRotationAndScale()
    {
        var transform = DrawingTransform.Translation(10, 20)
            .Concat(DrawingTransform.Rotation(Math.PI / 3))
            .Concat(DrawingTransform.Scaling(2, 3));
        var original = new Point(4, -7);
        var restored = transform.Inverse().TransformPoint(transform.TransformPoint(original));
        Assert.AreEqual(original.X, restored.X, 1e-12);
        Assert.AreEqual(original.Y, restored.Y, 1e-12);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => default(DrawingTransform).Inverse());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Scaling(1e-320, 1).Inverse());
    }
    [TestMethod]
    public void InvalidAndOverflowedTransformsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Scaling(0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Rotation(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Identity.Concat(default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Translation(double.MaxValue, 0).Concat(DrawingTransform.Translation(double.MaxValue, 0)));
        Assert.AreEqual(new Point(-2, 3), DrawingTransform.Scaling(-1, 1).TransformPoint(new Point(2, 3)));
    }
    [TestMethod]
    public void TranslationConcatenationPreservesPointCompositionForGeneralLeftTransforms()
    {
        var transforms = new[] { DrawingTransform.Identity, DrawingTransform.Translation(3, -7),
            DrawingTransform.Scaling(-2, 3), DrawingTransform.Rotation(.73), DrawingTransform.Skew(.2, -.3),
            new DrawingTransform(2, 3, 5, 7, 11, 13) };
        foreach (var left in transforms)
        foreach (var offset in new[] { new Point(0, 0), new Point(-17, 23), new Point(.125, -.0625) })
        {
            var right = DrawingTransform.Translation(offset.X, offset.Y); var combined = left.Concat(right);
            foreach (var point in new[] { new Point(0, 0), new Point(7, -4), new Point(-.5, .25) })
            {
                var expected = left.TransformPoint(right.TransformPoint(point)); var actual = combined.TransformPoint(point);
                Assert.AreEqual(expected.X, actual.X, 1e-10); Assert.AreEqual(expected.Y, actual.Y, 1e-10);
            }
        }
    }
    [TestMethod]
    public void ValidationStillRejectsCorruptInteropValuesOnEitherConcatSide()
    {
        foreach (var values in new[] {
            new[] { 1d, 0, 0, 1, double.NaN, 0 }, new[] { 1d, 0, 0, 1, 0, double.PositiveInfinity },
            new[] { double.NaN, 0, 0, 1, 0, 0 }, new[] { 1d, 1, 1, 1, 0, 0 },
            new[] { double.MaxValue, 0, 0, double.MaxValue, 0, 0 }, new double[6] })
        {
            var invalid = System.Runtime.InteropServices.MemoryMarshal.Read<DrawingTransform>(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(invalid.Validate);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => invalid.Concat(DrawingTransform.Translation(1, 2)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Identity.Concat(invalid));
        }
        DrawingTransform.Translation(double.MaxValue, double.Epsilon).Validate();
        DrawingTransform.Translation(-double.MaxValue, -double.Epsilon).Validate();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransform.Translation(0, double.MaxValue)
            .Concat(DrawingTransform.Translation(0, double.MaxValue)));
    }
}
