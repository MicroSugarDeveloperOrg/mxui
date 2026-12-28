using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>VirtualizingStackPanel.Orientation = Horizontal in a list (design: large-items-design.md, phase 1).</summary>
[TestClass]
public sealed class HorizontalVirtualizingStackPanelTests
{
    private sealed class Host : IDisposable
    {
        public DrawingScene Scene { get; } = new() { AnimationsEnabled = false };
        private readonly IDisposable _styles;
        public DrawingListBox List { get; }
        public DrawingVirtualizingStackPanel? Panel;
        public Host(int count, double? height = 48)
        {
            _styles = AntDesignStyles.Attach(Scene);
            List = new DrawingListBox { Width = 400, HorizontalAlignment = HorizontalAlignment.Left,
                ItemsSource = Enumerable.Range(0, count).ToArray(),
                // Explicit widths: test scenes have no text metrics.
                ItemTemplate = new DrawingDataTemplate(item => new DrawingBorder { Width = 30 + (int)item! % 7 * 10, Height = 20 }),
                ItemsPanel = new DrawingItemsPanelTemplate(() => Panel = new DrawingVirtualizingStackPanel { Orientation = Orientation.Horizontal }) };
            DrawingScrollViewer.SetHorizontalScrollBarVisibility(List, ScrollBarVisibility.Auto);
            if (height is { } h) List.Height = h;
            var stack = new DrawingStack(); stack.Children.Add(List);
            Scene.Content = stack; Scene.OnLoaded(); Layout();
        }
        public DrawingListBoxPresenter Presenter => List.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        public DrawingVirtualizingItemsControl Items => (DrawingVirtualizingItemsControl)Presenter.Items!;
        public void Layout() { Scene.Measure(800, 600); Scene.Arrange(new Rect(0, 0, 800, 600)); Scene.UpdateLayout(); }
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void ItemsRunLeftToRightWithMeasuredWidthsAndOnlyVisibleOnesAreRealized()
    {
        using var host = new Host(10_000);
        var items = host.Items;
        Assert.IsTrue(items.ItemContainers.Count is > 0 and < 60, $"Realized {items.ItemContainers.Count} of 10,000.");
        var first = items.GetItemBounds(0); var second = items.GetItemBounds(1);
        Assert.AreEqual(0d, first.X); Assert.AreEqual(first.Right, second.X, 0.01, "Stacked along x.");
        Assert.AreNotEqual(first.Width, second.Width, "Widths are measured per item.");
        Assert.AreEqual(0d, first.Y); Assert.IsTrue(first.Height > 0);
        var container = items.ItemContainers[0];
        Assert.AreEqual(first.Width, container.LayoutRect.Width, 0.01);
        Assert.IsTrue(host.Presenter.ExtentWidth > 400 * 10, "The extent runs along x.");
        Assert.AreEqual(0d, host.Presenter.ScrollableExtent, "Nothing to scroll vertically.");
    }

    [TestMethod]
    public void NativeScrollUsesTheLiveHorizontalPanelAndRetiresSourceSnapshots()
    {
        using var host = new Host(5_000);
        var presenter = host.Presenter.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
        Assert.AreSame(host.Items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out var list, out _));
        Assert.AreSame(host.List, list);
        Assert.IsTrue(host.Items.TryGetStackScrollState(true, out var first));

        host.Presenter.ScrollTo(20_000, 0);
        host.Layout();
        Assert.IsTrue(host.Items.TryGetStackScrollState(true, out var scrolled));
        Assert.AreEqual(first.ItemsRevision, scrolled.ItemsRevision);
        Assert.AreEqual(20_000d, scrolled.Offset, 0.01);
        Assert.IsTrue(host.Items.RealizationStart > 100);

        host.List.ItemsSource = Enumerable.Range(0, 40).ToArray();
        host.Layout();
        Assert.IsTrue(host.Items.TryGetStackScrollState(true, out var replaced));
        Assert.IsGreaterThan(scrolled.ItemsRevision, replaced.ItemsRevision);
        Assert.AreEqual(host.Presenter.HorizontalOffset, replaced.Offset, 0.01);
        Assert.IsLessThan(3_000d, replaced.Offset);

        host.Panel!.Orientation = Orientation.Vertical;
        host.Layout();
        Assert.IsFalse(host.Items.TryGetStackScrollState(true, out _));
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
    }

    [TestMethod]
    public void ScrollingHorizontallyMovesTheRealizationWindow()
    {
        using var host = new Host(10_000);
        host.Presenter.ScrollTo(20_000, 0); host.Layout();
        Assert.AreEqual(20_000d, host.Presenter.HorizontalOffset, 0.01);
        var start = host.Items.RealizationStart;
        Assert.IsTrue(start > 100, $"Realization starts at {start}.");
        var visible = host.Items.ItemContainers.Where(c => c.LayoutRect.Right > 0 && c.LayoutRect.X < 400).ToArray();
        Assert.IsTrue(visible.Length > 0, "Realized items are placed in the viewport.");
    }

    [TestMethod]
    public void APlainWheelScrollsSidewaysAndScrollIntoViewRevealsAnItem()
    {
        using var host = new Host(1_000);
        host.Scene.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 100, Y = 20, DeltaY = -120 });
        host.Layout();
        Assert.IsTrue(host.Presenter.HorizontalOffset > 0, "A vertical wheel moves a horizontal list.");
        host.Presenter.ScrollIntoView(500); host.Layout();
        var bounds = host.Items.GetItemBounds(500);
        Assert.IsTrue(bounds.X >= host.Presenter.HorizontalOffset - 0.5 && bounds.Right <= host.Presenter.HorizontalOffset + host.Presenter.ViewportWidth + 0.5,
            $"Item 500 at {bounds} is within {host.Presenter.HorizontalOffset} + {host.Presenter.ViewportWidth}.");
    }

    [TestMethod]
    public void WithoutAHeightTheListTakesItsItemsHeight()
    {
        using var host = new Host(100, height: null);
        var height = host.List.LayoutRect.Height;
        Assert.IsTrue(height is > 10 and < 120, $"List height {height} follows its items.");
    }

    [TestMethod]
    public void SwitchingBackToVerticalRestoresTheVerticalList()
    {
        using var host = new Host(1_000, height: 300);
        host.Presenter.ScrollTo(3_000, 0); host.Layout();
        host.Panel!.Orientation = Orientation.Vertical; host.Layout();
        Assert.AreEqual(0d, host.Presenter.HorizontalOffset);
        var first = host.Items.GetItemBounds(0); var second = host.Items.GetItemBounds(1);
        Assert.AreEqual(first.Bottom, second.Y, 0.01, "Stacked along y again.");
        Assert.IsTrue(host.Presenter.ScrollableExtent > 0);
    }

    // Phase 2: keyboard, snap points, touch.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LeftAndRightMoveAlongTheListAndUpDownAreLeftAlone(bool rtl)
    {
        using var host = new Host(1_000);
        if (rtl) { host.List.FlowDirection = DrawingFlowDirection.RightToLeft; host.Layout(); }
        host.Scene.OnGotFocus(EventArgs.Empty); host.List.Focus(); host.List.SelectedIndex = 0;
        var forward = rtl ? Key.Left : Key.Right; var back = rtl ? Key.Right : Key.Left;
        host.Scene.OnKeyDown(new(forward)); host.Scene.OnKeyDown(new(forward));
        Assert.AreEqual(2, host.List.SelectedIndex);
        host.Scene.OnKeyDown(new(back));
        Assert.AreEqual(1, host.List.SelectedIndex);
        var down = new KeyEventArgs(Key.Down); host.List.OnKeyDown(down);
        Assert.AreEqual(1, host.List.SelectedIndex); Assert.IsFalse(down.Handled, "Up/Down belong to the surroundings.");
        host.Scene.OnKeyDown(new(Key.End)); host.Layout();
        Assert.AreEqual(999, host.List.SelectedIndex);
        Assert.IsTrue(host.Presenter.HorizontalOffset > 0, "The selection is scrolled into view.");
    }

    [TestMethod]
    public void SnapPointsRunAlongTheStackingAxis()
    {
        using var host = new Host(100);
        var panel = host.Panel!;
        var horizontal = panel.GetIrregularSnapPoints(Orientation.Horizontal, SnapPointsAlignment.Near);
        Assert.AreEqual(100, horizontal.Count);
        Assert.AreEqual(host.Items.GetItemBounds(3).X, horizontal[3], 0.01, "Item left edges.");
        Assert.AreEqual(0, panel.GetIrregularSnapPoints(Orientation.Vertical, SnapPointsAlignment.Near).Count);

        host.Presenter.HorizontalSnapPointsType = SnapPointsType.MandatorySingle;
        host.Scene.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 100, Y = 20, DeltaY = -120 });
        host.Layout();
        Assert.AreEqual(host.Items.GetItemBounds(1).X, host.Presenter.HorizontalOffset, 0.5, "A wheel step lands on the next item.");
    }

    [TestMethod]
    public void TouchPanningScrollsSideways()
    {
        using var host = new Host(1_000);
        void Touch(PointerPhase phase, double x)
        {
            var args = new PointerEventArgs(phase, PointerDeviceType.Touch) { PointerId = 3, X = x, Y = 20 };
            if (phase == PointerPhase.Pressed) host.Scene.OnPointerPressed(args);
            else if (phase == PointerPhase.Moved) host.Scene.OnPointerMoved(args);
            else host.Scene.OnPointerReleased(args);
        }
        Touch(PointerPhase.Pressed, 300); Touch(PointerPhase.Moved, 250); Touch(PointerPhase.Moved, 150); Touch(PointerPhase.Released, 150);
        host.Layout();
        Assert.IsTrue(host.Presenter.HorizontalOffset > 100, $"Offset {host.Presenter.HorizontalOffset}.");
    }

    // Phase 3: CacheLength.
    [TestMethod]
    [DataRow(Orientation.Vertical)]
    [DataRow(Orientation.Horizontal)]
    public void CacheLengthKeepsItemsAroundTheViewportRealized(Orientation orientation)
    {
        DrawingVirtualizingStackPanel? panel = null;
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 1_000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 20, Height = 20 }),
            ItemsPanel = new DrawingItemsPanelTemplate(() => panel = new DrawingVirtualizingStackPanel { Orientation = orientation }) };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Width = 200, Height = 200, Items = items, ItemExtent = 20 };
        using var scene = new DrawingScene { AnimationsEnabled = false }; scene.Content = viewer; scene.OnLoaded();
        void Layout() { scene.Measure(400, 400); scene.Arrange(new Rect(0, 0, 400, 400)); scene.UpdateLayout(); }
        Layout();
        if (orientation == Orientation.Horizontal) viewer.ScrollTo(4_000, 0); else viewer.ScrollTo(4_000);
        Layout();
        var plain = (Start: items.RealizationStart, items.ItemContainers.Count);
        panel!.CacheLength = 1; Layout();
        var cached = (Start: items.RealizationStart, items.ItemContainers.Count);
        Assert.IsTrue(cached.Count >= plain.Count + 18, $"One viewport (10 items) before and after: {plain} -> {cached}.");
        Assert.IsTrue(cached.Start <= plain.Start - 9, $"The cache starts a viewport earlier: {plain} -> {cached}.");
        panel.CacheLength = 0; Layout();
        Assert.AreEqual(plain.Count, items.ItemContainers.Count);
    }
}
