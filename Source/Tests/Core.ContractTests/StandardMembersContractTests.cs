using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class StandardMembersContractTests
{
    [TestMethod]
    public void TabItemsMirrorSelectionAndStripPlacementBothWays()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var first = new DrawingTabItem { Header = "one", Content = "page one" };
        var second = new DrawingTabItem { Header = "two", Content = "page two" };
        var tabs = new DrawingTabControl { ItemsSource = new[] { first, second } };
        scene.Children.Add(tabs); tabs.Arrange(new Rect(0, 0, 400, 300)); tabs.UpdateLayout();
        Assert.IsTrue(first.IsSelected); Assert.IsFalse(second.IsSelected);
        second.IsSelected = true;
        Assert.AreSame(second, tabs.SelectedItem, "Selecting an item selects it in the tab control.");
        Assert.IsFalse(first.IsSelected);
        tabs.SelectedIndex = 0;
        Assert.IsTrue(first.IsSelected); Assert.IsFalse(second.IsSelected);
        tabs.TabStripPlacement = Dock.Left;
        Assert.AreEqual(Dock.Left, first.TabStripPlacement); Assert.AreEqual(Dock.Left, second.TabStripPlacement);
    }

    [TestMethod]
    public void BringIntoViewRaisesARequestThatScrollViewersHonourUnlessHandled()
    {
        using var scene = new DrawingScene(null);
        var stack = new DrawingStack();
        var items = Enumerable.Range(0, 20).Select(i => new DrawingBorder { Height = 40 }).ToArray();
        foreach (var item in items) stack.Children.Add(item);
        using var viewer = new DrawingScrollViewer { Content = stack };
        scene.Children.Add(viewer); scene.OnLoaded(); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        DrawingRequestBringIntoViewEventArgs? seen = null;
        stack.RequestBringIntoView += (_, e) => seen = e;
        items[^1].BringIntoView();
        Assert.AreSame(items[^1], seen?.TargetObject);
        Assert.AreEqual(new Rect(0, 0, items[^1].LayoutRect.Width, 40), seen!.TargetRect);
        Assert.IsTrue(viewer.VerticalOffset > 0, "The enclosing viewer scrolled to the element.");
        viewer.ScrollTo(0);
        stack.RequestBringIntoView += (_, e) => e.Handled = true;
        items[^1].BringIntoView();
        Assert.AreEqual(0, viewer.VerticalOffset, "A handled request does not scroll.");
    }

    [TestMethod]
    public void ColumnHeaderSeparatorsAreThemedAndLeftClickPrecedesSorting()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var header = new DrawingDataGridColumnHeader { Content = "Name" };
        scene.Children.Add(header); header.Arrange(new Rect(0, 0, 120, 32)); header.UpdateLayout();
        var separator = DrawingTemplatedControl.EnumerateGeneratedTree(header).OfType<DrawingBorder>().Single(border => border.Width == 1);
        Assert.IsTrue(separator.IsVisible, "Separators are on by default.");
        Assert.IsNotNull(header.SeparatorBrush, "The theme supplies the separator brush.");
        header.AreSeparatorsVisible = false;
        Assert.IsFalse(separator.IsVisible);
        header.AreSeparatorsVisible = true;
        Assert.IsTrue(separator.IsVisible);
        var clicks = 0; header.LeftClick += (_, _) => clicks++;
        header.OnClick();
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void VisiblePrimaryCommandsExcludeOverflowedOnes()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var bar = new DrawingCommandBar();
        var commands = Enumerable.Range(0, 6).Select(i => new DrawingCommandBarButton { Label = "C" + i, Width = 60, Height = 40 }).ToArray();
        foreach (var command in commands) bar.PrimaryCommands.Add(command);
        scene.Children.Add(bar); bar.Arrange(new Rect(0, 0, 800, 48)); bar.UpdateLayout();
        CollectionAssert.AreEqual(commands, bar.VisiblePrimaryCommands.ToArray(), "Everything fits.");
        bar.Arrange(new Rect(0, 0, 200, 48)); bar.UpdateLayout();
        Assert.IsTrue(bar.VisiblePrimaryCommands.Count < commands.Length, "Narrow bars move commands into the overflow.");
        Assert.IsTrue(bar.VisiblePrimaryCommands.All(command => !((IDrawingCommandBarElement)command).IsInOverflow));
    }

    [TestMethod]
    public void EffectiveViewportFollowsScrollingAndDetachment()
    {
        using var scene = new DrawingScene(null);
        var stack = new DrawingStack();
        var items = Enumerable.Range(0, 10).Select(i => new DrawingBorder { Height = 50 }).ToArray();
        foreach (var item in items) stack.Children.Add(item);
        using var viewer = new DrawingScrollViewer { Content = stack };
        scene.Children.Add(viewer); scene.OnLoaded();
        scene.Measure(300, 300); scene.Arrange(new Rect(0, 0, 300, 300)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        var seen = new List<Rect>();
        items[3].EffectiveViewportChanged += (_, e) => seen.Add(e.EffectiveViewport);
        scene.HitTest(new Point(1, 1));
        Assert.AreEqual(1, seen.Count);
        Assert.AreEqual(-150, seen[^1].Y, .5, "The visible 100 px band sits 150 px above the fourth item.");
        Assert.AreEqual(100, seen[^1].Height, .5);
        viewer.ScrollTo(120); viewer.UpdateLayout(); scene.HitTest(new Point(1, 1));
        Assert.AreEqual(2, seen.Count, "Scrolling moves the effective viewport.");
        Assert.AreEqual(-30, seen[^1].Y, .5);
        scene.HitTest(new Point(1, 1));
        Assert.AreEqual(2, seen.Count, "No change, no event.");
        stack.Children.Remove(items[3]);
        Assert.IsTrue(items[3].IsDisposed || DrawingTree.GetVisualRoot(items[3]) is null);
    }

    [TestMethod]
    public void CarouselViewportFractionCentersTheCurrentSlideAndShowsNeighbours()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var carousel = new DrawingCarousel { ItemsSource = new[] { "a", "b", "c", "d" }, ViewportFraction = .8, IsInfinite = false, Width = 500, Height = 200 };
        scene.Children.Add(carousel); scene.OnLoaded(); carousel.Arrange(new Rect(0, 0, 500, 200)); carousel.UpdateLayout();
        var presenter = DrawingTemplatedControl.EnumerateGeneratedTree(carousel).OfType<DrawingCarouselPresenter>().Single();
        carousel.SelectedIndex = 1; carousel.UpdateLayout(); presenter.Arrange(presenter.LayoutRect);
        var width = presenter.LayoutRect.Width; var extent = width * .8; var lead = (width - extent) / 2;
        Assert.AreEqual(lead, presenter.Slides[1].LayoutRect.X, .5, "The current slide is centered.");
        Assert.AreEqual(extent, presenter.Slides[1].LayoutRect.Width, .5);
        Assert.AreEqual(lead - extent, presenter.Slides[0].LayoutRect.X, .5, "The previous slide peeks in on the left.");
        Assert.IsTrue(presenter.Slides[2].LayoutRect.X < width, "The next slide starts inside the viewport.");
    }
}
