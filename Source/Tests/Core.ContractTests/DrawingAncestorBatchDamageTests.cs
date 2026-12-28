using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingAncestorBatchDamageTests
{
    private sealed class InkPanel : DrawingPanel, IDrawingContainer
    {
        internal int Reads;
        internal InkPanel()
        {
            ClipToBounds = false;
            LocalInkBounds = new Rect(0, 0, 100, 50);
        }
        IDrawingElementCollection IDrawingContainer.Children { get { Reads++; return Children; } }
    }

    [TestMethod]
    public void SubtreeBatchCapturesRepeatedAncestorInvalidationsAfterTheySettle()
    {
        using var scene = new DrawingScene();
        using var parent = new InkPanel();
        using var child = new DrawingPanel();
        using var outside = new DrawingPanel();
        scene.Children.Add(parent); parent.Children.Add(child); scene.Children.Add(outside);
        scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(20, 30, 100, 50));
        child.Arrange(new Rect(0, 0, 20, 20)); outside.Arrange(new Rect(350, 10, 10, 10));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        using (tracker.BeginUpdate(scene, child))
        {
            parent.Reads = 0;
            for (var index = 0; index < 20; index++) tracker.Record(scene, parent);
            Assert.AreEqual(0, parent.Reads, "A synchronous subtree update must not rescan its ancestor for every propagated invalidation.");
            outside.Arrange(new Rect(370, 10, 10, 10)); tracker.Record(scene, outside);
            Assert.AreEqual(new Rect(350, 10, 30, 10), tracker.Pending, "An unrelated branch still records its damage immediately.");
            parent.Reads = 0;
            parent.RenderTransform = DrawingTransform.Translation(180, 0);
            tracker.Record(scene, parent);
        }
        Assert.IsTrue(parent.Reads > 0 && parent.Reads < 5, "Final capture must read live ancestor geometry without replaying all twenty mutations.");
        Assert.AreEqual(new Rect(20, 10, 360, 70), tracker.Pending, "Preserve the presented old ancestor, its final position and the independent change.");
    }

    [TestMethod]
    public void ReparentedSubtreeBatchPreservesBothFormerAndCurrentAncestors()
    {
        using var scene = new DrawingScene(); using var left = new InkPanel(); using var right = new InkPanel();
        using var child = new DrawingPanel();
        scene.Children.Add(left); scene.Children.Add(right); left.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 400, 200)); left.Arrange(new Rect(0, 0, 100, 50));
        right.Arrange(new Rect(250, 0, 100, 50)); child.Arrange(new Rect(0, 0, 20, 20));
        var tracker = new DrawingDamageTracker { TracksRegions = true }; tracker.Capture(scene, tracker.Version);
        using (tracker.BeginUpdate(scene, child))
        {
            tracker.Record(scene, left);
            left.Children.Remove(child); right.Children.Add(child);
            tracker.Record(scene, right);
        }
        Assert.IsNotNull(tracker.Pending);
        Assert.AreEqual(new Rect(0, 0, 350, 50), tracker.Pending);
        Assert.IsNotNull(tracker.PendingRegions);
        Assert.IsTrue(RenderDamageRegion.Covers(tracker.PendingRegions, new Rect(0, 0, 100, 50)));
        Assert.IsTrue(RenderDamageRegion.Covers(tracker.PendingRegions, new Rect(250, 0, 100, 50)));
    }

    [TestMethod]
    public void AncestorEffectEpochStillAdvancesBeforeTheBatchCompletes()
    {
        using var scene = new DrawingScene(); using var parent = new InkPanel(); using var child = new DrawingPanel();
        scene.Children.Add(parent); parent.Children.Add(child);
        scene.Arrange(new Rect(0, 0, 400, 200)); parent.Arrange(new Rect(20, 30, 100, 50)); child.Arrange(new Rect(0, 0, 20, 20));
        parent.Effects = new DrawingEffectChain(new DrawingBlurEffect(2));
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version);
        var epoch = ((IDrawingRenderRevision)parent).EffectEpoch;
        using (tracker.BeginUpdate(scene, child))
        {
            tracker.Record(scene, child);
            Assert.AreNotEqual(epoch, ((IDrawingRenderRevision)parent).EffectEpoch, "Effect output cannot remain current while only its bounds capture is batched.");
        }
        Assert.IsNotNull(tracker.Pending);
        Assert.IsTrue(tracker.Pending.Value.Left < 20 && tracker.Pending.Value.Right > 120, "Expanded effect ink remains part of final damage.");
    }
}
