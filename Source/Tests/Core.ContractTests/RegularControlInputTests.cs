using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RegularControlInputTests
{
    private static PointerEventArgs Mouse(PointerPhase phase, double x, double y, MouseButton button = MouseButton.Left)
        => new(phase, PointerDeviceType.Mouse) { Button = button, X = x, Y = y, PointerId = 14 };

    private sealed class TakePress : Interaction<DrawingInteractionContext>
    {
        internal int Calls;
        protected internal override bool OnPressed(DrawingInteractionContext context, InteractionPointerInput input)
        { Calls++; return true; }
    }

    private sealed class Preview : IDrawingImagePreviewContext
    {
        public bool IsActive => true;
        public ImageSource? Source => null;
        public ImageSource? FallbackSource => null;
        public string? AlternativeText => null;
        public IDrawingImageSourceLoader? SourceLoader => null;
        public double Scale => 5;
        public int Rotation => 0;
        public bool FlipX => false;
        public bool FlipY => false;
        public Point Offset { get; private set; }
        public bool CanMove => true;
        public bool CanWheelZoom => true;
        public bool CanDismissBackdrop => true;
        public void PanTo(Point offset) => Offset = offset;
        public void Zoom(double factor) { }
        public void DismissBackdrop() { }
    }

    [TestMethod, DataRow("thumb"), DataRow("spectrum"), DataRow("gradient"), DataRow("preview"),
        DataRow("slider"), DataRow("range"), DataRow("scrollbar")]
    public void SharedDragsCanBeRemappedReplacedAndCanceled(string kind)
    {
        using DrawingElement control = kind switch
        {
            "spectrum" => new DrawingColorSpectrum(),
            "gradient" => new DrawingColorGradientBar(),
            "preview" => new DrawingImagePreviewPresenter(),
            "slider" => new DrawingSlider { IsMoveToPointEnabled = true },
            "range" => new DrawingSlider { IsRangeEnabled = true, IsMoveToPointEnabled = true },
            "scrollbar" => new DrawingScrollBar { IsMoveToPointEnabled = true },
            _ => new DrawingThumb()
        };
        var preview = new Preview();
        using var lease = (control as DrawingImagePreviewPresenter)?.Attach(preview);
        control.Measure(240, 80);
        control.Arrange(new Rect(0, 0, 240, 80));
        var state = (IDrawingDragCaptureElement)control;
        void Press(MouseButton button = MouseButton.Left)
            => control.OnPointerPressed(Mouse(PointerPhase.Pressed, 120, 40, button));
        control.Interactions.Clear();
        Press();
        Assert.IsFalse(state.IsPointerDragging);
        control.Interactions.Add(new DrawingControlDrag { Gesture = PointerGesture.Parse("RightDrag") });
        Press();
        Assert.IsFalse(state.IsPointerDragging);
        Press(MouseButton.Right);
        Assert.IsTrue(state.IsPointerDragging);
        control.OnPointerReleased(Mouse(PointerPhase.Released, 120, 40));
        Assert.IsTrue(state.IsPointerDragging);
        control.OnPointerMoved(Mouse(PointerPhase.Moved, 135, 40, MouseButton.Right));
        if (kind == "preview") Assert.AreEqual(15d, preview.Offset.X);
        control.OnPointerReleased(Mouse(PointerPhase.Released, 135, 40, MouseButton.Right));
        Assert.IsFalse(state.IsPointerDragging);
        Press(MouseButton.Right);
        Assert.IsTrue(state.IsPointerDragging);
        var take = new TakePress();
        control.Interactions.Insert(0, take);
        Assert.IsFalse(state.IsPointerDragging);
        Press(MouseButton.Right);
        Assert.AreEqual(1, take.Calls);
        Assert.IsFalse(state.IsPointerDragging);
        control.Interactions.Reset();
        Press();
        Assert.IsTrue(state.IsPointerDragging);
        control.OnPointerCancelled();
        Assert.IsFalse(state.IsPointerDragging);
    }

    [TestMethod, DataRow("image"), DataRow("tabs"), DataRow("grid"), DataRow("scroll")]
    public void PresenterWheelBindingsHonorPrimaryAndVeto(string kind)
    {
        (DrawingElement control, RoutedCommand command) = kind switch
        {
            "image" => ((DrawingElement)new DrawingImagePreviewPresenter(), DrawingImagePreviewPresenter.ZoomWheelCommand),
            "tabs" => (new DrawingTabStripPresenter(), DrawingTabStripPresenter.ScrollWheelCommand),
            "grid" => (new DrawingDataGridPresenter(), DrawingDataGridPresenter.ScrollWheelCommand),
            _ => (new DrawingScrollViewer(), DrawingScrollViewer.ScrollWheelCommand)
        };
        using var owner = control;
        var calls = 0;
        var enabled = true;
        owner.CommandBindings.Add(new(command, (_, e) => { calls++; e.Handled = true; }, (_, e) => e.CanExecute = enabled));
        void Wheel(ModifierKeys modifiers = ModifierKeys.None)
        {
            var pointer = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { DeltaY = -60, Modifiers = modifiers };
            owner.TryInvokePointerBinding(PointerGestureAction.Wheel, pointer, owner);
        }
        Wheel();
        owner.InputBindings.Clear();
        Wheel();
        Assert.AreEqual(1, calls);
        owner.InputBindings.Add(new PointerBinding { Gesture = PointerGesture.Parse("Primary+Wheel"), Command = command });
        Wheel();
        Wheel(ModifierKeys.Cmd);
        Assert.AreEqual(2, calls);
        enabled = false;
        Wheel(ModifierKeys.Ctrl);
        Assert.AreEqual(2, calls);
        enabled = true;
        owner.InputBindings.ResetToDefaults();
        Wheel();
        Assert.AreEqual(3, calls);
    }

    [TestMethod]
    public void ColumnDragUsesTheHeaderGestureAndClearsPreviewOnReplacement()
    {
        using var mounted = new Mounted(new[] { new Row() }, 3);
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>()
            .First(h => h.SemanticColumnIndex == 0);
        VerifyHeader(mounted.Scene, header);
    }

    [TestMethod]
    public void TabDragUsesTheHeaderGestureAndCanBeCanceled()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var tabs = new DrawingTabControl { ItemsSource = new ObservableCollection<string> { "Alpha", "Beta", "Gamma" }, IsTabReorderEnabled = true };
        scene.Content = tabs;
        scene.Arrange(new Rect(0, 0, 640, 320));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        var header = tabs.TemplateNameScope!.Find<DrawingTabStripPresenter>("PART_TabStrip")!.Children.OfType<DrawingTabHeader>().First();
        VerifyHeader(scene, header);
    }

    private static void VerifyHeader(DrawingScene scene, DrawingElement header)
    {
        var drag = (IDrawingDragCaptureElement)header;
        var bounds = DrawingSemanticTree.GetBounds(scene, header)!.Value;
        void Start(bool expected)
        {
            scene.OnPointerPressed(Mouse(PointerPhase.Pressed, bounds.X + 20, bounds.Y + 12));
            scene.OnPointerMoved(Mouse(PointerPhase.Moved, bounds.X + 55, bounds.Y + 12));
            Assert.AreEqual(expected, drag.IsPointerDragging);
            header.Interactions.Reset();
            Assert.IsFalse(drag.IsPointerDragging);
            scene.OnPointerReleased(Mouse(PointerPhase.Released, bounds.X + 55, bounds.Y + 12));
        }
        header.Interactions.Clear();
        Start(false);
        header.Interactions.Find<DrawingControlDrag>()!.Gesture = PointerGesture.Parse("Shift+LeftDrag");
        Start(false);
        var take = new TakePress();
        header.Interactions.Insert(0, take);
        Start(false);
        Assert.AreEqual(1, take.Calls);
        Start(true);
    }

    [TestMethod]
    public void FlyoutTriggerRoutesThroughTheAttachedMenusBindings()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var trigger = new DrawingButton { Content = "Open" };
        using var menu = new DrawingMenuFlyout();
        menu.Items.Add(new DrawingMenuItem { Header = "First" });
        scene.Content = trigger;
        scene.Arrange(new Rect(0, 0, 600, 400));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        using var lease = menu.AttachTrigger(trigger, DrawingDropdownTrigger.Hover);
        trigger.Focus();
        menu.InputBindings.Clear();
        scene.OnKeyDown(new(Key.Down));
        Assert.IsFalse(menu.IsOpen);
        menu.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F9, GestureModifiers.Primary), Command = DrawingMenuFlyout.OpenFirstCommand });
        int calls = 0;
        var enabled = false;
        menu.CommandBindings.Add(new(DrawingMenuFlyout.OpenFirstCommand, (_, e) => { calls++; e.Handled = true; }, (_, e) => e.CanExecute = enabled));
        scene.OnKeyDown(new(Key.F9, ModifierKeys.Cmd));
        Assert.AreEqual(0, calls);
        enabled = true;
        scene.OnKeyDown(new(Key.F9, ModifierKeys.Cmd));
        Assert.AreEqual(1, calls);
        Assert.IsFalse(menu.IsOpen);
        menu.CommandBindings.Clear();
        menu.InputBindings.ResetToDefaults();
        scene.OnKeyDown(new(Key.Down));
        Assert.IsTrue(menu.IsOpen);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CompositeSelectorsUseTheLogicalActionAndHonorSelectionVeto(bool segmented)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using DrawingListBox control = segmented ? new DrawingSegmented() : new DrawingRadioGroup();
        control.ItemsSource = new[] { "A", "B", "C" };
        scene.Content = control;
        scene.Arrange(new Rect(0, 0, 480, 120));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(control.Focus());
        control.SelectedIndex = 0;
        var seen = 0;
        var veto = true;
        control.SelectionRequested += (_, e) => { seen++; e.Cancel = veto; };
        control.InputBindings.Clear();
        control.OnKeyDown(new(Key.Right));
        Assert.AreEqual(0, seen);
        var action = segmented ? DrawingSegmented.SegmentMoveRightCommand : DrawingListBox.MoveRightCommand;
        control.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F9, GestureModifiers.Primary), Command = action });
        control.OnKeyDown(new(Key.F9, ModifierKeys.Cmd));
        Assert.AreEqual(1, seen);
        Assert.AreEqual(0, control.SelectedIndex);
        veto = false;
        control.OnKeyDown(new(Key.F9, ModifierKeys.Ctrl));
        Assert.AreEqual(1, control.SelectedIndex);
        control.CommandBindings.Add(new(action, (_, e) => e.Handled = true));
        control.OnKeyDown(new(Key.F9, ModifierKeys.Cmd));
        Assert.AreEqual(1, control.SelectedIndex);
        control.CommandBindings.Clear();
        control.InputBindings.ResetToDefaults();
        control.OnKeyDown(new(Key.Right, ModifierKeys.Cmd));
        Assert.AreEqual(1, control.SelectedIndex);
        control.OnKeyDown(new(Key.Right));
        Assert.AreEqual(2, control.SelectedIndex);
        if (segmented)
        {
            var perpendicular = new KeyEventArgs(Key.Up);
            control.OnKeyDown(perpendicular);
            Assert.IsFalse(perpendicular.Handled);
        }
    }

    [TestMethod]
    public void LocalPreviewAndBreadcrumbActionsHonorCustomKeys()
    {
        Check(new DrawingImageView(), DrawingImageView.ShowPreviewCommand, Key.Space);
        Check(new DrawingBreadcrumbItem(), DrawingBreadcrumbItem.OpenMenuCommand, Key.F4);
        Check(new DrawingOverlayPopup(), DrawingPopup.DismissPopupCommand, Key.Escape);
        static void Check(DrawingElement owner, RoutedCommand action, Key key)
        {
            using var control = owner;
            var enabled = true;
            var calls = 0;
            owner.CommandBindings.Add(new(action, (_, e) => { calls++; e.Handled = true; }, (_, e) => e.CanExecute = enabled));
            owner.InputBindings.Clear();
            owner.OnKeyDown(new(key));
            Assert.AreEqual(0, calls);
            owner.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8, GestureModifiers.Primary), Command = action });
            owner.OnKeyDown(new(Key.F8, ModifierKeys.Cmd));
            Assert.AreEqual(1, calls);
            enabled = false;
            owner.OnKeyDown(new(Key.F8, ModifierKeys.Ctrl));
            Assert.AreEqual(1, calls);
            enabled = true;
            owner.InputBindings.ResetToDefaults();
            owner.OnKeyDown(new(key));
            Assert.AreEqual(2, calls);
        }
    }
}
