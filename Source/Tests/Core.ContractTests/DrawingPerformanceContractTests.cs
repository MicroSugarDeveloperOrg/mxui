using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPerformanceContractTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void SceneUpdateScopesCoalesceNotificationsButKeepCallbacksAndDamageLive()
    {
        using var scene = new DrawingScene(null);
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        var changes = 0; var ownChanges = 0;
        scene.Invalidated += (_, _) => changes++;
        element.Invalidated += (_, _) => ownChanges++;
        var outer = scene.BeginUpdate();
        using (scene.BeginUpdate())
        {
            element.Background = MicroSugar.Mxui.Media.Brushes.Blue;
            element.Width = 80;
            Assert.IsTrue(ownChanges > 0);
            Assert.AreEqual(0, changes);
        }
        Assert.AreEqual(0, changes);
        outer.Dispose(); outer.Dispose();
        Assert.AreEqual(1, changes);
        using (scene.BeginUpdate()) { }
        Assert.AreEqual(1, changes);
        var last = scene.BeginUpdate();
        element.Height = 40;
        scene.Dispose(); var before = changes; last.Dispose();
        Assert.AreEqual(before, changes);
    }

    [TestMethod]
    [TestCategory("Performance")]
    public void StableLargeTreeLayoutAndDeepInvalidationHaveBoundedWork()
    {
        using var scene = new DrawingScene(null);
        var branches = new List<DrawingPanel>();
        var leaves = new List<Probe>();
        try
        {
            for (var row = 0; row < 128; row++)
            {
                var branch = new DrawingPanel();
                branches.Add(branch); scene.Children.Add(branch);
                for (var column = 0; column < 8; column++)
                {
                    var leaf = new Probe(); leaves.Add(leaf); branch.Children.Add(leaf);
                    leaf.Arrange(new Rect(column * 40, 0, 40, 20));
                }
                branch.Arrange(new Rect(0, row * 20, 320, 20));
            }
            scene.Arrange(new Rect(0, 0, 320, 2560));
            for (var pass = 0; pass < 5; pass++) scene.UpdateLayout();
            var measured = leaves.Sum(leaf => leaf.Measures);
            var arranged = leaves.Sum(leaf => leaf.Arranges);
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var pass = 0; pass < 1000; pass++) scene.UpdateLayout();
            watch.Stop();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            TestContext.WriteLine($"Stable layout: 1153 nodes, 1000 passes, {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} bytes");
            Assert.AreEqual(measured, leaves.Sum(leaf => leaf.Measures));
            Assert.AreEqual(arranged, leaves.Sum(leaf => leaf.Arranges));
            Assert.IsTrue(allocated < 256 * 1024, "Stable layout must not allocate a new tree snapshot per pass.");

            leaves[37].InvalidateMeasure(); scene.UpdateLayout();
            Assert.AreEqual(measured + 1, leaves.Sum(leaf => leaf.Measures));
            // Explicit Measure is also a layout mutation, even without InvalidateMeasure.
            leaves[51].Measure(10, 20); scene.UpdateLayout();
            Assert.AreEqual(new Size(40, 20), leaves[51].DesiredSize);
        }
        finally
        {
            scene.Children.Clear();
            foreach (var branch in branches) branch.Dispose();
            foreach (var leaf in leaves) leaf.Dispose();
        }
    }

    private sealed class Probe : DrawingElement
    {
        public int Measures, Arranges;
        public bool InvalidateInMeasure, InvalidateInArrange;
        public bool ThrowInMeasure, ThrowInArrange;
        protected override Size MeasureOverride(Size constraint)
        {
            Measures++;
            if (ThrowInMeasure) { ThrowInMeasure = false; throw new InvalidOperationException("Measure probe"); }
            if (InvalidateInMeasure) { InvalidateInMeasure = false; InvalidateMeasure(); }
            return new Size(40, 20);
        }
        protected override void ArrangeOverride(Size size)
        {
            Arranges++;
            if (ThrowInArrange) { ThrowInArrange = false; throw new InvalidOperationException("Arrange probe"); }
            if (InvalidateInArrange) { InvalidateInArrange = false; InvalidateArrange(); }
        }
    }

    [TestMethod]
    public void ValidLayoutIsReusedButRealInvalidationRecomputes()
    {
        using var element = new Probe();
        var slot = new Rect(0, 0, 120, 80);
        element.Measure(120, 80); element.Arrange(slot);
        element.Measure(120, 80); element.Arrange(slot);
        element.InvalidateVisual(); element.UpdateLayout();
        Assert.AreEqual(1, element.Measures); Assert.AreEqual(1, element.Arranges);
        element.InvalidateArrange(); element.Arrange(slot);
        Assert.AreEqual(1, element.Measures); Assert.AreEqual(2, element.Arranges);
        element.InvalidateMeasure(); element.Arrange(slot);
        Assert.AreEqual(2, element.Measures); Assert.AreEqual(3, element.Arranges);
        element.Measure(110, 80);
        Assert.AreEqual(3, element.Measures);
    }

    [TestMethod]
    public void CallbackInvalidationIsNotErasedByLayoutCache()
    {
        using var element = new Probe { InvalidateInMeasure = true };
        element.Measure(120, 80); element.Measure(120, 80);
        Assert.AreEqual(2, element.Measures);
        element.InvalidateInArrange = true;
        var slot = new Rect(0, 0, 120, 80);
        element.Arrange(slot); element.Arrange(slot); element.Arrange(slot);
        Assert.AreEqual(2, element.Arranges);
    }

    [TestMethod]
    public void ChangedConstraintAndFailedPassNeverReuseStaleArrangement()
    {
        using var element = new Probe();
        var slot = new Rect(0, 0, 120, 80);
        element.Arrange(slot);
        element.Measure(110, 80); element.Arrange(slot);
        Assert.AreEqual(2, element.Arranges);
        element.ThrowInMeasure = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => element.Measure(100, 80));
        var measures = element.Measures;
        element.Measure(100, 80);
        Assert.AreEqual(measures + 1, element.Measures);
        element.ThrowInArrange = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => element.Arrange(slot));
        var arranges = element.Arranges;
        element.Arrange(slot);
        Assert.AreEqual(arranges + 1, element.Arranges);
    }

    [TestMethod]
    public void GridReusesTracksAndInvalidatesWhenDefinitionsChange()
    {
        using var grid = new DrawingGrid(); using var child = new Probe();
        grid.Children.Add(child);
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)));
        grid.Measure(120, 80);
        var measured = child.Measures;
        grid.Arrange(new Rect(0, 0, 120, 80));
        Assert.AreEqual(measured, child.Measures);
        grid.ColumnDefinitions[0].Width = GridLength.Pixels(50);
        grid.Arrange(new Rect(0, 0, 120, 80));
        Assert.IsTrue(child.Measures > measured);
        Assert.AreEqual(50d, child.LayoutRect.Width);
    }

    [TestMethod]
    public void FiniteArrangeReusesFittingUnboundedMeasureButRemeasuresContractions()
    {
        using var element = new Probe();
        element.Measure(double.PositiveInfinity, double.PositiveInfinity);
        element.Arrange(new Rect(0, 0, 40, 20));
        Assert.AreEqual(1, element.Measures);
        element.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(1, element.Measures, "Do not alternate unbounded measure with desired-size finite arrangement.");
        element.Arrange(new Rect(5, 10, 40, 20));
        Assert.AreEqual(1, element.Arranges);
        element.Arrange(new Rect(5, 10, 30, 10));
        Assert.AreEqual(2, element.Measures, "A contraction must still apply its bounded constraint.");
        element.Measure(60, 40); element.Arrange(new Rect(5, 10, 70, 40));
        Assert.AreEqual(4, element.Measures, "Changed finite constraints retain the existing remeasure policy.");
    }

    [TestMethod]
    public void DeferredSemanticUpdatesKeepQueriesLiveAndClearRootImmediately()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { Content = "Initial" };
        scene.Children.Add(button);
        var changes = 0;
        using var bridge = new DrawingSemanticBridge(() => changes++, deferUpdates: true);
        bridge.SetRoot(scene);
        var id = bridge.Snapshot().Single().Id;
        button.AutomationName = "First"; button.AutomationName = "Latest";
        Assert.AreEqual(1, changes);
        Assert.AreEqual("Latest", bridge.Snapshot().Single().Name);
        Assert.AreEqual(id, bridge.Snapshot().Single().Id);
        bridge.FlushUpdates(); bridge.FlushUpdates();
        Assert.AreEqual(2, changes);
        scene.IsVisible = false;
        Assert.AreEqual(0, bridge.Snapshot().Count);
        button.InvalidateVisual(); bridge.SetRoot(null); bridge.FlushUpdates();
        Assert.AreEqual(3, changes); Assert.AreEqual(0, bridge.Snapshot().Count);
    }

    [TestMethod]
    public void SemanticBoundsIncludeNonSemanticAncestorsAndFocusNeedsNoSnapshot()
    {
        using var scene = new DrawingScene(null);
        using var outer = new DrawingPanel(); using var inner = new DrawingPanel();
        using var box = new DrawingTextBox { Text = "中文" };
        scene.Children.Add(outer); outer.Children.Add(inner); inner.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 400, 300));
        outer.Arrange(new Rect(10, 20, 200, 100));
        inner.Arrange(new Rect(7, 9, 150, 80));
        box.Arrange(new Rect(5, 6, 40, 20));
        using var bridge = new DrawingSemanticBridge(() => { }, deferUpdates: true);
        bridge.SetRoot(scene); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.Focus());
        var id = bridge.FocusedTextId;
        Assert.IsTrue(id > 0);
        var node = bridge.Snapshot().Single();
        Assert.AreEqual(id, node.Id);
        Assert.AreEqual(new Rect(22, 35, 40, 20), node.Bounds);
        Assert.AreEqual(DrawingSemanticTree.GetBounds(scene, box), (Rect?)node.Bounds);
        scene.OnLostFocus(EventArgs.Empty);
        Assert.AreEqual(0, bridge.FocusedTextId);
    }
}
