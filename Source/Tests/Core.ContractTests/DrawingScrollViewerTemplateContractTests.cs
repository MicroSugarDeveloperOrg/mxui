using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>DrawingScrollViewer is templated with the standard ScrollViewer structure: PART_ContentPresenter is the viewport and the
/// scrollbars are optional template parts. Content stays a borrowed logical child of the viewer.</summary>
[TestClass]
public class DrawingScrollViewerTemplateContractTests
{
    /// <summary>Scrollbars beside the viewport (no overlay), as in many existing templates.</summary>
    private static DrawingControlTemplate SideBySide(double thickness) => new(_ =>
    {
        var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(new DrawingScrollContentPresenter());
        grid.Children.Add(new DrawingScrollBar { Orientation = Orientation.Vertical });
        grid.Children.Add(new DrawingScrollBar());
        return grid;
    }, context =>
    {
        var grid = (DrawingGrid)context.Root;
        var vertical = (DrawingElement)grid.Children[1]; var horizontal = (DrawingElement)grid.Children[2];
        context.RegisterName("PART_ContentPresenter", grid.Children[0]);
        context.RegisterName("PART_VerticalScrollBar", vertical); context.RegisterName("PART_HorizontalScrollBar", horizontal);
        context.Set(vertical, DrawingGrid.ColumnProperty, 1); context.Set(horizontal, DrawingGrid.RowProperty, 1);
        context.Set(vertical, DrawingElement.WidthProperty, thickness); context.Set(vertical, DrawingElement.HeightProperty, double.NaN);
        context.Set(horizontal, DrawingElement.HeightProperty, thickness); context.Set(horizontal, DrawingElement.WidthProperty, double.NaN);
        foreach (var bar in new[] { vertical, horizontal })
        { context.Set(bar, DrawingElement.MinWidthProperty, 0d); context.Set(bar, DrawingElement.MinHeightProperty, 0d); }
    });

    [TestMethod]
    public void DefaultViewerConstrainsWidthAndAllowsVerticalScrolling()
    {
        using var viewer = new DrawingScrollViewer { Content = new DrawingBorder { Width = 900, Height = 500 } };
        Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);
        Assert.AreEqual(ScrollBarVisibility.Auto, viewer.VerticalScrollBarVisibility);
        viewer.Arrange(new Rect(0, 0, 740, 300)); viewer.UpdateLayout();
        viewer.ScrollTo(160, 200);
        Assert.AreEqual(0d, viewer.HorizontalOffset);
        Assert.AreEqual(200d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void DisablingHorizontalScrollingWrapsOrdinaryContentAndRestoresItOnReenable()
    {
        using var wrap = new DrawingWrapPanel { ItemWidth = 60, ItemHeight = 20 };
        wrap.Children.Add(new DrawingBorder());
        wrap.Children.Add(new DrawingBorder());
        using var viewer = new DrawingScrollViewer { Content = wrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        viewer.Arrange(new Rect(0, 0, 100, 80)); viewer.UpdateLayout();
        Assert.AreEqual(120d, viewer.ExtentWidth);
        Assert.AreEqual(20d, viewer.ExtentHeight);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.UpdateLayout();
        Assert.AreEqual(0d, viewer.ScrollableWidth);
        Assert.AreEqual(40d, viewer.ExtentHeight);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        viewer.UpdateLayout();
        Assert.AreEqual(20d, viewer.ScrollableWidth);
        Assert.AreEqual(20d, viewer.ExtentHeight);
    }

    [TestMethod]
    [DataRow(ScrollBarVisibility.Auto)]
    [DataRow(ScrollBarVisibility.Visible)]
    [DataRow(ScrollBarVisibility.Hidden)]
    public void OrdinaryContentKeepsItsWidthAndCanScrollToTheFarEdge(ScrollBarVisibility policy)
    {
        using var content = new DrawingGrid { Width = 900, Height = 500 };
        using var viewer = new DrawingScrollViewer { Content = content, HorizontalScrollBarVisibility = policy };
        viewer.Arrange(new Rect(0, 0, 740, 300)); viewer.UpdateLayout();
        Assert.AreEqual(900d, viewer.ExtentWidth);
        Assert.AreEqual(500d, viewer.ExtentHeight);
        viewer.ScrollTo(1000, 1000);
        Assert.AreEqual(160d, viewer.HorizontalOffset);
        Assert.AreEqual(200d, viewer.VerticalOffset);
        Assert.AreEqual(-160d, content.LayoutRect.X);
        Assert.AreEqual(900d, content.LayoutRect.Width);
        Assert.AreEqual(policy != ScrollBarVisibility.Hidden, viewer.HorizontalScrollBar!.IsVisible);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.UpdateLayout();
        Assert.AreEqual(0d, viewer.HorizontalOffset);
        Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void ViewportWidthWithMinimumRetainsTheExecutionGridAtSmallSizes()
    {
        using var content = new DrawingGrid { MinWidth = 856 };
        using var viewer = new DrawingScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        foreach (var width in new[] { 864d, 740d, 864d })
        {
            viewer.Arrange(new Rect(0, 0, width, 300)); viewer.UpdateLayout();
            content.Width = viewer.ViewportWidth;
            viewer.UpdateLayout();
            Assert.AreEqual(Math.Max(856, width), content.LayoutRect.Width);
            Assert.AreEqual(Math.Max(0, 856 - width), viewer.ScrollableWidth);
        }
    }

    [TestMethod]
    public void DefaultTemplateOverlaysScrollBarsOnTheWholeViewport()
    {
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content };
        Assert.AreSame(DrawingScrollViewer.DefaultTemplate, viewer.Template);
        viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        Assert.IsInstanceOfType<DrawingScrollContentPresenter>(content.VisualParent);
        Assert.AreSame(viewer, content.LogicalParent);
        Assert.AreSame(viewer.VerticalScrollBar, viewer.TemplateNameScope!.Find("PART_VerticalScrollBar"));
        Assert.IsTrue(viewer.VerticalScrollBar!.IsVisible);
        Assert.AreEqual(200d, viewer.ViewportWidth, "Overlay chrome must not take viewport width.");
        Assert.AreEqual(100d, viewer.ViewportHeight);
        Assert.AreEqual(500d, viewer.ScrollableExtent);
    }

    [TestMethod]
    public void CustomTemplateDefinesTheViewportAndKeepsBorrowedContentAcrossReplacement()
    {
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content, Template = SideBySide(10) };
        viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        Assert.IsTrue(viewer.VerticalScrollBar!.IsVisible);
        Assert.AreEqual(190d, viewer.ViewportWidth, "Side-by-side chrome shrinks the viewport.");
        Assert.AreEqual(new Rect(190, 0, 10, 100), viewer.VerticalScrollBar.LayoutRect);
        viewer.ScrollTo(300); Assert.AreEqual(300d, viewer.VerticalScrollBar.Value);
        viewer.VerticalScrollBar.SetInteractiveValue(120); Assert.AreEqual(120d, viewer.VerticalOffset);

        var oldBar = viewer.VerticalScrollBar;
        viewer.Template = DrawingScrollViewer.DefaultTemplate; viewer.UpdateLayout();
        Assert.IsTrue(oldBar.IsDisposed, "The replaced template's chrome is released.");
        Assert.IsFalse(content.IsDisposed, "Content is borrowed and survives template replacement.");
        Assert.IsInstanceOfType<DrawingScrollContentPresenter>(content.VisualParent);
        Assert.AreSame(viewer, content.LogicalParent);
        Assert.AreEqual(200d, viewer.ViewportWidth);

        viewer.Dispose();
        Assert.IsFalse(content.IsDisposed, "Disposing the viewer never disposes borrowed content.");
        Assert.IsNull(content.VisualParent);
    }

    [TestMethod]
    public void ContentIsInTheVisualTreeBeforeTheFirstLayout()
    {
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content };
        Assert.IsInstanceOfType<DrawingScrollContentPresenter>(content.VisualParent);
        Assert.AreSame(viewer, content.VisualParent!.VisualParent!.VisualParent);
    }

    [TestMethod]
    public void TemplateWithoutScrollBarsStillScrolls()
    {
        var bare = new DrawingControlTemplate(_ => new DrawingScrollContentPresenter(),
            context => context.RegisterName("PART_ContentPresenter", context.Root));
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content, Template = bare };
        viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        Assert.IsNull(viewer.VerticalScrollBar);
        viewer.ScrollTo(250); Assert.AreEqual(250d, viewer.VerticalOffset);
        Assert.AreEqual(-250d, content.LayoutRect.Y);
    }

    [TestMethod]
    public void EachViewerBuildsItsTemplateOnceEvenInAThemedScene()
    {
        // Performance budget: Content forces the default template once; the theme must not rebuild it.
        using var scene = new DrawingScene { AnimationsEnabled = false }; scene.Styles.Add(new AntDesignTheme());
        var stack = new DrawingStack(); scene.Content = stack;
        var builds = 0; var viewers = new List<DrawingScrollViewer>();
        for (var i = 0; i < 200; i++)
        {
            var viewer = new DrawingScrollViewer { Content = new DrawingStack { Height = 300 }, Height = 50 };
            viewer.TemplateApplied += (_, _) => builds++;
            viewers.Add(viewer); stack.Children.Add(viewer);
        }
        scene.Measure(400, 10000); scene.Arrange(new Rect(0, 0, 400, 10000)); scene.UpdateLayout();
        Assert.AreEqual(0, builds, "Templates were built when Content was set, before TemplateApplied was observed.");
        Assert.IsTrue(viewers.All(viewer => viewer.VerticalScrollBar is { IsVisible: true } && viewer.ViewportHeight == 50));
        foreach (var viewer in viewers) viewer.ScrollTo(100);
        scene.UpdateLayout();
        Assert.AreEqual(0, builds, "Scrolling and layout never rebuild the template.");
    }

    private sealed class CountingViewer : DrawingScrollViewer
    {
        public int Measures;
        public int Arranges;
        protected override void ArrangeOverride(Size size)
        { Arranges++; base.ArrangeOverride(size); }
        protected override Size MeasureOverride(Size constraint)
        { Measures++; return base.MeasureOverride(constraint); }
    }

    [TestMethod]
    public void MetricsPublishOnceAndStableLayoutStaysIdle()
    {
        using var viewer = new CountingViewer { Content = new DrawingBorder { Width = 1200, Height = 900 },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        var changes = new List<string>();
        viewer.PropertyChanged += (_, e) => changes.Add(e.PropertyName!);
        viewer.Measure(600, 300);
        Assert.IsFalse(changes.Contains(nameof(viewer.ViewportWidth)));
        viewer.Arrange(new Rect(0, 0, 600, 300)); viewer.UpdateLayout();
        var count = viewer.Measures;
        var arranged = viewer.Arranges;
        viewer.ScrollTo(30, 40); viewer.ScrollTo(30, 40);
        viewer.UpdateLayout(); viewer.UpdateLayout();
        Assert.AreEqual(count, viewer.Measures);
        Assert.AreEqual(arranged, viewer.Arranges);
        foreach (var name in new[] { "ViewportWidth", "ViewportHeight", "ExtentWidth", "ExtentHeight",
            "HorizontalOffset", "VerticalOffset", "ScrollableWidth", "ScrollableHeight" })
            Assert.AreEqual(1, changes.Count(n => n == name), name);
    }

    [TestMethod]
    public void VerticalItemsPublishExtentAndOffset()
    {
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray() };
        using var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 24 };
        viewer.Arrange(new Rect(0, 0, 300, 200)); viewer.UpdateLayout();
        viewer.ScrollTo(60);
        Assert.AreEqual(2400d, viewer.GetValue(DrawingScrollViewer.ExtentHeightProperty));
        Assert.AreEqual(60d, viewer.GetValue(DrawingScrollViewer.VerticalOffsetProperty));
        Assert.AreEqual(2400 - viewer.ViewportHeight, viewer.GetValue(DrawingScrollViewer.ScrollableHeightProperty));
    }
}
