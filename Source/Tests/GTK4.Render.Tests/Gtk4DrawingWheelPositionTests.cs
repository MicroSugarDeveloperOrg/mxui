using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;

namespace MicroSugar.Mxui.ContractTests;

// No GTK widget, native module or display is initialized by these tests.
[TestClass]
[DoNotParallelize]
public class Gtk4DrawingWheelPositionTests
{
    [TestMethod]
    public void EnterMoveAndClearUseOnlyTheCurrentWidgetPosition()
    {
        var position = new Gtk4PointerPosition();
        Assert.IsNull(position.Get(200, 100));
        position.Track(17, 23); Assert.AreEqual(new Point(17, 23), position.Get(200, 100));
        position.Track(53, 41); Assert.AreEqual(new Point(53, 41), position.Get(200, 100));
        position.Clear(); Assert.IsNull(position.Get(200, 100));
        position.Track(2, 3); Assert.AreEqual(new Point(2, 3), position.Get(200, 100));
    }

    [TestMethod]
    public void IndependentPointerCachesAndExplicitClearDoNotBorrowAnotherWidgetsPosition()
    {
        var oldLease = new Gtk4PointerPosition(); var newLease = new Gtk4PointerPosition();
        oldLease.Track(17, 23);
        Assert.IsNull(newLease.Get(200, 100));
        oldLease.Clear(); Assert.IsNull(oldLease.Get(200, 100));
    }

    [TestMethod]
    public void InvalidAndOutOfAllocationPositionsAreNotUsed()
    {
        var position = new Gtk4PointerPosition();
        foreach (var point in new[] { new Point(-1, 0), new Point(200, 10), new Point(10, 100),
            new Point(double.NaN, 0), new Point(0, double.PositiveInfinity) })
        { position.Track(point.X, point.Y); Assert.IsNull(position.Get(200, 100)); }
        position.Track(100, 50);
        Assert.IsNull(position.Get(90, 40));
        Assert.IsNull(position.Get(0, 0));
    }

    [TestMethod]
    [DataRow(1d, false)] [DataRow(1.5d, false)] [DataRow(1.5d, true)]
    public void CurrentDpiConvertsPositionOnceAndPreservesScrollUnits(double factor, bool surfaceUnits)
    {
        var position = new Gtk4PointerPosition(); position.Track(60, 30);
        var pointer = GtkScrollInput.CreateAtPosition(position.Get(300, 150), 1, 2, surfaceUnits, factor, 123);
        Assert.AreEqual(60 / factor, pointer.X); Assert.AreEqual(30 / factor, pointer.Y);
        Assert.AreEqual(surfaceUnits, pointer.IsPreciseWheel);
        Assert.AreEqual(surfaceUnits ? -1 / factor : -120, pointer.DeltaX);
        Assert.AreEqual(surfaceUnits ? -2 / factor : -240, pointer.DeltaY);
        Assert.AreEqual(123d, pointer.Timestamp); Assert.IsFalse(pointer.Handled);
    }

    [TestMethod]
    public void PositionIsReconvertedAfterDpiChangeRatherThanCachingDip()
    {
        var position = new Gtk4PointerPosition(); position.Track(60, 30);
        var first = GtkScrollInput.CreateAtPosition(position.Get(300, 150), 0, 1, false, 1.5);
        var second = GtkScrollInput.CreateAtPosition(position.Get(300, 150), 0, 1, false, 1);
        Assert.AreEqual(40d, first.X); Assert.AreEqual(60d, second.X);
    }

    [TestMethod]
    public void UnknownPositionDoesNotFabricateOriginOrConsumeWheel()
    {
        var pointer = GtkScrollInput.CreateAtPosition(null, 0, 1, false, 1);
        Assert.IsNull(pointer.X); Assert.IsNull(pointer.Y); Assert.IsFalse(pointer.Handled);
        using var scene = new DrawingScene(null); scene.OnPointerWheelChanged(pointer);
        Assert.IsFalse(pointer.Handled);
    }

    [TestMethod]
    public void WheelPreservesModifiersAndCtrlScrollsHorizontalOnly()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { MinWidth = 600, Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        var modifiers = Input.ModifierKeys.Ctrl | Input.ModifierKeys.Alt;
        var pointer = GtkScrollInput.CreateAtPosition(new Point(40, 40), 0, 1, false, 1, modifiers: modifiers);
        Assert.AreEqual(modifiers, pointer.Modifiers);
        scene.OnPointerWheelChanged(pointer);
        Assert.IsTrue(pointer.Handled); Assert.AreEqual(120d, viewer.HorizontalOffset); Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    [TestMethod]
    [DataRow(1d)] [DataRow(1.5d)]
    public void WidgetPositionDrivesDrawingViewportAndReturnsItsActualConsumption(double factor)
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content };
        scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        var position = new Gtk4PointerPosition(); position.Track(40 * factor, 40 * factor);
        var pointer = GtkScrollInput.CreateAtPosition(position.Get(200 * factor, 100 * factor), 0, 1, false, factor);
        scene.OnPointerWheelChanged(pointer);
        Assert.AreEqual(120d, viewer.VerticalOffset); Assert.IsTrue(pointer.Handled);
        viewer.ScrollTo(viewer.ScrollableExtent);
        var edge = GtkScrollInput.CreateAtPosition(position.Get(200 * factor, 100 * factor), 0, 1, false, factor);
        scene.OnPointerWheelChanged(edge); Assert.IsFalse(edge.Handled);
    }

    [TestMethod]
    [DataRow(1d)] [DataRow(1.5d)]
    public void WidgetPositionDrivesTheListBoxPresenterWithoutNativeScrolling(double factor)
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemExtent = 32, Height = 96 };
        scene.Children.Add(list); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 210, 96)); list.Measure(210, 96); list.Arrange(new Rect(0, 0, 210, 96));
        var presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        var position = new Gtk4PointerPosition(); position.Track(40 * factor, 40 * factor);
        var pointer = GtkScrollInput.CreateAtPosition(position.Get(210 * factor, 96 * factor), 0, 1, false, factor);
        scene.OnPointerWheelChanged(pointer);
        Assert.AreEqual(120d, presenter.VerticalOffset); Assert.IsTrue(pointer.Handled);
        Assert.IsTrue(presenter.Items!.ItemContainers.Count < 10);
    }
}
