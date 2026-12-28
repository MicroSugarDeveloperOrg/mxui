using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingInputRoutedEventContractTests
{
    private static PointerEventArgs Pointer(PointerPhase phase, double x, double y, int id = 1,
        MouseButton button = MouseButton.Left)
        => new(phase, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = id, Button = button };

    [TestMethod]
    public void PointerPressBubblesWithOriginalSourceAndPerAncestorCoordinatesWithoutDuplicateClick()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 200, 100));
        using var panel = new DrawingPanel();
        panel.Arrange(new Rect(30, 10, 100, 60));
        scene.Children.Add(panel);
        using var button = new DrawingButton();
        button.Arrange(new Rect(10, 5, 60, 30));
        panel.Children.Add(button);
        scene.OnLoaded(); // A host mounts the root before it publishes native pointer input.
        var calls = new List<string>();
        var legacyPresses = 0;
        var clicks = 0;
        button.PointerPressed += (_, _) => legacyPresses++;
        button.Click += (_, _) => clicks++;
        using var childHandler = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerPressed,
            (_, args) =>
            {
                Assert.AreSame(button, args.OriginalSource);
                Assert.AreSame(button, args.Source);
                Assert.AreEqual(new Point(5, 5), args.GetPosition(button));
                calls.Add("button");
            });
        using var panelHandler = DrawingTree.AddHandler(panel, DrawingInputRoutedEvents.PointerPressed,
            (sender, args) =>
            {
                Assert.AreSame(panel, sender);
                Assert.AreSame(button, args.Source);
                Assert.AreEqual(new Point(15, 10), args.GetPosition(panel));
                calls.Add("panel");
            });
        using var layerHandler = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerPressed,
            (_, args) =>
            {
                Assert.AreEqual(new Point(45, 20), args.GetPosition(scene));
                calls.Add("scene");
            });

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 45, 20));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 45, 20));

        CollectionAssert.AreEqual(new[] { "button", "panel", "scene" }, calls);
        Assert.AreEqual(1, legacyPresses);
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public void KeyHandlingBridgesToPlatformAndHandledEventsTooReceivesConsumedKey()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 200, 100));
        using var button = new DrawingButton();
        button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(button);
        scene.OnGotFocus(EventArgs.Empty);
        var calls = new List<string>();
        using var regular = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.KeyDown,
            (_, _) => calls.Add("regular"));
        using var handled = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.KeyDown,
            (_, args) =>
            {
                Assert.AreSame(button, args.OriginalSource);
                Assert.AreSame(scene, args.Source);
                calls.Add("handled-too");
            }, handledEventsToo: true);

        var space = new KeyEventArgs(Key.Space);
        scene.OnKeyDown(space);

        Assert.IsTrue(space.Handled);
        CollectionAssert.AreEqual(new[] { "handled-too" }, calls);
        scene.OnKeyUp(new KeyEventArgs(Key.Space));
    }

    [TestMethod]
    public void RoutedKeyHandlerCanMarkUnconsumedKeyHandledForNativeBridge()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 200, 100));
        using var button = new DrawingButton();
        button.Arrange(new Rect(0, 0, 80, 40));
        scene.Children.Add(button);
        scene.OnGotFocus(EventArgs.Empty);
        using var handler = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.KeyDown,
            (_, args) => args.Handled = true);

        var key = new KeyEventArgs(Key.A);
        scene.OnKeyDown(key);

        Assert.IsTrue(key.Handled);
    }

    [TestMethod]
    public void ReleaseOutsideRoutesToCapturedLeafBeforeCaptureLost()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 200, 100));
        using var button = new DrawingButton();
        button.Arrange(new Rect(0, 0, 50, 40));
        scene.Children.Add(button);
        scene.OnLoaded();
        var moved = 0;
        var releaseOrder = new List<string>();
        using var moveHandler = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerMoved,
            (_, args) => { Assert.AreSame(button, args.OriginalSource); moved++; });
        using var cancelHandler = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerCancelled,
            (_, _) => releaseOrder.Add("cancel"));
        using var releaseHandler = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerReleased, (_, args) =>
        {
            Assert.AreSame(button, args.OriginalSource);
            Assert.AreSame(button, args.Source);
            Assert.AreSame(button, scene.GetCapturedElement(args.Pointer.PointerId));
            releaseOrder.Add("release");
        });
        using var captureLost = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerCaptureLost,
            (_, _) => releaseOrder.Add("lost"));

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10, 10));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 100, 10));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 100, 10));

        Assert.AreEqual(1, moved);
        CollectionAssert.AreEqual(new[] { "release", "lost" }, releaseOrder);
        Assert.IsNull(scene.CapturedElement);
    }

    [TestMethod]
    public void PressAndCaptureStartAtTheDeepestHitWhileDefaultControlReceivesOnePress()
    {
        using var scene = new DrawingScene();
        using var owner = new PointerOwnerPanel();
        using var leaf = new HitLeaf();
        scene.Children.Add(owner);
        owner.Children.Add(leaf);
        scene.Arrange(new Rect(0, 0, 200, 100));
        owner.Arrange(new Rect(20, 10, 80, 40));
        leaf.Arrange(new Rect(3, 4, 10, 10));
        scene.OnLoaded();

        var presses = 0;
        using var routed = DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerPressed, (sender, args) =>
        {
            Assert.AreSame(owner, sender);
            Assert.AreSame(leaf, args.Source);
            Assert.AreSame(leaf, args.OriginalSource);
            Assert.AreEqual(new Point(5, 6), args.GetPosition(owner));
            presses++;
        });
        var defaults = 0;
        owner.PointerPressed += (_, args) =>
        {
            Assert.AreEqual(5d, args.X);
            Assert.AreEqual(6d, args.Y);
            defaults++;
        };

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 25, 16));
        Assert.AreSame(leaf, scene.GetCapturedElement(1));
        Assert.AreEqual(1, presses);
        Assert.AreEqual(1, defaults);

        var cancelled = new List<string>();
        using var cancel = DrawingTree.AddHandler(leaf, DrawingInputRoutedEvents.PointerCancelled,
            (_, _) => cancelled.Add("cancel"));
        using var lost = DrawingTree.AddHandler(leaf, DrawingInputRoutedEvents.PointerCaptureLost,
            (_, _) => cancelled.Add("lost"));
        scene.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 1 });
        CollectionAssert.AreEqual(new[] { "cancel", "lost" }, cancelled);
    }

    [TestMethod]
    public void HoverLeavesThenEntersAffectedElementsFromLeafToAncestor()
    {
        using var scene = new DrawingScene();
        using var root = new DrawingPanel();
        using var left = new DrawingPanel();
        using var right = new DrawingPanel();
        using var first = new HitLeaf();
        using var second = new HitLeaf();
        scene.Children.Add(root);
        root.Children.Add(left);
        root.Children.Add(right);
        left.Children.Add(first);
        right.Children.Add(second);
        scene.Arrange(new Rect(0, 0, 200, 100));
        root.Arrange(new Rect(0, 0, 200, 100));
        left.Arrange(new Rect(0, 0, 80, 100));
        right.Arrange(new Rect(100, 0, 80, 100));
        first.Arrange(new Rect(8, 8, 30, 30));
        second.Arrange(new Rect(8, 8, 30, 30));
        scene.OnLoaded();

        var calls = new List<string>();
        IDisposable Observe(IDrawingElement element, string name)
        {
            var entered = DrawingTree.AddHandler(element, DrawingInputRoutedEvents.PointerEntered, (_, args) =>
            {
                Assert.AreSame(element, args.Source);
                calls.Add("+" + name);
            });
            var exited = DrawingTree.AddHandler(element, DrawingInputRoutedEvents.PointerExited, (_, args) =>
            {
                Assert.AreSame(element, args.Source);
                calls.Add("-" + name);
            });
            return new HoverHandlers(entered, exited);
        }

        using var sceneEvents = Observe(scene, "scene");
        using var rootEvents = Observe(root, "root");
        using var leftEvents = Observe(left, "left");
        using var rightEvents = Observe(right, "right");
        using var firstEvents = Observe(first, "first");
        using var secondEvents = Observe(second, "second");
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 10, 10, button: MouseButton.None));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 110, 10, button: MouseButton.None));
        scene.OnPointerExited(Pointer(PointerPhase.Exited, 210, 10, button: MouseButton.None));

        CollectionAssert.AreEqual(new[] { "+first", "+left", "+root", "+scene", "-first", "-left", "+second", "+right",
            "-second", "-right", "-root", "-scene" }, calls);
    }

    [TestMethod]
    [DataRow(MouseButton.Left, MouseButton.Right)]
    [DataRow(MouseButton.Right, MouseButton.Left)]
    public void MouseKeepsCaptureUntilTheLastPressedButtonIsReleased(MouseButton first, MouseButton second)
    {
        using var scene = new DrawingScene();
        using var leaf = new HitLeaf();
        scene.Children.Add(leaf);
        scene.Arrange(new Rect(0, 0, 200, 100));
        leaf.Arrange(new Rect(0, 0, 50, 40));
        scene.OnLoaded();
        var previewed = new List<MouseButton>();
        var released = new List<MouseButton>();
        using var preview = DrawingTree.AddHandler(leaf, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            Assert.AreSame(leaf, args.OriginalSource);
            previewed.Add(args.Pointer.Button);
        }, routes: DrawingRoutingStrategy.Tunnel);
        using var release = DrawingTree.AddHandler(leaf, DrawingInputRoutedEvents.PointerReleased,
            (_, args) => released.Add(args.Pointer.Button));

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10, 10, button: first));
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 100, 10, button: second));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 100, 10, button: first));
        Assert.AreSame(leaf, scene.GetCapturedElement(1));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 100, 10, button: second));
        Assert.IsNull(scene.GetCapturedElement(1));
        CollectionAssert.AreEqual(new[] { first, second }, previewed);
        CollectionAssert.AreEqual(new[] { first, second }, released);
    }

    [TestMethod]
    public void SliderRetainsPrimaryDragAcrossSecondaryRelease()
    {
        using var scene = new DrawingScene();
        using var slider = new DrawingSlider { Maximum = 100, IsMoveToPointEnabled = true };
        scene.Children.Add(slider);
        scene.Arrange(new Rect(0, 0, 200, 100));
        slider.Arrange(new Rect(0, 0, 200, 45));
        scene.OnLoaded();
        var releases = new List<MouseButton>();
        slider.PointerReleased += (_, args) => releases.Add(args.Button);

        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 25, 20));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 75, 20));
        var intermediateValue = slider.Value;
        Assert.IsTrue(slider.IsDragging);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 75, 20, button: MouseButton.Right));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 75, 20, button: MouseButton.Right));
        Assert.IsTrue(slider.IsDragging, "Releasing another button cannot finish the primary drag.");
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 150, 20));
        Assert.IsTrue(slider.Value > intermediateValue);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 150, 20));
        Assert.IsFalse(slider.IsDragging);
        CollectionAssert.AreEqual(new[] { MouseButton.Right, MouseButton.Left }, releases);
    }

    [TestMethod]
    public void SceneRaisesTheTunnelPhaseBeforeItsOwnDefaults()
    {
        using var scene = new DrawingScene();
        using var first = new HitLeaf { Focusable = true }; using var second = new HitLeaf { Focusable = true };
        scene.Children.Add(first); scene.Children.Add(second);
        scene.Arrange(new Rect(0, 0, 200, 100)); first.Arrange(new Rect(0, 0, 50, 40)); second.Arrange(new Rect(60, 0, 50, 40));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        first.Focus(); Assert.IsTrue(first.IsFocused);

        // Keys: a root tunnel handler sees Tab before focus traversal and can keep the focus where it is.
        var tunnelKeys = new List<Key>(); var bubbleKeys = new List<Key>(); var takeTab = true;
        using var keyTunnel = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        { tunnelKeys.Add(args.Key.Key); if (takeTab && args.Key.Key == Key.Tab) args.Handled = true; }, DrawingRoutingStrategy.Tunnel);
        using var keyBubble = DrawingTree.AddHandler(first, DrawingInputRoutedEvents.KeyDown, (_, args) => bubbleKeys.Add(args.Key.Key));
        var tab = new KeyEventArgs(Key.Tab); scene.OnKeyDown(tab);
        Assert.IsTrue(tab.Handled); Assert.IsTrue(first.IsFocused, "the tunnel handler kept Tab from moving focus");
        CollectionAssert.AreEqual(new[] { Key.Tab }, tunnelKeys); Assert.HasCount(0, bubbleKeys);
        takeTab = false; scene.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.IsTrue(second.IsFocused, "without the tunnel handler Tab traverses as before");
        CollectionAssert.AreEqual(new[] { Key.Tab, Key.Tab }, tunnelKeys);

        // Pointer: a root tunnel handler takes the press before capture and the target's own handlers.
        var targetPresses = 0;
        using var targetPress = DrawingTree.AddHandler(first, DrawingInputRoutedEvents.PointerPressed, (_, _) => targetPresses++);
        using var pressTunnel = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        { Assert.AreEqual(DrawingRoutingStrategy.Tunnel, args.Route); Assert.AreSame(first, args.OriginalSource); args.Handled = true; }, DrawingRoutingStrategy.Tunnel);
        var press = Pointer(PointerPhase.Pressed, 10, 10); scene.OnPointerPressed(press);
        Assert.IsTrue(press.Handled); Assert.AreEqual(0, targetPresses); Assert.IsNull(scene.GetCapturedElement(1));
        pressTunnel.Dispose();
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10, 10));
        Assert.AreEqual(1, targetPresses, "the bubble phase reaches the target once"); Assert.AreSame(first, scene.GetCapturedElement(1));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 10, 10));
    }

    private sealed class CountingCommand : System.Windows.Input.ICommand
    {
        public int Count; public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true; public void Execute(object? parameter) => Count++;
    }

    [TestMethod]
    public void PointerBindingsRunCommandsBeforeTheElementsOwnHandling()
    {
        using var scene = new DrawingScene();
        using var leaf = new HitLeaf();
        scene.Children.Add(leaf); scene.Arrange(new Rect(0, 0, 200, 100)); leaf.Arrange(new Rect(0, 0, 50, 40)); scene.OnLoaded();
        var click = new CountingCommand(); var primaryClick = new CountingCommand(); var wheel = new CountingCommand(); var taps = 0;
        leaf.InputBindings.Add(new PointerBinding { Gesture = PointerGesture.Parse("Primary+LeftClick"), Command = primaryClick });
        leaf.InputBindings.Add(new PointerBinding { Gesture = PointerGesture.Parse("LeftClick"), Command = click });
        scene.InputBindings.Add(new PointerBinding { Gesture = PointerGesture.Parse("Shift+Wheel"), Command = wheel });
        using var tapped = DrawingTree.AddHandler(leaf, DrawingInputRoutedEvents.Tapped, (_, _) => taps++);
        void Click(ModifierKeys modifiers)
        {
            scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 1, Button = MouseButton.Left, Modifiers = modifiers });
            scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 1, Button = MouseButton.Left, Modifiers = modifiers });
        }
        Click(ModifierKeys.None); Assert.AreEqual(1, click.Count); Assert.AreEqual(0, primaryClick.Count); Assert.AreEqual(0, taps, "the binding handled the tap first");
        Click(ModifierKeys.Cmd); Assert.AreEqual(1, primaryClick.Count); Assert.AreEqual(1, click.Count);
        scene.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 1, DeltaY = 120 });
        Assert.AreEqual(0, wheel.Count);
        var shiftWheel = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 1, DeltaY = 120, Modifiers = ModifierKeys.Shift };
        scene.OnPointerWheelChanged(shiftWheel);
        Assert.AreEqual(1, wheel.Count, "an ancestor's wheel binding sees the bubbling wheel"); Assert.IsTrue(shiftWheel.Handled);
        leaf.InputBindings.Clear(); Click(ModifierKeys.None); Assert.AreEqual(1, taps);
        Assert.IsNull(new PointerBinding { Gesture = PointerGesture.Parse("LeftDrag") }.Gesture, "drags belong to interactions; the value is rejected");
    }

    [TestMethod]
    public void SceneBehavioursAreRebindableSceneCommands()
    {
        // Tab traversal, XY focus, default/cancel buttons, context menu key and access keys are scene commands with
        // replaceable gestures (SceneBindings), and an application scene CommandBinding can take one over.
        using var scene = new DrawingScene();
        using var first = new HitLeaf { Focusable = true }; using var second = new HitLeaf { Focusable = true };
        scene.Children.Add(first); scene.Children.Add(second);
        scene.Arrange(new Rect(0, 0, 200, 100)); first.Arrange(new Rect(0, 0, 50, 40)); second.Arrange(new Rect(60, 0, 50, 40));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); first.Focus();
        scene.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.IsTrue(second.IsFocused, "default Tab");
        scene.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.Shift)); Assert.IsTrue(first.IsFocused, "default Shift+Tab");

        // Rebind: F6 moves on, Tab no longer does.
        foreach (var binding in scene.SceneBindings.OfType<KeyBinding>().Where(b => ReferenceEquals(b.Command, DrawingSceneCommands.MoveFocusNext)))
            binding.Gesture = new KeyGesture(Key.F6);
        scene.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.IsTrue(first.IsFocused, "Tab no longer traverses");
        scene.OnKeyDown(new KeyEventArgs(Key.F6)); Assert.IsTrue(second.IsFocused, "F6 traverses");

        // Take over: the application's handler runs instead of the built-in traversal, and may run it itself.
        var asked = 0; var runDefault = false;
        scene.CommandBindings.Add(new CommandBinding(DrawingSceneCommands.MoveFocusPrevious, (_, e) =>
        { asked++; if (runDefault) ((DrawingSceneCommandParameter)e.Parameter!).RunDefault(); }));
        var shiftTab = new KeyEventArgs(Key.Tab, ModifierKeys.Shift); scene.OnKeyDown(shiftTab);
        Assert.AreEqual(1, asked); Assert.IsTrue(shiftTab.Handled); Assert.IsTrue(second.IsFocused, "taken over");
        runDefault = true; scene.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.Shift));
        Assert.AreEqual(2, asked); Assert.IsTrue(first.IsFocused, "the handler ran the default");
        scene.CommandBindings.Clear();

        scene.SceneBindings.ResetToDefaults();
        scene.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.IsTrue(second.IsFocused, "defaults restored");
        Assert.AreEqual(GestureModifiers.Alt, scene.AccessKeyModifiers);
        Assert.IsTrue(DrawingScene.CreateDefaultSceneBindings().OfType<KeyBinding>().Any(b => ReferenceEquals(b.Command, DrawingSceneCommands.OpenContextMenu) && b.Gesture == new KeyGesture(Key.F10, ModifierKeys.Shift)));
    }

    [TestMethod]
    public void APressWithoutAPrecedingMoveLeavesThePreviousHoverTarget()
    {
        // teleported or synthetic input (macOS computer-use) presses elsewhere without a move; the previous hover
        // target must still get PointerExited, as a real mouse's move would have given it.
        using var scene = new DrawingScene();
        using var first = new HitLeaf(); using var second = new HitLeaf();
        scene.Children.Add(first); scene.Children.Add(second);
        scene.Arrange(new Rect(0, 0, 200, 100)); first.Arrange(new Rect(0, 0, 50, 40)); second.Arrange(new Rect(100, 0, 50, 40)); scene.OnLoaded();
        var exited = 0; first.PointerExited += (_, _) => exited++;
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 10, 10));
        Assert.AreEqual(0, exited);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 110, 10));
        Assert.AreEqual(1, exited, "the press over another element left the first one");
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 110, 10));
    }

    private sealed class HitLeaf : DrawingElement { }

    private sealed class PointerOwnerPanel : DrawingPanel, IDrawingPointerInputOwner
    {
        public bool OwnsPointerInput => true;
    }

    private sealed class HoverHandlers(IDisposable entered, IDisposable exited) : IDisposable
    {
        public void Dispose()
        {
            entered.Dispose();
            exited.Dispose();
        }
    }
}
