using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ScrollPresenterMembersTests
{
    private static (DrawingScene Scene, DrawingScrollViewer Viewer) Mount(bool autoHide)
    {
        var scene = new DrawingScene(null); AntDesignStyles.Attach(scene);
        var viewer = new DrawingScrollViewer { Content = new DrawingBorder { Width = 300, Height = 1200 }, AutoHideScrollBars = autoHide, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        scene.Children.Add(viewer); scene.OnLoaded(); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300));
        viewer.Arrange(new Rect(0, 0, 300, 200)); scene.UpdateLayout();
        return (scene, viewer);
    }

    [TestMethod]
    public void ContentPresenterReportsAndDrivesTheViewersScrollState()
    {
        var (scene, viewer) = Mount(autoHide: true); using var _ = scene;
        var presenter = DrawingTemplatedControl.EnumerateGeneratedTree(viewer).OfType<DrawingScrollContentPresenter>().Single();
        Assert.IsTrue(presenter.CanVerticallyScroll); Assert.IsFalse(presenter.CanHorizontallyScroll, "Disabled horizontal scrolling.");
        Assert.AreEqual(1200d, presenter.Extent.Height); Assert.AreEqual(viewer.ViewportHeight, presenter.Viewport.Height);
        presenter.Offset = new Point(0, 300);
        Assert.AreEqual(300d, viewer.VerticalOffset, "Setting Offset scrolls the viewer."); Assert.AreEqual(300d, presenter.Offset.Y);
    }

    [TestMethod]
    public void IsExpandedFollowsTheScrollBarsPresenter()
    {
        var (scene, viewer) = Mount(autoHide: false); using var _ = scene;
        Assert.IsTrue(viewer.IsExpanded, "A bar that never auto-hides is shown expanded.");
        var (hiddenScene, hidden) = Mount(autoHide: true); using var __ = hiddenScene;
        Assert.IsFalse(hidden.IsExpanded, "An auto-hiding bar without pointer or focus is collapsed.");
    }
}
