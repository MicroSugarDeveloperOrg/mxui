using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowLayoutFeatureContractTests
{
    [TestInitialize]
    public void InitializeApplication() => TestAppContext.EnsureInitialized();
    [TestMethod]
    public void SnapshotPreservesWindowAndKeyboardGeometryAndCopiesFeatures()
    {
        var content = new Rect(20, 30, 800, 600);
        var leftKeyboard = new Rect(20, 510, 250, 100);
        var rightKeyboard = new Rect(570, 520, 250, 110);
        var vertical = new WindowLayoutFeature(new Rect(420, 10, 0, 630), WindowDivisionAxis.Vertical,
            Posture: WindowFoldPosture.HalfOpened);
        WindowLayoutFeature[] source = [vertical];
        var snapshot = new WindowEnvironmentSnapshot(contentBounds: content, isInputPaneVisible: true)
            .WithInputPaneOcclusions([leftKeyboard, rightKeyboard]).WithLayoutFeatures(source);
        source[0] = default;
        Assert.AreEqual(vertical, snapshot.LayoutFeatures![0]);
        var viewport = new Rect(0, 0, 800, 600);
        Assert.AreEqual(new Rect(400, 0, 400, 600), snapshot.GetUsableContentRegion(viewport, new Point(720, 150)));
        Assert.AreEqual(new Rect(0, 0, 400, 600), snapshot.GetUsableContentRegion(viewport, new Point(100, 150)));
        Assert.AreEqual(snapshot, snapshot.WithLayoutFeatures([vertical]));
        Assert.AreEqual(snapshot.GetHashCode(), snapshot.WithLayoutFeatures([vertical]).GetHashCode());
        Assert.AreNotEqual(WindowEnvironmentSnapshot.Unknown, WindowEnvironmentSnapshot.Unknown.WithLayoutFeatures([]));
        Assert.AreEqual(vertical, snapshot.WithContentBounds(new Rect(30, 40, 800, 580)).LayoutFeatures![0]);
        Assert.AreEqual(vertical, snapshot.WithInputPaneOcclusions([leftKeyboard]).LayoutFeatures![0]);
        Assert.AreEqual(rightKeyboard, snapshot.GetInputPaneOcclusion(1));
        Assert.AreEqual(viewport, snapshot.WithLayoutFeatures([]).GetUsableContentRegion(viewport));
    }

    [TestMethod]
    public void PassiveFoldKeepsFullWidthAndOcclusionsAvoidOnlyReservedSpace()
    {
        var viewport = new Rect(0, 0, 800, 600);
        var source = new WindowEnvironmentSnapshot(contentBounds: viewport);
        var passive = new WindowLayoutFeature(new Rect(390, 0, 20, 600), Posture: WindowFoldPosture.Flat);
        var camera = new WindowLayoutFeature(new Rect(760, 0, 40, 50), IsOccluding: true);
        var hinge = new WindowLayoutFeature(new Rect(0, 290, 800, 20), WindowDivisionAxis.Horizontal, true);
        Assert.AreEqual(viewport, source.WithLayoutFeatures([passive]).GetUsableContentRegion(viewport));
        Assert.AreEqual(new Rect(0, 0, 760, 600), source.WithLayoutFeatures([camera]).GetUsableContentRegion(viewport, new Point(10, 10)));
        Assert.AreEqual(new Rect(0, 310, 800, 290), source.WithLayoutFeatures([hinge, camera])
            .GetUsableContentRegion(viewport, new Point(770, 490)));
        Assert.AreEqual(Rect.Zero, source.WithLayoutFeatures([new(viewport, IsOccluding: true)]).GetUsableContentRegion(viewport));
    }

    [TestMethod]
    public void FoldMovesSameContentAndOpenPopupAndRetainsEditorFocusSelectionAndDraft()
    {
        using var window = new Window();
        var handler = new EnvironmentHandler(window);
        using var scene = new DrawingScene(null) { Window = window, NativeContentOrigin = new Point(10, 20), AvoidWindowLayoutFeatures = true };
        using var styles = AntDesignStyles.Attach(scene);
        var editor = new DrawingTextBox
        {
            Width = 140, Height = 40, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top
        };
        var panel = new DrawingBorder { Child = editor };
        scene.Content = panel;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);

        var windowBounds = new Rect(0, 0, 850, 660);
        var contentBounds = new Rect(20, 30, 820, 620);
        var full = new WindowEnvironmentSnapshot(windowBounds, contentBounds, visibleBounds: windowBounds);
        var vertical = new WindowLayoutFeature(new Rect(420, 0, 20, 650), WindowDivisionAxis.Vertical, true);
        var horizontal = new WindowLayoutFeature(new Rect(0, 340, 850, 20), WindowDivisionAxis.Horizontal, true, WindowFoldPosture.HalfOpened);
        var popup = new DrawingPopup
        {
            PlacementTarget = editor, MatchTargetWidth = false, TakesFocusFromNativeControl = false,
            Content = new DrawingBorder { Width = 200, Height = 60 }
        };
        editor.LogicalOnlyChildren.Add(popup);
        void Layout()
        {
            scene.Measure(800, 600);
            scene.Arrange(new Rect(0, 0, 800, 600));
            scene.UpdateLayout();
            scene.HitTest(new Point(1, 1));
        }

        handler.Publish(full);
        Layout();
        editor.Focus();
        scene.OnTextInput(new TextInputEventArgs("draft"));
        editor.SelectionStart = 1; editor.SelectionEnd = 4;
        popup.IsOpen = true;
        Layout();
        Assert.AreSame(editor, scene.FocusedElement);

        handler.Publish(full.WithLayoutFeatures([vertical]));
        Layout();
        var rightPane = new Rect(410, 0, 390, 600);
        Assert.AreEqual(rightPane, panel.LayoutRect);
        Assert.AreEqual(390d, Adaptive.GetViewportWidth(panel));
        Assert.IsTrue(popup.LayoutRect.Left >= rightPane.Left && popup.LayoutRect.Right <= rightPane.Right);
        Assert.IsTrue(popup.IsOpen);

        var tabletop = full.WithLayoutFeatures([horizontal]);
        Assert.IsTrue(tabletop.IsHorizontallyHalfOpened);
        handler.Publish(tabletop);
        Layout();
        Assert.AreEqual(new Rect(0, 0, 800, 290), panel.LayoutRect);
        Assert.IsTrue(popup.LayoutRect.Bottom <= panel.LayoutRect.Bottom);
        var keyboard = new Rect(20, 140, 820, 510);
        handler.Publish(new WindowEnvironmentSnapshot(windowBounds, contentBounds, visibleBounds: windowBounds,
            inputPaneOcclusion: keyboard, isInputPaneVisible: true).WithLayoutFeatures([horizontal]));
        Layout();
        Assert.IsTrue(popup.LayoutRect.Bottom <= 90);
        DrawingPopup.SetDockToViewportBottom(editor, true);
        Layout();
        Assert.AreEqual(90d, popup.LayoutRect.Bottom);
        handler.Publish(tabletop);
        Layout();
        Assert.AreEqual(panel.LayoutRect.Bottom, popup.LayoutRect.Bottom);
        Assert.IsTrue(popup.IsOpen);
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.AreEqual("draft", editor.Text);
        Assert.AreEqual("raf", editor.SelectedText);

        handler.Publish(full.WithLayoutFeatures([]));
        Layout();
        Assert.AreEqual(new Rect(0, 0, 800, 600), panel.LayoutRect);
        Assert.IsNull(Adaptive.GetViewportWidth(panel));
        Assert.AreEqual(600d, popup.LayoutRect.Bottom);
        Assert.AreSame(editor, scene.FocusedElement);
        scene.OnTextInput(new TextInputEventArgs("new"));
        Assert.AreEqual("dnewt", editor.Text);
    }

    [TestMethod]
    public void UIKitDivisionReservesItsMarginsWithoutBecomingAnOcclusion()
    {
        var viewport = new Rect(0, 0, 820, 600);
        var division = new WindowLayoutFeature(new Rect(393, 0, 34, 600), WindowDivisionAxis.Vertical) { ReserveDivisionBounds = true };
        var snapshot = new WindowEnvironmentSnapshot(contentBounds: viewport).WithLayoutFeatures([division]);
        Assert.IsFalse(snapshot.LayoutFeatures![0].IsOccluding);
        Assert.AreEqual(new Rect(427, 0, 393, 600), snapshot.GetUsableContentRegion(viewport, new Point(600, 400)));
        Assert.AreEqual(viewport, snapshot.WithLayoutFeatures([]).GetUsableContentRegion(viewport));
    }

    internal sealed class EnvironmentHandler : IViewHandler
    {
        private WindowEnvironmentSnapshot _snapshot;
        internal EnvironmentHandler(Window window) { VirtualView = window; window.Handler = this; }
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) { VirtualView = view; view.Handler = this; }
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (command != WindowEnvironmentRequest.Command || args is not WindowEnvironmentRequest request) return false;
            request.SetResult(_snapshot);
            return true;
        }
        internal void Publish(WindowEnvironmentSnapshot snapshot)
        {
            _snapshot = snapshot;
            ((IWindow)VirtualView!).InvalidateWindowEnvironment();
        }
    }
}
