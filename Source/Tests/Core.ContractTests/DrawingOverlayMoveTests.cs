using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingOverlayMoveTests
{
    [TestMethod]
    [DataRow("release")]
    [DataRow("cancel")]
    [DataRow("lost")]
    [DataRow("disable")]
    public void DragEndKeepsOnlyVisibleOffsetAfterGrowing(string end) => WithDialog((host, popup, _, anchor) =>
    {
        popup.CanMove = true;
        host.Paint();
        var initial = popup.LayoutRect;
        var p = Title(popup);
        Send(host.Scene, PointerPhase.Pressed, p);
        Send(host.Scene, PointerPhase.Moved, p, 1800, 1800);
        if (end != "release") host.Render();
        switch (end)
        {
            case "release": Send(host.Scene, PointerPhase.Released, p, 1800, 1800); break;
            case "cancel": Send(host.Scene, PointerPhase.Cancelled, p); break;
            case "lost": Assert.IsTrue(host.Scene.TryTransferPointerCapture(0, popup, popup.VisualParent!)); break;
            case "disable": popup.CanMove = false; break;
        }
        host.Render();
        var corner = popup.LayoutRect;
        Assert.AreEqual(800d, corner.Right);
        Assert.AreEqual(600d, corner.Bottom);
        host.Resize(1200, 900);
        host.Paint();
        var grown = popup.LayoutRect;
        popup.Close();
        Assert.IsTrue(popup.Show(anchor));
        host.Paint();
        Assert.AreEqual(popup.LayoutRect.Offset(corner.X - initial.X, corner.Y - initial.Y), grown);
    });

    private sealed class CustomDrag() : GestureInteraction<DrawingInteractionContext>(
        new PointerGesture(PointerGestureAction.Drag, modifiers: null, devices: PointerGestureDevices.All))
    {
        public int Moves, Releases;
        protected internal override bool OnPressed(DrawingInteractionContext context, InteractionPointerInput input)
            => Gesture.Matches(input);
        protected internal override bool OnMoved(DrawingInteractionContext context, InteractionPointerInput input)
        { Moves++; return true; }
        protected internal override bool OnReleased(DrawingInteractionContext context, InteractionPointerInput input)
        { Releases++; return true; }
    }

    [TestMethod]
    public void CustomDragGetsCaptureAndCanBeRemoved() => WithDialog((host, popup, _, _) =>
    {
        popup.CanMove = true;
        var custom = new CustomDrag();
        popup.Interactions.Insert(0, custom);
        host.Paint();
        var initial = popup.LayoutRect;
        Drag(host, Title(popup), 55, 50);
        Assert.AreEqual(1, custom.Moves);
        Assert.AreEqual(1, custom.Releases);
        Assert.AreEqual(initial, popup.LayoutRect);
        popup.Interactions.Remove(custom);
        Drag(host, Title(popup), 55, 50);
        Assert.AreEqual(initial.Offset(55, 50), popup.LayoutRect);
    });

    private sealed class SettingsHandler(Window window) : IViewHandler
    {
        public IVirtualView? VirtualView => window;
        public IPlatformView? PlatformView => null;
        public int Queries;
        public void SetVirtualView(IVirtualView view) { }
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (args is not WindowChromeRequest { Action: WindowChromeAction.Settings } settings) return false;
            Queries++;
            settings.DragDistance = 10;
            return true;
        }
    }

    [TestMethod]
    public void MouseReadsWindowThresholdOnceAndStopsOnCancellation() => WithDialog((host, popup, _, _) =>
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var settings = new SettingsHandler(window);
        window.Handler = settings;
        host.Scene.Window = window;
        popup.CanMove = true;
        host.Paint();
        var initial = popup.LayoutRect;
        var start = Title(popup);
        var queries = settings.Queries;
        Send(host.Scene, PointerPhase.Pressed, start);
        Send(host.Scene, PointerPhase.Moved, start, 10, 0);
        host.Render();
        Assert.AreEqual(initial, popup.LayoutRect);
        Send(host.Scene, PointerPhase.Moved, start, 11, 0);
        host.Render();
        Assert.AreEqual(initial.Offset(11, 0), popup.LayoutRect);
        Assert.AreEqual(queries + 1, settings.Queries);
        Send(host.Scene, PointerPhase.Cancelled, start);
        Send(host.Scene, PointerPhase.Moved, start, 45, 0);
        host.Render();
        Assert.AreEqual(initial.Offset(11, 0), popup.LayoutRect);
        host.Scene.Window = null;
    });

    private sealed class Body : DrawingBorder
    {
        internal int Measures;
        protected override Size MeasureOverride(Size available)
        {
            Measures++;
            return base.MeasureOverride(available);
        }
    }

    private static void WithDialog(Action<ThemedSceneHarness, DrawingOverlayPopup, Body, DrawingButton> check,
        bool messageBox = false, bool rtl = false, double scale = 1)
    {
        TestSnapshots.Capture(1200, 900, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing, 800, 600, scale);
            host.Scene.AnimationsEnabled = false;
            using var anchor = new DrawingButton { Content = "Show" };
            host.Scene.Children.Add(anchor);
            host.Paint();
            using var popup = messageBox ? new DrawingOverlayMessageBox() : new DrawingOverlayPopup();
            using var body = new Body { Height = 70 };
            popup.Content = body;
            popup.Title = "Move";
            popup.Width = 320;
            if (rtl) popup.FlowDirection = DrawingFlowDirection.RightToLeft;
            Assert.IsTrue(popup.Show(anchor));
            host.Paint();
            check(host, popup, body, anchor);
        });
    }

    private static IEnumerable<DrawingElement> Tree(IDrawingElement node)
    {
        if (node is DrawingElement item) yield return item;
        if (node is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var descendant in Tree(child)) yield return descendant;
    }

    private static Point Title(DrawingOverlayPopup popup) =>
        ThemedSceneHarness.Center(Tree(popup).Single(DrawingOverlayPopup.GetIsMoveHandle));

    private static void Send(DrawingScene scene, PointerPhase phase, Point p, double x = 0, double y = 0,
        PointerDeviceType device = PointerDeviceType.Mouse)
    {
        var e = new PointerEventArgs(phase, device) { X = p.X + x, Y = p.Y + y, Button = MouseButton.Left };
        if (phase == PointerPhase.Pressed) scene.OnPointerPressed(e);
        else if (phase == PointerPhase.Moved) scene.OnPointerMoved(e);
        else if (phase == PointerPhase.Cancelled) scene.OnPointerCancelled(e);
        else scene.OnPointerReleased(e);
    }

    private static void Drag(ThemedSceneHarness host, Point start, double x, double y)
    {
        Send(host.Scene, PointerPhase.Pressed, start);
        Send(host.Scene, PointerPhase.Moved, start, x, y);
        Send(host.Scene, PointerPhase.Released, start, x, y);
        host.Render();
    }

    [TestMethod]
    public void OptInTitleOnlyAndButtonKeepsItsClick() => WithDialog((host, popup, body, _) =>
    {
        var initial = popup.LayoutRect;
        Assert.IsFalse(popup.CanMove);
        Drag(host, Title(popup), 50, 30);
        Assert.AreEqual(initial, popup.LayoutRect);
        popup.CanMove = true;
        host.Paint();
        Drag(host, ThemedSceneHarness.Center(body), 50, 30);
        Assert.AreEqual(initial, popup.LayoutRect);
        Drag(host, Title(popup), 4, 4);
        Assert.AreEqual(initial, popup.LayoutRect);
        Drag(host, Title(popup), 5, 3);
        Assert.AreEqual(initial.Offset(5, 3), popup.LayoutRect);
        var button = Tree(popup).OfType<DrawingButton>().Single(b => b.Name == "PART_CloseButton");
        Assert.IsNull(DrawingOverlayPopup.MoveOwner(button));
        host.Click(button);
        Assert.IsFalse(popup.IsOpen);
    });

    [TestMethod]
    [DataRow(PointerDeviceType.Touch)]
    [DataRow(PointerDeviceType.Pen)]
    public void ContactThresholdAndEscape(PointerDeviceType device) => WithDialog((host, popup, _, _) =>
    {
        popup.CanMove = true;
        host.Paint();
        var p = Title(popup);
        var initial = popup.LayoutRect;
        Send(host.Scene, PointerPhase.Pressed, p, device: device);
        Send(host.Scene, PointerPhase.Moved, p, 4, 3, device);
        host.Render();
        Assert.AreEqual(initial, popup.LayoutRect);
        Send(host.Scene, PointerPhase.Moved, p, 4, 4, device);
        host.Render();
        Assert.AreEqual(initial.Offset(4, 4), popup.LayoutRect);
        host.Scene.OnKeyDown(new KeyEventArgs(Key.Escape));
        host.Render();
        Assert.IsTrue(popup.IsOpen);
        Assert.AreEqual(initial, popup.LayoutRect);
    }, messageBox: true);

    [TestMethod]
    public void RightToLeftPhysicalMotionAtOneAndAHalfScale() => WithDialog((host, popup, _, _) =>
    {
        popup.CanMove = true;
        host.Paint();
        var initial = popup.LayoutRect;
        Drag(host, Title(popup), 30, 20);
        Assert.AreEqual(initial.Offset(30, 20), popup.LayoutRect);
    }, rtl: true, scale: 1.5);

    [TestMethod]
    public void RegionClampsAndRestoresAndReopenResets() => WithDialog((host, popup, _, anchor) =>
    {
        popup.CanMove = true;
        host.Paint();
        var initial = popup.LayoutRect;
        Drag(host, Title(popup), -900, -900);
        Assert.AreEqual(0d, popup.LayoutRect.Left);
        Assert.AreEqual(0d, popup.LayoutRect.Top);
        Drag(host, Title(popup), 12, 16);
        Assert.AreEqual(12d, popup.LayoutRect.Left);
        Assert.AreEqual(16d, popup.LayoutRect.Top);
        Drag(host, Title(popup), 1800, 1800);
        var end = popup.LayoutRect;
        Assert.AreEqual(800d, end.Right);
        Assert.AreEqual(600d, end.Bottom);
        host.Resize(540, 400); host.Paint();
        Assert.AreEqual(540d, popup.LayoutRect.Right);
        Assert.AreEqual(400d, popup.LayoutRect.Bottom);
        host.Resize(800, 600); host.Paint();
        Assert.AreEqual(end, popup.LayoutRect);
        host.Scene.SetDrawingInputPane(anchor, new Rect(0, 400, 800, 200));
        host.Paint();
        Assert.AreEqual(400d, popup.LayoutRect.Bottom);
        host.Scene.SetDrawingInputPane(anchor, null);
        host.Paint();
        Assert.AreEqual(end, popup.LayoutRect);
        popup.Close();
        Assert.IsTrue(popup.Show(anchor));
        host.Paint();
        Assert.AreEqual(initial, popup.LayoutRect);
    });

    [TestMethod]
    public void TwoHundredMovesCoalesceWithoutMeasuringBody() => WithDialog((host, popup, body, _) =>
    {
        popup.CanMove = true;
        host.Paint();
        var p = Title(popup);
        int placements = 0;
        popup.PlacementChanged += (_, _) => placements++;
        Send(host.Scene, PointerPhase.Pressed, p);
        var measures = body.Measures;
        for (int i = 1; i <= 200; i++) Send(host.Scene, PointerPhase.Moved, p, i, 0);
        host.Render();
        Assert.AreEqual(1, placements);
        Assert.AreEqual(measures, body.Measures);
        var end = popup.LayoutRect;
        popup.CanMove = false;
        Send(host.Scene, PointerPhase.Moved, p, 0, 50);
        host.Render();
        Assert.AreEqual(end, popup.LayoutRect);
    });

    [TestMethod]
    public void FixedOverlaysIgnoreHandles()
    {
        foreach (var overlay in new DrawingOverlayPopup[] { new DrawingDrawer(), new DrawingMessage(), new DrawingNotification(), new DrawingImagePreview() })
        {
            using (overlay)
            {
                overlay.CanMove = true;
                Assert.IsFalse(overlay.UsesMovePlacement);
            }
        }
    }
}
