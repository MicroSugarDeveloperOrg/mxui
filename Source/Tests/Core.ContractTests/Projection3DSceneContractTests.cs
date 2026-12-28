using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D transforms, phase 1b: scene drawing, hit testing, pointer coordinates and visual bounds.</summary>
[TestClass]
public partial class Projection3DSceneContractTests
{
    [TestMethod]
    public void HitTestingAndPointerCoordinatesFollowTheProjection()
    {
        TestSnapshots.Capture(200, 200, drawing =>
        {
            using var fixture = new Fixture(new Rotate3DTransform(0, 50, 0, 50, 50, 0, 300), drawing);
            var h = fixture.Projection;
            Assert.IsTrue(h.TryTransformPoint(new Point(80, 30), out var projected));
            var scenePoint = new Point(projected.X + 50, projected.Y + 50);
            Assert.AreSame(fixture.Card, fixture.Scene.HitTest(scenePoint));
            // A point inside the flat card but off the projected plane misses.
            Point? miss = null;
            for (var x = 52; x < 148 && miss is null; x += 2)
                if (fixture.Local(x, 100) is not { } local || local.X < -2 || local.X > 102) miss = new Point(x, 100);
            Assert.IsNotNull(miss, "Rotating about Y narrows the card.");
            Assert.AreNotSame(fixture.Card, fixture.Scene.HitTest(miss.Value));

            Point? pressed = null;
            fixture.Card.PointerPressed += (_, e) => pressed = new Point(e.X!.Value, e.Y!.Value);
            fixture.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { PointerId = 1, Button = MouseButton.Left, X = scenePoint.X, Y = scenePoint.Y });
            Assert.IsNotNull(pressed);
            Assert.AreEqual(80, pressed.Value.X, 1e-6, "Pointer coordinates are local to the unprojected card.");
            Assert.AreEqual(30, pressed.Value.Y, 1e-6);

            Assert.IsTrue(DrawingVisualGeometry.ToLocal(fixture.Scene, fixture.Card, scenePoint) is { } back && Math.Abs(back.X - 80) < 1e-6 && Math.Abs(back.Y - 30) < 1e-6);
            Assert.IsTrue(h.TryTransformBounds(new Rect(0, 0, 100, 100), out var quad));
            var bounds = DrawingVisualGeometry.GetBounds(fixture.Scene, fixture.Card)!.Value;
            Assert.AreEqual(quad.X + 50, bounds.X, 1e-6); Assert.AreEqual(quad.Width, bounds.Width, 1e-6);
            Assert.AreEqual(quad.Y + 50, bounds.Y, 1e-6); Assert.AreEqual(quad.Height, bounds.Height, 1e-6);
        });
    }

    [TestMethod]
    public void EdgeOnDrawsNothingAndZRotationStaysAffine()
    {
        var pixels = TestSnapshots.Capture(200, 200, drawing =>
        {
            using var edgeOn = new Fixture(new Rotate3DTransform(0, 90, 0, 50, 50, 0, 0), drawing);
            Assert.AreNotSame(edgeOn.Card, edgeOn.Scene.HitTest(new Point(100, 100)));
        }).CopyRgba32Pixels();
        for (var y = 0; y < 200; y += 3) for (var x = 0; x < 200; x += 3) Assert.IsTrue(Empty(pixels, x, y), $"({x},{y})");
        TestSnapshots.Capture(200, 200, drawing =>
        {
            using var flat = new Fixture(new Rotate3DTransform(0, 0, 90, 50, 50, 0, 300), drawing);
            Assert.IsFalse(DrawingPresentation.HasProjection(flat.Card));
            Assert.AreSame(flat.Card, flat.Scene.HitTest(new Point(100, 100)));
        });
    }

    [TestMethod]
    public void AnimatingTheAngleRedrawsAndSwitchingToFlatRestoresTheCard()
    {
        var rotate = new Rotate3DTransform(0, 50, 0, 50, 50, 0, 300);
        var pixels = TestSnapshots.Capture(200, 200, drawing =>
        {
            using var fixture = new Fixture(rotate, drawing);
            rotate.AngleY = 0; rotate.AngleX = 0;
            Assert.IsFalse(DrawingPresentation.HasProjection(fixture.Card), "Back to an identity rotation: the affine path again.");
            fixture.Render();
        }).CopyRgba32Pixels();
        Assert.IsTrue(Red(pixels, 55, 100) && Red(pixels, 145, 100) && Empty(pixels, 45, 100), "The flat card is drawn and old projected pixels are repaired.");
    }
}
