using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Drawers can be resized by dragging their inner edge (Ursa <c>CanResize</c>, WPF GridSplitter input).</summary>
[TestClass]
public class DrawingDrawerResizeTests
{
    private sealed class Host : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        private readonly IDisposable _styles;
        internal readonly DrawingButton Anchor = new() { Content = "Open" };
        internal readonly DrawingDrawer Drawer;
        internal Host(DrawerEdge edge, double extent = 300, bool canResize = true)
        {
            _styles = AntDesignStyles.Attach(Scene);
            Scene.Children.Add(Anchor); Scene.Arrange(new Rect(0, 0, 800, 600)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            Drawer = new DrawingDrawer { Edge = edge, Extent = extent, CanResize = canResize, Content = new DrawingButton { Content = "Body" } };
            Assert.IsTrue(Drawer.Show(Anchor));
            Scene.UpdateLayout();
        }
        // Popups are placed by the frame layout and hit testing, not by UpdateLayout alone.
        internal void Settle() { Scene.UpdateLayout(); _ = Scene.HitTest(new Point(1, 1)); }
        internal DrawingDrawerResizeThumb Thumb => Drawer.TemplateNameScope!.Get<DrawingDrawerResizeThumb>("PART_ResizeThumb");
        internal Point ThumbCenter()
        {
            Settle();
            var thumb = Thumb; double x = thumb.LayoutRect.Width / 2, y = thumb.LayoutRect.Height / 2;
            for (IDrawingElement? element = thumb; element is not null && element is not DrawingScene; element = element.VisualParent)
            { x += element.LayoutRect.X; y += element.LayoutRect.Y; }
            return new Point(x, y);
        }
        internal void Press(Point p, PointerDeviceType device = PointerDeviceType.Mouse) =>
            Scene.OnPointerPressed(new(PointerPhase.Pressed, device) { X = p.X, Y = p.Y, PointerId = 1, Button = device == PointerDeviceType.Mouse ? MouseButton.Left : MouseButton.None });
        internal void Move(Point p, PointerDeviceType device = PointerDeviceType.Mouse)
        { Scene.OnPointerMoved(new(PointerPhase.Moved, device) { X = p.X, Y = p.Y, PointerId = 1 }); Settle(); }
        internal void Release(Point p, PointerDeviceType device = PointerDeviceType.Mouse) =>
            Scene.OnPointerReleased(new(PointerPhase.Released, device) { X = p.X, Y = p.Y, PointerId = 1, Button = device == PointerDeviceType.Mouse ? MouseButton.Left : MouseButton.None });
        internal void Drag(double dx, double dy, PointerDeviceType device = PointerDeviceType.Mouse)
        {
            var start = ThumbCenter(); Press(start, device);
            // Several steps: the drawer's origin moves between them for Right and Bottom drawers.
            for (var i = 1; i <= 4; i++) Move(new Point(start.X + dx * i / 4, start.Y + dy * i / 4), device);
            Release(new Point(start.X + dx, start.Y + dy), device); Settle();
        }
        public void Dispose() { Drawer.Dispose(); Anchor.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    [DataRow(DrawerEdge.Right, -60d, 0d, 360d)]
    [DataRow(DrawerEdge.Right, 40d, 0d, 260d)]
    [DataRow(DrawerEdge.Left, 60d, 0d, 360d)]
    [DataRow(DrawerEdge.Bottom, 0d, -50d, 350d)]
    [DataRow(DrawerEdge.Top, 0d, 50d, 350d)]
    public void DraggingTheInnerEdgeFollowsThePointer(DrawerEdge edge, double dx, double dy, double expected)
    {
        using var host = new Host(edge);
        Assert.IsTrue(host.Thumb.IsVisible);
        Assert.AreEqual(edge is DrawerEdge.Left or DrawerEdge.Right ? CursorShape.SizeLeftRight : CursorShape.SizeUpDown, host.Thumb.Cursor);
        host.Drag(dx, dy);
        Assert.AreEqual(expected, host.Drawer.Extent, 0.5);
        var size = edge is DrawerEdge.Left or DrawerEdge.Right ? host.Drawer.LayoutRect.Width : host.Drawer.LayoutRect.Height;
        Assert.AreEqual(expected, size, 0.5, "The arranged drawer follows Extent.");
    }

    [TestMethod]
    public void TouchDragsLikeTheMouse()
    {
        using var host = new Host(DrawerEdge.Right);
        host.Drag(-80, 0, PointerDeviceType.Touch);
        Assert.AreEqual(380d, host.Drawer.Extent, 0.5);
    }

    [TestMethod]
    public void LimitsAndTheViewportBoundTheDrag()
    {
        using var host = new Host(DrawerEdge.Right);
        host.Drawer.MinExtent = 200; host.Drawer.MaxExtent = 450;
        host.Drag(300, 0); Assert.AreEqual(200d, host.Drawer.Extent, 0.5);
        host.Drag(-400, 0); Assert.AreEqual(450d, host.Drawer.Extent, 0.5);
        host.Drawer.MaxExtent = double.PositiveInfinity;
        host.Drag(-700, 0); Assert.AreEqual(800d, host.Drawer.Extent, 0.5, "Without MaxExtent the viewport is the limit.");
    }

    [TestMethod]
    public void ExtentWritesBackThroughATwoWayDefaultBinding()
    {
        using var host = new Host(DrawerEdge.Right);
        var model = new Model { Width = 320 };
        Assert.AreEqual(BindingMode.TwoWay, DrawingDrawer.ExtentProperty.DefaultBindingMode, "Markup bindings write the dragged size back by default.");
        using var binding = new Binding(model, nameof(Model.Width), host.Drawer, DrawingDrawer.ExtentProperty, BindingMode.TwoWay);
        host.Settle();
        Assert.AreEqual(320d, host.Drawer.Extent);
        host.Drag(-30, 0);
        Assert.AreEqual(350d, model.Width, 0.5, "The dragged size writes back to the source.");
        model.Width = 280; Assert.AreEqual(280d, host.Drawer.Extent, "The binding still flows to the drawer after a drag.");
    }

    [TestMethod]
    public void EscapeRestoresAndLostCaptureKeepsTheCurrentSize()
    {
        using var host = new Host(DrawerEdge.Right);
        var start = host.ThumbCenter(); host.Press(start); host.Move(new Point(start.X - 50, start.Y));
        Assert.AreEqual(350d, host.Drawer.Extent, 0.5);
        host.Scene.OnKeyDown(new(Key.Escape));
        Assert.AreEqual(300d, host.Drawer.Extent, 0.5, "Escape cancels the drag and restores the size.");
        Assert.IsTrue(host.Drawer.IsOpen, "Escape during a drag does not close the drawer.");
        Assert.IsFalse(host.Thumb.IsDragging);
        host.Release(new Point(start.X - 50, start.Y));

        start = host.ThumbCenter(); host.Press(start); host.Move(new Point(start.X - 40, start.Y));
        host.Scene.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 1 });
        Assert.AreEqual(340d, host.Drawer.Extent, 0.5, "A lost capture keeps the current size (WPF GridSplitter).");
    }

    [TestMethod]
    [DataRow(DrawerEdge.Right, Key.Left, 310d)]
    [DataRow(DrawerEdge.Right, Key.Right, 290d)]
    [DataRow(DrawerEdge.Left, Key.Right, 310d)]
    [DataRow(DrawerEdge.Bottom, Key.Up, 310d)]
    [DataRow(DrawerEdge.Top, Key.Down, 310d)]
    public void ArrowKeysMoveTheHandleByTheIncrement(DrawerEdge edge, Key key, double expected)
    {
        using var host = new Host(edge);
        host.Thumb.Focus();
        host.Scene.OnKeyDown(new(key));
        Assert.AreEqual(expected, host.Drawer.Extent, 0.5);
        host.Drawer.ResizeKeyboardIncrement = 25;
        host.Scene.OnKeyDown(new(key));
        Assert.AreEqual(expected + (expected - 300) * 2.5, host.Drawer.Extent, 0.5);
    }

    [TestMethod]
    public void AssistiveTechnologySeesAndSetsARange()
    {
        using var host = new Host(DrawerEdge.Right);
        host.Drawer.MinExtent = 200; host.Drawer.MaxExtent = 500;
        var thumb = host.Thumb;
        Assert.AreEqual(DrawingSemanticRole.Slider, thumb.SemanticRole);
        Assert.IsFalse(string.IsNullOrEmpty(thumb.SemanticName));
        var state = thumb.SemanticRangeState;
        Assert.AreEqual((200d, 500d, 300d, 10d), (state.Minimum, state.Maximum, state.Value, state.SmallChange));
        Assert.IsFalse(state.IsReadOnly);
        Assert.IsTrue(thumb.SetSemanticRangeValue(420)); Assert.AreEqual(420d, host.Drawer.Extent);
        Assert.IsTrue(thumb.SetSemanticRangeValue(900)); Assert.AreEqual(500d, host.Drawer.Extent, "Values are clamped to the range.");
        host.Drawer.CanResize = false;
        Assert.IsTrue(thumb.SemanticRangeState.IsReadOnly);
        Assert.IsFalse(thumb.SetSemanticRangeValue(300));
    }

    [TestMethod]
    public void CanResizeIsOffByDefaultAndTogglesWhileOpen()
    {
        using var host = new Host(DrawerEdge.Right, canResize: false);
        Assert.IsFalse(new DrawingDrawer().CanResize);
        Assert.IsFalse(host.Thumb.IsVisible, "The default drawer shows no handle.");
        host.Drawer.CanResize = true; host.Settle();
        Assert.IsTrue(host.Thumb.IsVisible);
        var start = host.ThumbCenter(); host.Press(start); host.Move(new Point(start.X - 30, start.Y));
        host.Drawer.CanResize = false;
        Assert.IsFalse(host.Thumb.IsDragging, "Turning resizing off ends a drag in progress.");
        Assert.AreEqual(330d, host.Drawer.Extent, 0.5);
    }

    [TestMethod]
    public void EdgeChangesMoveTheHandle()
    {
        using var host = new Host(DrawerEdge.Right);
        Assert.AreEqual(HorizontalAlignment.Left, host.Thumb.HorizontalAlignment);
        host.Drawer.Edge = DrawerEdge.Bottom; host.Settle();
        Assert.AreEqual(VerticalAlignment.Top, host.Thumb.VerticalAlignment);
        Assert.AreEqual(CursorShape.SizeUpDown, host.Thumb.Cursor);
        host.Drag(0, -40);
        Assert.AreEqual(340d, host.Drawer.Extent, 0.5);
    }

    [TestMethod]
    public void TemplatesWithoutTheHandleIgnoreCanResize()
    {
        using var drawer = new DrawingDrawer { CanResize = true, Template = new DrawingControlTemplate(_ => new DrawingBorder()) };
        drawer.Measure(300, 300); drawer.Arrange(new Rect(0, 0, 300, 300));
        Assert.IsNull(drawer.TemplateNameScope?.Find<DrawingDrawerResizeThumb>("PART_ResizeThumb"));
        Assert.AreEqual(378d, drawer.Extent);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private double _width;
        public double Width { get => _width; set { if (_width == value) return; _width = value; PropertyChanged?.Invoke(this, new(nameof(Width))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
