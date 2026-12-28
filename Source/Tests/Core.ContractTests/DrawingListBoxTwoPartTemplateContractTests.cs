using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>ListBox accepts the standard two-part template (PART_ScrollViewer containing PART_ItemsPresenter) as well as
/// the single DrawingListBoxPresenter part. Both shapes share row generation, selection and virtualization.</summary>
[TestClass]
public class DrawingListBoxTwoPartTemplateContractTests
{
    /// <summary>&lt;ScrollViewer x:Name="PART_ScrollViewer"&gt;&lt;ItemsPresenter x:Name="PART_ItemsPresenter"/&gt;&lt;/ScrollViewer&gt;,
    /// optionally with a header that scrolls together with the items.</summary>
    private static DrawingControlTemplate TwoPart(bool header = false) => new(_ =>
    {
        var viewer = new DrawingScrollViewer();
        var presenter = new DrawingItemsPresenter();
        if (!header) { viewer.Content = presenter; return viewer; }
        var stack = new DrawingStack();
        stack.Children.Add(new DrawingTextBlock { Text = "Header", Height = 20 });
        stack.Children.Add(presenter);
        viewer.Content = stack;
        return viewer;
    }, context =>
    {
        var viewer = (DrawingScrollViewer)context.Root;
        context.RegisterName("PART_ScrollViewer", viewer);
        context.RegisterName("PART_ItemsPresenter", viewer.Content as DrawingItemsPresenter ??
            ((DrawingStack)viewer.Content!).Children[1]);
    });

    private static List<string> Items(int count) => Enumerable.Range(0, count).Select(i => "Item " + i).ToList();

    private static DrawingItemsPresenter Presenter(DrawingListBox list) =>
        list.TemplateNameScope!.Find<DrawingItemsPresenter>("PART_ItemsPresenter")!;

    [TestMethod]
    public void TwoPartTemplateVirtualizesThroughTheScrollViewer()
    {
        using var list = new DrawingListBox { ItemsSource = Items(1000), Template = TwoPart() };
        list.Arrange(new Rect(0, 0, 200, 160)); list.UpdateLayout();
        var viewer = (DrawingScrollViewer)list.Scroll!;
        var presenter = Presenter(list);
        Assert.AreSame(list.TemplateNameScope!.Find("PART_ScrollViewer"), viewer);
        Assert.AreSame(presenter, viewer.Items, "XAML content that virtualizes uses the Items channel.");
        Assert.AreSame(presenter, viewer.Content);
        Assert.AreSame(viewer, presenter.ScrollOwner);
        Assert.AreEqual(1000 * list.ItemExtent, viewer.ExtentHeight);
        Assert.IsTrue(presenter.ItemContainers.Count is > 0 and <= 12, $"Realized {presenter.ItemContainers.Count} rows for a 160px viewport.");

        list.ScrollIntoView(500); list.UpdateLayout();
        Assert.IsTrue(viewer.VerticalOffset > 0);
        Assert.IsTrue(presenter.ItemContainers.OfType<DrawingListBoxItem>().Any(row => row.ItemIndex == 500));
        Assert.IsTrue(presenter.ItemContainers.Count <= 12, "Scrolling keeps the realization window bounded.");

        list.SelectedIndex = 500; list.UpdateLayout();
        var selected = presenter.ItemContainers.OfType<DrawingListBoxItem>().Single(row => row.ItemIndex == 500);
        Assert.IsTrue(selected.IsSelected);
        Assert.AreEqual(1, presenter.ItemContainers.OfType<DrawingListBoxItem>().Count(row => row.IsSelected));
    }

    [TestMethod]
    public void HitTestingUsesViewportLocalCoordinates()
    {
        using var list = new DrawingListBox { ItemsSource = Items(100), Template = TwoPart() };
        list.Arrange(new Rect(0, 0, 200, 160)); list.UpdateLayout();
        var presenter = Presenter(list);
        Assert.IsTrue(presenter.TryHitItem(new Point(10, 40), out var hit));
        Assert.AreEqual(1, hit.Index);
        list.Scroll!.ScrollTo(64); list.UpdateLayout();
        Assert.IsTrue(presenter.TryHitItem(new Point(10, 40), out hit));
        Assert.AreEqual(3, hit.Index);
    }

    [TestMethod]
    public void HeaderScrollsWithItemsAndEveryItemIsPresented()
    {
        using var list = new DrawingListBox { ItemsSource = Items(20), Template = TwoPart(header: true) };
        list.Arrange(new Rect(0, 0, 200, 160)); list.UpdateLayout();
        var viewer = (DrawingScrollViewer)list.Scroll!;
        var presenter = Presenter(list);
        Assert.IsNull(presenter.ScrollOwner, "The presenter is inside ordinary content, not the viewer's items channel.");
        Assert.AreEqual(20, presenter.ItemContainers.Count, "Without a viewer-supplied viewport every item is presented.");
        Assert.AreEqual(20 + 20 * list.ItemExtent, viewer.ExtentHeight);
        var header = ((DrawingStack)viewer.Content!).Children[0];
        viewer.ScrollTo(100); list.UpdateLayout();
        Assert.AreEqual(100d, viewer.VerticalOffset);
        Assert.AreEqual(-100d, ((DrawingElement)viewer.Content!).LayoutRect.Y, "Header and rows scroll together.");
        Assert.AreEqual(0d, header.LayoutRect.Y);

        list.SelectedIndex = 7; list.UpdateLayout();
        Assert.IsTrue(presenter.ItemContainers.OfType<DrawingListBoxItem>().Single(row => row.ItemIndex == 7).IsSelected);

        viewer.ScrollTo(0); list.UpdateLayout();
        list.ScrollIntoView(19); list.UpdateLayout();
        var last = presenter.ItemContainers.OfType<DrawingListBoxItem>().Single(row => row.ItemIndex == 19);
        var bottom = 20 + 20 * list.ItemExtent;
        Assert.AreEqual(bottom - viewer.ViewportHeight, viewer.VerticalOffset, 0.5, "The enclosing viewer brings the last row into view.");
        Assert.IsTrue(last.IsVisible);
    }

    [TestMethod]
    public void ScrollReportsTheViewportOfEitherTemplateShape()
    {
        using var list = new DrawingListBox { ItemsSource = Items(10) };
        var single = new DrawingListBoxPresenter();
        list.Template = new DrawingControlTemplate(_ => single, context => context.RegisterName("PART_ItemsPresenter", context.Root));
        Assert.AreSame(single, list.Scroll, "The single-part presenter is its own viewport.");
        list.Template = TwoPart();
        Assert.AreSame(list.TemplateNameScope!.Find("PART_ScrollViewer"), list.Scroll);
        Assert.AreSame(Presenter(list).ScrollOwner, list.Scroll);
        list.Template = null;
        Assert.IsNull(list.Scroll);
    }

    [TestMethod]
    public void ReplacingTheTemplateReleasesGeneratedRowsAndKeepsSelection()
    {
        using var list = new DrawingListBox { ItemsSource = Items(50), Template = TwoPart(), SelectedIndex = 2 };
        list.Arrange(new Rect(0, 0, 200, 160)); list.UpdateLayout();
        var presenter = Presenter(list);
        var rows = presenter.ItemContainers.ToList();
        Assert.IsTrue(rows.Count > 0);
        list.Template = new DrawingControlTemplate(_ => new DrawingListBoxPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root));
        list.UpdateLayout();
        Assert.IsTrue(presenter.IsDisposed, "The template owns its presenter.");
        Assert.IsTrue(rows.All(row => row.IsDisposed));
        Assert.AreEqual(2, list.SelectedIndex);
    }

    public TestContext TestContext { get; set; } = null!;

    [TestCategory("Performance")]
    [TestMethod]
    public void TwoPartShapeStaysWithinTheSinglePartBuildAndScrollBudget()
    {
        // Performance budget: 60 lists x 10,000 rows. The two-part shape adds one template level (the scroll viewer's
        // own template) per list but must realize the same bounded window and stay within 3x the single-part time.
        var source = Items(10_000);
        DrawingControlTemplate Single() => new(_ => new DrawingListBoxPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root));
        (double Milliseconds, int MaxRows) Run(Func<DrawingControlTemplate> template)
        {
            using var scene = new DrawingScene { AnimationsEnabled = false };
            var stack = new DrawingStack(); scene.Content = stack;
            var lists = new List<DrawingListBox>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 60; i++)
            {
                var list = new DrawingListBox { ItemsSource = source, Height = 160, Template = template() };
                lists.Add(list); stack.Children.Add(list);
            }
            scene.Measure(300, 60 * 160); scene.Arrange(new Rect(0, 0, 300, 60 * 160)); scene.UpdateLayout();
            foreach (var list in lists) list.ScrollIntoView(5_000);
            scene.UpdateLayout();
            clock.Stop();
            var rows = lists.Max(list => list.TemplateNameScope!.Find<DrawingVirtualizingItemsControl>("PART_ItemsPresenter") is { } items
                ? items.ItemContainers.Count : ((DrawingListBoxPresenter)list.TemplateNameScope!.Find("PART_ItemsPresenter")!).Items!.ItemContainers.Count);
            return (clock.Elapsed.TotalMilliseconds, rows);
        }
        Run(Single); Run(() => TwoPart()); // Warm up JIT and shared caches.
        var single = Run(Single);
        var twoPart = Run(() => TwoPart());
        TestContext.WriteLine($"single: {single.Milliseconds:F1} ms, {single.MaxRows} rows; two-part: {twoPart.Milliseconds:F1} ms, {twoPart.MaxRows} rows (CPU contract work, not frame latency)");
        Assert.IsTrue(twoPart.MaxRows <= 12 && single.MaxRows <= 12, "Both shapes realize only the visible window.");
        Assert.IsTrue(twoPart.Milliseconds <= single.Milliseconds * 3 + 50, $"Two-part {twoPart.Milliseconds:F1} ms vs single {single.Milliseconds:F1} ms.");
    }

    [TestMethod]
    public void TwoPartListBoxThemeCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <ControlTheme x:Key="{x:Type d:DrawingListBox}" TargetType="{x:Type d:DrawingListBox}">
                <Setter Property="Template">
                  <ControlTemplate>
                    <d:DrawingBorder Background="{TemplateBinding Background}">
                      <d:DrawingScrollViewer x:Name="PART_ScrollViewer">
                        <d:DrawingItemsPresenter x:Name="PART_ItemsPresenter" />
                      </d:DrawingScrollViewer>
                    </d:DrawingBorder>
                  </ControlTemplate>
                </Setter>
                <Style Selector="^ /template/ d|DrawingScrollViewer#PART_ScrollViewer">
                  <Setter Property="ScrollBarThickness" Value="6" />
                </Style>
              </ControlTheme>
            </ResourceDictionary>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        Assert.IsFalse(result.Errors.Contains("warning", StringComparison.OrdinalIgnoreCase), result.Errors);
        StringAssert.Contains(result.Generated, "\"PART_ScrollViewer\"");
        StringAssert.Contains(result.Generated, "\"PART_ItemsPresenter\"");
        StringAssert.Contains(result.Generated, "DrawingItemsPresenter");
    }

    [TestMethod]
    public void VirtualizingContentRoutesToItemsAndBack()
    {
        using var viewer = new DrawingScrollViewer();
        using var items = new DrawingVirtualizingItemsControl();
        using var plain = new DrawingStack();
        viewer.Content = items;
        Assert.AreSame(items, viewer.Items);
        Assert.AreSame(items, viewer.Content);
        viewer.Content = plain;
        Assert.IsNull(viewer.Items);
        Assert.AreSame(plain, viewer.Content);
        Assert.IsNull(items.VisualParent);
        viewer.Content = null;
        viewer.Items = items;
        Assert.IsNull(viewer.Content, "Items assigned directly keeps the original Content/Items separation.");
        viewer.Items = null;
        viewer.Content = items;
        viewer.Content = null;
        Assert.IsNull(viewer.Items);
    }
}
