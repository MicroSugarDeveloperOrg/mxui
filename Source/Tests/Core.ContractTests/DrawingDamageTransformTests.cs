using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDamageTransformTests
{
    private sealed class InkPanel : DrawingPanel, IDrawingInkBounds
    {
        internal int Reads;
        Rect? IDrawingInkBounds.LocalInkBounds { get { Reads++; return null; } }
    }
    [TestMethod]
    public void ClippedDamageNeedsNoOwnInkHintButUnclippedUnknownInkStillFallsBack()
    {
        using var scene = new DrawingScene(null); using var child = new InkPanel();
        scene.Children.Add(child); scene.Arrange(new(0, 0, 300, 200)); child.Arrange(new(20, 30, 80, 40));
        var tracker = new DrawingDamageTracker(); child.Reads = 0;
        tracker.Capture(scene, tracker.Version); tracker.Record(scene, child);
        Assert.AreEqual(0, child.Reads); Assert.AreEqual(new Rect(20, 30, 80, 40), tracker.Pending);
        child.ClipToBounds = false; tracker.Capture(scene, tracker.Version);
        Assert.IsTrue(child.Reads > 0); Assert.IsNull(tracker.Pending);
    }
    [TestMethod]
    [DataRow(0d, 1d)] [DataRow(.4, 1d)] [DataRow(.4, -1d)]
    public void LiveDamageKeepsOldAndNewInkWithNestedRotationReflectionAndSkew(double angle, double sign)
    {
        using var scene = new DrawingScene(null); using var parent = new DrawingPanel(); using var child = new DrawingPanel();
        scene.Children.Add(parent); parent.Children.Add(child); scene.Arrange(new(0, 0, 1000, 1000));
        parent.Arrange(new(10, 20, 160, 100)); child.Arrange(new(20, 10, 30, 20));
        scene.RenderTransform = DrawingTransform.Translation(15, 5);
        parent.RenderTransform = DrawingTransform.Translation(250, 200).Concat(DrawingTransform.Rotation(angle))
            .Concat(DrawingTransform.Scaling(sign, 2));
        child.RenderTransform = DrawingTransform.Skew(.1, -.1);
        Rect Bounds()
        {
            var world = scene.RenderTransform.Concat(DrawingTransform.Translation(parent.LayoutRect.X, parent.LayoutRect.Y))
                .Concat(parent.RenderTransform).Concat(DrawingTransform.Translation(child.LayoutRect.X, child.LayoutRect.Y))
                .Concat(child.RenderTransform);
            var points = new[] { world.TransformPoint(new(0, 0)), world.TransformPoint(new(30, 0)),
                world.TransformPoint(new(0, 20)), world.TransformPoint(new(30, 20)) };
            var left = points.Min(p => p.X); var top = points.Min(p => p.Y);
            return new(left, top, points.Max(p => p.X) - left, points.Max(p => p.Y) - top);
        }
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version); var previous = Bounds();
        child.Arrange(new(35, 15, 30, 20)); var current = Bounds(); tracker.Record(scene, child);
        var expected = new Rect(Math.Min(previous.Left, current.Left), Math.Min(previous.Top, current.Top),
            Math.Max(previous.Right, current.Right) - Math.Min(previous.Left, current.Left),
            Math.Max(previous.Bottom, current.Bottom) - Math.Min(previous.Top, current.Top));
        Assert.IsNotNull(tracker.Pending); var actual = tracker.Pending.Value;
        Assert.AreEqual(expected.X, actual.X, 1e-9); Assert.AreEqual(expected.Y, actual.Y, 1e-9);
        Assert.AreEqual(expected.Width, actual.Width, 1e-9); Assert.AreEqual(expected.Height, actual.Height, 1e-9);
    }
}
