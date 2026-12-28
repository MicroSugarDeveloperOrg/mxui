using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingItemsUpdateContractTests
{
    public TestContext TestContext { get; set; } = null!;

    private static DrawingDataTemplate Rows() => new(item =>
        new DrawingButton { Content = item, Height = 20 });

    private static void Present(DrawingScene scene, IDrawingElement element)
    {
        scene.Children.Add(element);
        scene.Arrange(new Rect(0, 0, 240, 100));
        scene.OnLoaded();
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 230, Y = 90 });
    }

    [TestMethod]
    public void PanelReplacementKeepsContainerCallbacksLiveAndPublishesSettledScene()
    {
        using var scene = new DrawingScene(null);
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Spacing = 5 }),
            ItemTemplate = Rows(), ItemsSource = Enumerable.Range(0, 12).ToArray()
        };
        items.SetViewport(0, 50, 20, 0);
        using var styles = AntDesignStyles.Attach(scene);
        Present(scene, items);
        var first = items.ItemContainers[0];
        var template = first.TemplateRoot;
        var previous = items.ItemsPanelRoot!;
        var notifications = 0;
        var ancestry = 0;
        var partialPublications = 0;
        scene.Invalidated += (_, _) => notifications++;
        first.AncestryChanged += (_, _) => { ancestry++; partialPublications += notifications; };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 5 });
        watch.Stop();
        TestContext.WriteLine($"Panel swap: {watch.Elapsed.TotalMilliseconds:F3} ms, {notifications} scene notifications, {ancestry} ancestry callbacks");
        Assert.IsTrue(ancestry > 0);
        Assert.AreEqual(0, partialPublications, "Ancestry must stay synchronous without publishing intermediate panel moves.");
        Assert.IsTrue(notifications <= 3, "Scene notifications must not scale with moved containers/template parts.");
        Assert.IsTrue(previous.IsDisposed);
        Assert.AreSame(first, items.ItemContainers[0]);
        Assert.AreSame(template, first.TemplateRoot);
        Assert.AreEqual(2, items.ItemContainers.Count);
        Assert.AreEqual(295d, items.TotalExtent);
        Assert.AreEqual(25d, items.GetItemBounds(1).Top);
    }

    [TestMethod]
    public void SourceResetAndViewportShiftPublishOnlyAfterContainerIndexesSettle()
    {
        using var scene = new DrawingScene(null);
        var source = new ObservableCollection<int>(Enumerable.Range(0, 100));
        using var items = new DrawingVirtualizingItemsControl { ItemTemplate = Rows(), ItemsSource = source };
        items.SetViewport(0, 50, 20, 0);
        using var styles = AntDesignStyles.Attach(scene);
        Present(scene, items);
        var notifications = 0;
        var publications = 0;
        scene.Invalidated += (_, _) => notifications++;
        items.ViewportChanged += (_, _) =>
        {
            publications++;
            Assert.AreEqual(2000d, items.TotalExtent);
            Assert.AreEqual((int)(items.VerticalOffset / 20), items.RealizationStart);
        };
        items.SetViewport(400, 50, 20, 0);
        TestContext.WriteLine($"Viewport shift: {notifications} scene notifications");
        Assert.AreEqual(1, publications);
        Assert.IsTrue(notifications <= 3);
        notifications = 0;
        items.ItemsSource = Enumerable.Range(100, 100).ToArray();
        TestContext.WriteLine($"Source replacement: {notifications} scene notifications");
        Assert.AreEqual(120, items.ItemContainers[0].Item);
        Assert.IsTrue(notifications <= 3);
        source.Add(1000);
        Assert.AreEqual(2000d, items.TotalExtent, "The previous source must be unsubscribed.");
    }

    [TestMethod]
    public void ObservableChangesKeepCollectionCallbacksSynchronousWithinSceneBatch()
    {
        using var scene = new DrawingScene(null);
        var source = new ObservableCollection<int>(Enumerable.Range(0, 12));
        using var items = new DrawingItemsControl { ItemTemplate = Rows(), ItemsSource = source };
        using var styles = AntDesignStyles.Attach(scene);
        Present(scene, items);
        var retained = items.ItemContainers[0];
        var notifications = 0;
        var changes = 0;
        var partialPublications = 0;
        scene.Invalidated += (_, _) => notifications++;
        items.Children.ContentsChanged += (_, _) => { changes++; partialPublications += notifications; };
        source.Move(0, 11);
        Assert.AreSame(retained, items.ItemContainers[11]);
        Assert.IsTrue(changes > 0);
        Assert.AreEqual(0, partialPublications);
        Assert.IsTrue(notifications <= 3);
        notifications = changes = partialPublications = 0;
        source.Clear();
        Assert.AreEqual(0, items.ItemContainers.Count);
        Assert.IsTrue(retained.IsDisposed);
        Assert.IsTrue(changes > 0);
        Assert.AreEqual(0, partialPublications);
        Assert.IsTrue(notifications <= 3);
    }

    [TestMethod]
    public void FailedPanelFactoryDoesNotLeaveSceneNotificationsSuspended()
    {
        using var scene = new DrawingScene(null);
        using var items = new DrawingItemsControl { ItemTemplate = Rows(), ItemsSource = new[] { 0, 1 } };
        Present(scene, items);
        var first = items.ItemContainers[0];
        Assert.Throws<InvalidOperationException>(() => items.ItemsPanel =
            new DrawingItemsPanelTemplate(() => throw new InvalidOperationException("Panel factory")));
        Assert.AreSame(first, items.ItemContainers[0]);
        var notifications = 0;
        scene.Invalidated += (_, _) => notifications++;
        scene.InvalidateVisual();
        Assert.AreEqual(1, notifications);
    }

    [TestMethod]
    public void ViewportCallbackMayDisposeSceneWithoutPublishingToDisposedHost()
    {
        using var scene = new DrawingScene(null);
        using var items = new DrawingVirtualizingItemsControl { ItemTemplate = Rows(), ItemsSource = Enumerable.Range(0, 100).ToArray() };
        items.SetViewport(0, 50, 20, 0);
        Present(scene, items);
        var disposedNotifications = 0;
        scene.Invalidated += (_, _) => { if (scene.IsDisposed) disposedNotifications++; };
        items.ViewportChanged += (_, _) => scene.Dispose();
        items.SetViewport(400, 50, 20, 0);
        Assert.IsTrue(scene.IsDisposed);
        Assert.AreEqual(0, disposedNotifications);
        Assert.IsFalse(items.IsDisposed, "The scene does not own borrowed controls.");
    }

    [TestMethod]
    public void TemplateActivationPublishesAfterCallbacksAndFailedReplacementReleasesBatch()
    {
        using var scene = new DrawingScene(null);
        using var control = new DrawingTemplatedControl();
        Present(scene, control);
        var notifications = 0;
        var activated = 0;
        var partialPublications = 0;
        scene.Invalidated += (_, _) => notifications++;
        control.TemplateApplied += (_, _) =>
        {
            activated++;
            partialPublications += notifications;
            Assert.IsNotNull(control.TemplateRoot);
            Assert.AreSame(control, control.TemplateRoot.VisualParent);
        };
        control.Template = new DrawingControlTemplate(_ =>
        {
            var stack = new DrawingStack();
            for (var i = 0; i < 12; i++) stack.Children.Add(new DrawingTextBlock { Text = i.ToString() });
            return stack;
        });
        Assert.AreEqual(1, activated);
        Assert.AreEqual(0, partialPublications);
        Assert.IsTrue(notifications <= 3);
        var root = control.TemplateRoot;
        Assert.Throws<InvalidOperationException>(() => control.Template =
            new DrawingControlTemplate(_ => throw new InvalidOperationException("Template factory")));
        Assert.AreSame(root, control.TemplateRoot);
        notifications = 0;
        scene.InvalidateVisual();
        Assert.AreEqual(1, notifications);
    }
}
