using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingGeometryClipContractTests
{
    [TestMethod]
    public void EmptyRoundedClipIsNotHittableAndCanRecoverAfterLayout()
    {
        using var element = new DrawingPanel { CornerRadius = new CornerRadius(4), ClipToBounds = true };
        Assert.IsFalse(element.ContainsClipPoint(Point.Zero));
        element.Arrange(new Rect(0, 0, 0, 32));
        Assert.IsFalse(element.ContainsClipPoint(Point.Zero));
        element.Arrange(new Rect(0, 0, 32, 0));
        Assert.IsFalse(element.ContainsClipPoint(Point.Zero));
        element.Arrange(new Rect(0, 0, 32, 32));
        Assert.IsTrue(element.ContainsClipPoint(new Point(16, 16)));
        element.Arrange(new Rect(0, 0, 0, 0));
        Assert.IsFalse(element.ContainsClipPoint(Point.Zero));
    }

    private static DrawingGeometry Ring() => DrawingGeometry.Parse("F0 M0 0H100V100H0Z M30 30H70V70H30Z");
    [TestMethod]
    public void ClipAppliesToEntireSubtreeAndHoleFallsThrough()
    {
        using var scene = new DrawingScene(null); using var under = new DrawingRectangle { Fill = Brushes.Blue };
        using var panel = new DrawingPanel { Clip = Ring(), ClipToBounds = false };
        using var child = new DrawingRectangle { Fill = Brushes.Red };
        scene.Children.Add(under); scene.Children.Add(panel); panel.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 200, 200)); under.Arrange(new Rect(0, 0, 200, 200));
        panel.Arrange(new Rect(20, 20, 120, 120)); child.Arrange(new Rect(0, 0, 120, 120));
        Assert.AreSame(child, scene.HitTest(new Point(30, 30))); Assert.AreSame(under, scene.HitTest(new Point(70, 70)));
        Assert.AreSame(under, scene.HitTest(new Point(130, 30)));
        panel.Clip = null; Assert.AreSame(child, scene.HitTest(new Point(70, 70)));
        panel.Clip = DrawingGeometry.Parse(""); Assert.AreSame(under, scene.HitTest(new Point(30, 30)));
    }
    [TestMethod]
    public void ClipUsesLocalCoordinatesThroughRootAndNestedTransforms()
    {
        using var scene = new DrawingScene(null) { RenderTransform = DrawingTransform.Translation(10, 5) };
        using var panel = new DrawingPanel { Clip = DrawingGeometry.Ellipse(new Rect(0, 0, 100, 100)),
            RenderTransform = DrawingTransform.Scaling(2, 1) };
        using var child = new DrawingRectangle { Fill = Brushes.Red };
        scene.Children.Add(panel); panel.Children.Add(child); scene.Arrange(new Rect(0, 0, 300, 200));
        panel.Arrange(new Rect(20, 20, 100, 100)); child.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreSame(child, scene.HitTest(new Point(130, 75))); Assert.IsNull(scene.HitTest(new Point(32, 26)));
        Assert.IsTrue(DrawingSemanticTree.ContainsPoint(scene, child, new Point(130, 75)));
        Assert.IsFalse(DrawingSemanticTree.ContainsPoint(scene, child, new Point(32, 26)));
    }
    [TestMethod]
    public void RectangularAndGeometryAncestorClipsIntersect()
    {
        using var scene = new DrawingScene(null); using var parent = new DrawingPanel();
        using var child = new DrawingRectangle { Fill = Brushes.Red, ClipToBounds = false,
            Clip = DrawingGeometry.Rectangle(new Rect(40, 0, 60, 100)) };
        scene.Children.Add(parent); parent.Children.Add(child); scene.Arrange(new Rect(0, 0, 200, 200));
        parent.Arrange(new Rect(0, 0, 60, 100)); child.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreSame(child, scene.HitTest(new Point(50, 50))); Assert.IsNull(scene.HitTest(new Point(70, 50)));
        Assert.IsNull(scene.HitTest(new Point(20, 50))); Assert.AreEqual(new Rect(40, 0, 20, 100), DrawingSemanticTree.GetBounds(scene, child));
    }
    [TestMethod]
    public void DamageReplacementUnionsOldAndNewClippedSubtrees()
    {
        using var scene = new DrawingScene(null); using var panel = new DrawingPanel { ClipToBounds = false,
            Clip = DrawingGeometry.Rectangle(new Rect(20, 20, 40, 40)) };
        using var child = new DrawingRectangle { Fill = Brushes.Blue };
        scene.Children.Add(panel); panel.Children.Add(child); scene.Arrange(new Rect(0, 0, 200, 200));
        panel.Arrange(new Rect(0, 0, 150, 100)); child.Arrange(new Rect(0, 0, 150, 100));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        panel.Clip = DrawingGeometry.Rectangle(new Rect(80, 20, 40, 40)); tracker.Record(scene, panel);
        Assert.AreEqual(new Rect(20, 20, 100, 40), tracker.Pending);
        tracker.Capture(scene, tracker.Version); child.Fill = Brushes.Red; tracker.Record(scene, child);
        Assert.AreEqual(new Rect(80, 20, 40, 40), tracker.Pending);
        panel.Clip = DrawingGeometry.Parse(""); tracker.Record(scene, panel);
        Assert.AreEqual(new Rect(80, 20, 40, 40), tracker.Pending, "Removing visible output must erase its previous pixels.");
    }
    [TestMethod]
    public void EffectOutputBoundsStayInsideGeometryClip()
    {
        using var panel = new DrawingPanel { ClipToBounds = false, Clip = DrawingGeometry.Rectangle(new Rect(20, 20, 40, 40)),
            Effects = new DrawingEffectChain(new DrawingDropShadowEffect(4, 20, 0, Colors.Black)) };
        panel.Arrange(new Rect(0, 0, 100, 100));
        Assert.IsTrue(DrawingEffectBounds.TryCalculate(panel, out var bounds)); Assert.AreEqual(new Rect(20, 20, 40, 40), bounds);
    }
    [TestMethod]
    public void SemanticBoundsAndExactPointsFollowClipAndRejectRetiredIds()
    {
        using var scene = new DrawingScene(null); using var panel = new DrawingPanel { Clip = Ring() };
        using var button = new DrawingButton { AutomationName = "Clipped" };
        scene.Children.Add(panel); panel.Children.Add(button); scene.Arrange(new Rect(0, 0, 200, 200));
        panel.Arrange(new Rect(20, 20, 120, 120)); button.Arrange(new Rect(0, 0, 120, 120));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var node = bridge.Snapshot().Single(); Assert.AreEqual(new Rect(20, 20, 100, 100), node.Bounds);
        Assert.AreEqual(node.Bounds, DrawingSemanticTree.GetBounds(scene, button));
        Assert.IsTrue(bridge.ContainsPoint(node.Id, new Point(30, 30))); Assert.IsFalse(bridge.ContainsPoint(node.Id, new Point(70, 70)));
        panel.Clip = DrawingGeometry.Parse(""); Assert.AreEqual(0, bridge.Snapshot().Count); Assert.IsFalse(bridge.Invoke(node.Id));
        panel.Clip = null; Assert.AreEqual(node.Id, bridge.Snapshot().Single().Id);
        Assert.IsTrue(bridge.ContainsPoint(node.Id, new Point(70, 70)));
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void ClipSnapshotIsReusableAndReleasedWithoutChangingSharedResource()
    {
        var ring = Ring(); using var first = new DrawingPanel { Clip = ring }; using var second = new DrawingPanel { Clip = ring };
        first.Arrange(new(0, 0, 100, 100)); second.Arrange(new(0, 0, 100, 100));
        first.ContainsClipPoint(new Point(10, 10));
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100; index++) Assert.IsTrue(first.ContainsClipPoint(new Point(10, 10)));
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        first.ReleaseDrawingResources(); Assert.IsTrue(first.ContainsClipPoint(new Point(10, 10)));
        first.Clip = null; Assert.IsFalse(second.ContainsClipPoint(new Point(50, 50)));
        Assert.IsTrue(first.ContainsClipPoint(new Point(50, 50)));
        Assert.IsFalse(first.ContainsClipPoint(new Point(double.NaN, 0)));
    }
    [TestMethod]
    public void SharedGeneratedCssClipSupportsLocalNullAndWithdrawal()
    {
        var page = new RenderSampleShapes();
        try
        {
            page.Arrange(new Rect(0, 0, 700, 1150));
            Assert.AreEqual(280d, page.ClipDemo.LayoutRect.Width);
            Assert.IsTrue(page.ClipButton.LayoutRect.Height > 0, "The shared clip example must arrange its children.");
            Assert.IsNotNull(page.ClipDemo.Clip); Assert.IsFalse(page.ClipDemo.ContainsClipPoint(new Point(140, 60)));
            page.ClipDemo.Clip = null; Assert.IsTrue(page.ClipDemo.ContainsClipPoint(new Point(140, 60)));
            page.ClipDemo.ClearValue(DrawingElement.ClipProperty); Assert.IsFalse(page.ClipDemo.ContainsClipPoint(new Point(140, 60)));
        }
        finally { page.Dispose(); }
    }
    [TestMethod]
    public void SharedBorderXamlUsesInheritedClipSwitchAndKeepsOverflowOptional()
    {
        var page = new RenderSampleShapes();
        try
        {
            page.Arrange(new Rect(0, 0, 700, 1800));
            Assert.IsTrue(page.BorderClipDemo.ClipToBounds);
            Assert.AreEqual(new CornerRadius(24), page.BorderClipDemo.CornerRadius);
            Assert.IsFalse(page.BorderClipDemo.ContainsClipPoint(new Point(1, 1)));
            Assert.IsTrue(page.BorderOverflowButton.LayoutRect.Width > page.BorderClipDemo.LayoutRect.Width);
            page.ToggleBorderClip.OnClick();
            Assert.IsFalse(page.BorderClipDemo.ClipToBounds);
            Assert.IsTrue(page.BorderClipDemo.ContainsClipPoint(new Point(1, 1)));
            page.ToggleBorderClip.OnClick();
            Assert.IsTrue(page.BorderClipDemo.ClipToBounds);
            page.ToggleBorderCorners.OnClick();
            Assert.AreEqual(CornerRadius.Zero, page.BorderClipDemo.CornerRadius);
            Assert.IsTrue(page.BorderClipDemo.ContainsClipPoint(new Point(1, 1)));
        }
        finally { page.Dispose(); }
    }
    [TestMethod]
    public void InterfaceAssignmentFreezesForeignGeometryCommands()
    {
        using var panel = new DrawingPanel();
        panel.Arrange(new(0, 0, 20, 20));
        var commands = DrawingGeometry.Rectangle(new Rect(0, 0, 20, 20)).Commands.ToArray();
        var source = new ForeignGeometry(commands);
        ((IDrawingGeometryClip)panel).Clip = source;
        commands[1] = new DrawingPathCommand(DrawingPathCommandKind.LineTo, new Point(0, 0));
        Assert.IsTrue(panel.ContainsClipPoint(new Point(18, 2)));
        Assert.AreNotSame(source, ((IDrawingGeometryClip)panel).Clip);
    }
    private sealed class ForeignGeometry(DrawingPathCommand[] commands) : IDrawingGeometry
    {
        public IReadOnlyList<DrawingPathCommand> Commands => commands;
        public DrawingFillRule FillRule => DrawingFillRule.NonZero;
        public Rect? Bounds => new Rect(0, 0, 20, 20);
    }
    [TestMethod]
    public void ClippedOutSemanticContainerStillExposesVisibleOverflowChildren()
    {
        using var scene = new DrawingScene(null) { Clip = DrawingGeometry.Rectangle(new Rect(100, 0, 100, 100)) };
        using var panel = new SemanticPanel { ClipToBounds = false };
        using var button = new DrawingButton { AutomationName = "Visible overflow" };
        scene.Children.Add(panel); panel.Children.Add(button);
        scene.Arrange(new Rect(0, 0, 200, 100)); panel.Arrange(new Rect(0, 0, 50, 50));
        button.Arrange(new Rect(120, 10, 50, 40));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var node = bridge.Snapshot().Single();
        Assert.AreEqual("Visible overflow", node.Name); Assert.AreEqual(0, node.ParentId);
        Assert.AreEqual(new Rect(120, 10, 50, 40), node.Bounds);
        Assert.IsTrue(bridge.ContainsPoint(node.Id, new Point(140, 20)));
    }
    private sealed class SemanticPanel : DrawingPanel, IDrawingSemanticElement
    {
        public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Image;
        public string? SemanticName => "Container outside clip";
        public bool IsSemanticEnabled => IsEnabled;
        public bool InvokeSemantic() => false;
    }
}
