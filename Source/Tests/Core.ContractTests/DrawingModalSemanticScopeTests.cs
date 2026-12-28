using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingModalSemanticScopeTests
{
    [TestMethod]
    public void ModalRetiresBackgroundVirtualQueriesAndActionsUntilOwnerReturns()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var anchor = new DrawingButton { Content = "Open modal" };
        using var list = new DrawingListBox { Theme = null,
            ItemsSource = Enumerable.Range(0, 10000).Select(index => "item " + index).ToArray() };
        scene.Children.Add(anchor); scene.Children.Add(list);
        scene.Arrange(new Rect(0, 0, 1280, 840)); scene.OnLoaded();
        anchor.Arrange(new Rect(10, 10, 180, 40)); list.Arrange(new Rect(10, 60, 300, 200));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var ownerId = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.List).Id;
        var itemId = bridge.GetVirtualSelectionItem(ownerId, 9999);
        Assert.IsTrue(itemId > 0); Assert.IsTrue(bridge.TryGetNode(itemId, out _));
        using var editor = new DrawingButton { Content = "Modal editor" };
        using var modal = new DrawingDrawer { Content = editor };
        Assert.IsTrue(modal.Show(anchor)); scene.UpdateLayout();
        Assert.IsFalse(bridge.TryGetNode(ownerId, out _)); Assert.IsFalse(bridge.TryGetNode(itemId, out _));
        Assert.AreEqual(0, bridge.GetNativeChildCount(ownerId));
        Assert.AreEqual(0, bridge.GetChildren(ownerId).Length);
        Assert.AreEqual(0, bridge.FindItem(ownerId, name: "item 9999"));
        Assert.AreEqual(0, bridge.GetVirtualSelectionItem(ownerId, 9999));
        Assert.IsFalse(bridge.SelectItem(itemId, true)); Assert.IsFalse(bridge.Realize(itemId));
        modal.Close(); scene.UpdateLayout();
        Assert.AreEqual(ownerId, bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.List).Id);
        var restoredItemId = bridge.GetVirtualSelectionItem(ownerId, 9999);
        Assert.IsTrue(restoredItemId > 0); Assert.AreNotEqual(itemId, restoredItemId);
        Assert.IsTrue(bridge.TryGetNode(restoredItemId, out _));
        Assert.IsFalse(bridge.TryGetNode(itemId, out _), "A cached modal-excluded occurrence cannot regain authority later.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void NestedModalsHideBackgroundQueriesAndRetainedActionsThenRestoreIdentity()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var background = new DrawingButton { Content = "Background" };
        scene.Children.Add(background); scene.Arrange(new Rect(0, 0, 1280, 840));
        background.Arrange(new Rect(10, 10, 180, 40));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); background.Focus();
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var backgroundId = bridge.Snapshot().Single(node => node.Name == "Background").Id;
        using var outerEditor = new DrawingButton { Content = "Outer editor" };
        using var outer = new DrawingDrawer { Content = outerEditor };
        Assert.IsTrue(outer.Show(background)); outerEditor.Focus(); scene.UpdateLayout();
        var outerId = bridge.Snapshot().Single(node => node.Name == "Outer editor").Id;
        Assert.IsFalse(bridge.TryGetNode(backgroundId, out _)); Assert.IsFalse(bridge.Invoke(backgroundId));
        Assert.IsFalse(DrawingSemanticTree.Contains(scene, background));
        Assert.IsFalse(DrawingSemanticTree.GetChildren(scene).Contains(background));
        var nodeCount = bridge.Snapshot().Count;
        for (var index = 0; index < 10; index++) { scene.InvalidateVisual(); bridge.Snapshot(); }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var index = 0; index < 100; index++) { scene.InvalidateVisual(); bridge.Snapshot(); }
        watch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"Active modal / {nodeCount} peers / 100 warm semantic rebuilds: {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} B; 1280x840 arranged scene, no drawing.");
        Assert.IsTrue(allocated <= 100L * (nodeCount * System.Runtime.CompilerServices.Unsafe.SizeOf<DrawingSemanticNode>() + 512),
            $"Modal scope must preserve the existing snapshot allocation budget: {allocated} B.");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds);
        using var innerEditor = new DrawingButton { Content = "Inner editor" };
        using var inner = new DrawingOverlayMessageBox { Content = innerEditor };
        Assert.IsTrue(inner.Show(outerEditor)); innerEditor.Focus(); scene.UpdateLayout();
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Name == "Inner editor"));
        Assert.IsFalse(bridge.TryGetNode(outerId, out _)); Assert.IsFalse(bridge.Invoke(outerId));
        Assert.IsFalse(DrawingSemanticTree.Contains(scene, outerEditor));
        inner.Close(); scene.UpdateLayout();
        Assert.AreEqual(outerId, bridge.Snapshot().Single(node => node.Name == "Outer editor").Id);
        Assert.IsFalse(bridge.TryGetNode(backgroundId, out _));
        outer.Close(); scene.UpdateLayout();
        Assert.AreEqual(backgroundId, bridge.Snapshot().Single(node => node.Name == "Background").Id);
        Assert.IsTrue(DrawingSemanticTree.Contains(scene, background));
    }

    [TestMethod]
    public void AnchoredChildPopupsStayInsideScopeWhileUnrelatedPopupsAreHidden()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        using var background = new DrawingButton { Content = "Background" };
        scene.Children.Add(background); scene.Arrange(new Rect(0, 0, 1280, 840)); scene.OnLoaded();
        background.Arrange(new Rect(10, 10, 180, 40));
        using var anchor = new DrawingButton { Content = "Modal anchor" };
        using var modal = new DrawingDrawer { Content = anchor }; Assert.IsTrue(modal.Show(background));
        using var childItem = new DrawingButton { Content = "Child popup item" };
        using var child = new DrawingPopup { Content = childItem, PresentationMode = DrawingPopupPresentationMode.Scene, PlacementTarget = anchor, IsOpen = true };
        using var unrelatedItem = new DrawingButton { Content = "Unrelated item" };
        using var unrelated = new DrawingPopup { Content = unrelatedItem, PresentationMode = DrawingPopupPresentationMode.Scene, PlacementTarget = background, IsOpen = true };
        scene.UpdateLayout();
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Name == "Child popup item"));
        Assert.IsFalse(bridge.Snapshot().Any(node => node.Name == "Unrelated item"));
        Assert.IsTrue(DrawingSemanticTree.Contains(scene, childItem));
        Assert.IsFalse(DrawingSemanticTree.Contains(scene, unrelatedItem));
    }

    [TestMethod]
    public void ChangingModalityRestoresBackgroundAndClosingRetiresPopupPeersImmediately()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var background = new DrawingButton { Content = "Background" };
        scene.Children.Add(background); scene.Arrange(new Rect(0, 0, 1280, 840)); scene.OnLoaded();
        background.Arrange(new Rect(10, 10, 180, 40));
        using var editor = new DrawingButton { Content = "Modal editor" };
        using var modal = new DrawingDrawer { Content = editor }; Assert.IsTrue(modal.Show(background));
        scene.Animations.Tick(TimeSpan.Zero);
        scene.Animations.Tick(TimeSpan.FromSeconds(1)); scene.UpdateLayout();
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        Assert.IsFalse(bridge.Snapshot().Any(node => node.Name == "Background"));
        modal.IsModal = false; scene.UpdateLayout();
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Name == "Background"));
        modal.IsModal = true; scene.UpdateLayout();
        Assert.IsFalse(bridge.Snapshot().Any(node => node.Name == "Background"));
        var editorId = bridge.Snapshot().Single(node => node.Name == "Modal editor").Id;
        modal.Close();
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Name == "Background"));
        Assert.IsFalse(bridge.TryGetNode(editorId, out _));
        Assert.IsFalse(DrawingSemanticTree.Contains(scene, editor));
    }
}
