using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridScrollBarChromeTests
{
    private static DrawingScrollBarPresenter Chrome(DrawingScrollBar bar) => bar.TemplateNameScope!.Get<DrawingScrollBarPresenter>("PART_Chrome");
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;
    private static DrawingDataGrid Grid(int count = 100, double columnWidth = 300)
    {
        var grid = new DrawingDataGrid { Width = 240, Height = 200, ItemsSource = Enumerable.Range(0, count).ToArray() };
        for (var i = 0; i < 2; i++) grid.Columns.Add(new DrawingDataGridTextColumn
        { Header = "Column " + i, Width = GridLength.Pixels(columnWidth), Binding = new DrawingDataGridValueAccessor<int, string>(value => value.ToString()) });
        return grid;
    }
    private static void Mount(DrawingScene scene, DrawingDataGrid grid)
    { scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Children.Add(grid); scene.Arrange(new Rect(0, 0, 400, 300)); grid.Arrange(new Rect(20, 20, 240, 200)); grid.UpdateLayout(); }
    private static Point Position(IDrawingElement element, double x, double y)
    { for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new Point(x, y); }
    private static PointerEventArgs Mouse(PointerPhase phase, Point point) => new(phase, PointerDeviceType.Mouse)
    { X = point.X, Y = point.Y, PointerId = 45, Button = MouseButton.Left };
    private static void Move(DrawingScene scene, Point point) => scene.OnPointerMoved(Mouse(PointerPhase.Moved, point));
    private static void Settle(DrawingScene scene) => scene.Animations.Tick(TimeSpan.FromMilliseconds(200));

    [TestMethod]
    public void DataGridViewportRevealsBothIndicatorsAndOnlyHoveredBarExpandsWithoutRelayout()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(); Mount(scene, grid);
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var vertical = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        var horizontal = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
        var bounds = part.LayoutRect; var rows = grid.RealizedRowCount; var maxX = horizontal.Maximum; var maxY = vertical.Maximum;
        Assert.IsTrue(vertical.IsEnabled); Assert.IsTrue(horizontal.IsEnabled);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(vertical).DisplayMode); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(horizontal).DisplayMode);
        Move(scene, Position(part, 40, 80)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(vertical).DisplayMode); Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(horizontal).DisplayMode);
        Move(scene, Position(vertical, vertical.LayoutRect.Width / 2, vertical.LayoutRect.Height / 2)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(vertical).DisplayMode); Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(horizontal).DisplayMode);
        Move(scene, Position(horizontal, horizontal.LayoutRect.Width / 2, horizontal.LayoutRect.Height / 2)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(vertical).DisplayMode); Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(horizontal).DisplayMode);
        Move(scene, new Point(350, 250)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(vertical).DisplayMode); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(horizontal).DisplayMode);
        Assert.AreEqual(bounds, part.LayoutRect); Assert.AreEqual(rows, grid.RealizedRowCount);
        Assert.AreEqual(maxX, horizontal.Maximum); Assert.AreEqual(maxY, vertical.Maximum);
        Assert.AreEqual(0d, part.HorizontalOffset); Assert.AreEqual(0d, part.VerticalOffset);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void DataGridArrowClickScrollsAndMouseExitHidesDespitePriorFocus(bool horizontalAxis)
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(); Mount(scene, grid);
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var bar = grid.TemplateNameScope.Get<DrawingScrollBar>(horizontalAxis ? "PART_HorizontalScrollBar" : "PART_VerticalScrollBar");
        Move(scene, Position(bar, bar.LayoutRect.Width / 2, bar.LayoutRect.Height / 2));
        var arrow = bar.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton");
        var point = Position(arrow, arrow.LayoutRect.Width / 2, arrow.LayoutRect.Height / 2);
        Assert.IsTrue(arrow.LayoutRect.Width > 0 && arrow.LayoutRect.Height > 0, "The arrow must fill its end-button slot despite the ordinary button theme's alignment.");
        Assert.AreSame(arrow, scene.HitTest(point));
        Move(scene, point); scene.OnPointerPressed(Mouse(PointerPhase.Pressed, point)); scene.OnPointerReleased(Mouse(PointerPhase.Released, point));
        Assert.AreEqual(bar.SmallChange, horizontalAxis ? part.HorizontalOffset : part.VerticalOffset);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(bar).DisplayMode);
        Move(scene, Position(part, 40, 80)); Settle(scene); Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        scene.OnPointerExited(); Settle(scene); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode); Assert.AreEqual(0d, Chrome(bar).Opacity);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void GridWheelShortcutChangesScrollFunctionWithoutChangingChromeOwnership()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(); Mount(scene, grid);
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var point = Position(part, 40, 80);
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
        { X = point.X, Y = point.Y, DeltaY = -120, Modifiers = ModifierKeys.Ctrl });
        Assert.AreEqual(120d, part.HorizontalOffset); Assert.AreEqual(0d, part.VerticalOffset);
        var bar = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
        Assert.AreEqual(part.HorizontalOffset, bar.Value);
    }

    [TestMethod]
    public void GridHeaderAndHandledCellMotionUseSharedHoverPolicy()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(); Mount(scene, grid);
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var bar = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        var cell = part.RealizedRows.First().RealizedCells.First();
        using var handler = DrawingTree.AddHandler(cell, DrawingInputRoutedEvents.PointerMoved, (_, e) => e.Handled = true);
        Move(scene, Position(part, 40, 10)); Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        Move(scene, Position(cell, 10, 10)); Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        Move(scene, new Point(350, 250)); Settle(scene); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
    }

    [TestMethod]
    public void NoOverflowAndExplicitAlwaysVisibleBarsKeepTheirOwnPolicies()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(1, 50); Mount(scene, grid);
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var horizontal = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
        var vertical = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        Move(scene, Position(part, 40, 50)); Settle(scene);
        Assert.IsFalse(horizontal.IsEnabled); Assert.IsFalse(vertical.IsEnabled);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(horizontal).DisplayMode); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(vertical).DisplayMode);
        horizontal.AutoHide = false; Move(scene, new Point(350, 250)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(horizontal).DisplayMode); Assert.AreEqual(1d, Chrome(horizontal).Opacity);
    }

    [TestMethod]
    public void GridUnloadingSuspendsChromeWhileRetemplatingRetiresItAndAllowsReuse()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(); Mount(scene, grid);
        var bar = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        Move(scene, Position(bar, 6, 50)); scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        // Temporary unmount retains the presentation for reuse, but must release
        // input/animation state. Explicit template replacement retires the parts.
        var retired = Chrome(bar);
        scene.Children.Remove(grid); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        Assert.IsFalse(grid.IsDisposed); Assert.IsFalse(bar.IsDisposed); Assert.IsFalse(retired.IsDisposed);
        Assert.IsNull(retired.VisualRoot); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, retired.DisplayMode);
        Move(scene, new Point(350, 250)); scene.Children.Add(grid); grid.Arrange(new Rect(20, 20, 240, 200)); grid.UpdateLayout();
        bar = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        Assert.AreSame(retired, Chrome(bar));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
        Assert.IsTrue(AntDesignStyles.CreateResources().TryFindResource(typeof(DrawingDataGrid), out var theme));
        grid.Template = ((DrawingControlTheme)theme!).Template;
        grid.ApplyTemplate(); grid.UpdateLayout();
        var replacement = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_VerticalScrollBar");
        Assert.IsTrue(bar.IsDisposed); Assert.IsTrue(retired.IsDisposed); Assert.AreNotSame(bar, replacement);
        Move(scene, Position(replacement, 6, 50)); Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(replacement).DisplayMode);
        grid.Dispose(); Assert.IsTrue(replacement.IsDisposed); Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }
}
