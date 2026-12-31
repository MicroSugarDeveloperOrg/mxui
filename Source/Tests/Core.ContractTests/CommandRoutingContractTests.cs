using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

// routed commands, bindings and defaults live in Core and serve native views and
// drawn elements alike; drag interactions decide whether their moves and releases are consumed.
[TestClass]
public class CommandRoutingContractTests
{
    private IMxuiApplication? _previousApplication;
    [TestInitialize]
    public void Initialize()
    {
        View.CurrentlyFocusedView?.OnLostFocus(EventArgs.Empty);
        _previousApplication = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized();
    }
    [TestCleanup]
    public void Cleanup()
    {
        try { View.CurrentlyFocusedView?.OnLostFocus(EventArgs.Empty); }
        finally { MxuiApplication.SharedApplication = _previousApplication!; }
    }

    private static readonly RoutedCommand Act = new("Act", typeof(CommandRoutingContractTests));
    private sealed class NativeProbe : Button { }
    private sealed class Leaf : DrawingElement { }

    [TestMethod]
    public void NativeViewsShareRoutedCommandsClassBindingsAndDefaults()
    {
        var classRuns = 0; var seen = ModifierKeys.None;
        using var registration = CommandManager.RegisterClassCommandBinding(typeof(NativeProbe),
            new CommandBinding(Act, (_, e) => { classRuns++; seen = e.Key?.Modifiers ?? ModifierKeys.None; }));
        InputDefaults.Register(typeof(NativeProbe), () => new InputBinding[] { new KeyBinding { Gesture = new KeyGesture(Key.F8, GestureModifiers.Primary), Command = Act } });
        try
        {
            using var window = new Window(); using var panel = new StackPanel(); using var probe = new NativeProbe();
            window.Content = panel; panel.Children.Add(probe); Assert.IsTrue(probe.Focus());
            Assert.AreEqual(1, probe.InputBindings.Count, "the type's defaults");
            var cmd = new KeyEventArgs(Key.F8, ModifierKeys.Cmd); window.OnKeyDown(cmd);
            Assert.IsTrue(cmd.Handled); Assert.AreEqual(1, classRuns); Assert.AreEqual(ModifierKeys.Cmd, seen, "the handler sees the real key");
            window.OnKeyDown(new KeyEventArgs(Key.F8, ModifierKeys.Ctrl)); Assert.AreEqual(2, classRuns);

            // Take over on the view; decline and the key stays unhandled.
            var mine = 0; probe.CommandBindings.Add(new CommandBinding(Act, (_, _) => mine++));
            window.OnKeyDown(new KeyEventArgs(Key.F8, ModifierKeys.Ctrl)); Assert.AreEqual(1, mine); Assert.AreEqual(2, classRuns);
            probe.CommandBindings.Clear();
            probe.CommandBindings.Add(new CommandBinding(Act, (_, e) => e.Handled = false, (_, e) => e.CanExecute = false));
            var refused = new KeyEventArgs(Key.F8, ModifierKeys.Ctrl); window.OnKeyDown(refused);
            Assert.IsFalse(refused.Handled); Assert.AreEqual(2, classRuns, "disabled here");
            probe.CommandBindings.Clear();

            // Rebind, clear, restore.
            ((KeyBinding)probe.InputBindings[0]).Gesture = new KeyGesture(Key.F9);
            window.OnKeyDown(new KeyEventArgs(Key.F8, ModifierKeys.Ctrl)); Assert.AreEqual(2, classRuns);
            window.OnKeyDown(new KeyEventArgs(Key.F9)); Assert.AreEqual(3, classRuns);
            probe.InputBindings.Clear(); window.OnKeyDown(new KeyEventArgs(Key.F9)); Assert.AreEqual(3, classRuns);
            probe.InputBindings.ResetToDefaults(); window.OnKeyDown(new KeyEventArgs(Key.F8, ModifierKeys.Ctrl)); Assert.AreEqual(4, classRuns);

            // A command no closer handler takes reaches the window's bindings.
            var other = new RoutedCommand("Other", typeof(CommandRoutingContractTests)); ICommandTarget? target = null;
            window.CommandBindings.Add(new CommandBinding(other, (_, e) => target = e.Target));
            Assert.IsTrue(other.Execute(null, probe, null)); Assert.AreSame(probe, target);
            Assert.IsFalse(Act.Execute(null, panel, null), "class bindings apply to their type only");
        }
        finally { InputDefaults.Unregister(typeof(NativeProbe)); }
    }

    [TestMethod]
    public void DrawnCommandsContinueAtTheHostingViewAndWindow()
    {
        using var window = new Window(); using var scene = new DrawingScene(null); using var host = new DrawingContentView(scene);
        window.Content = host; using var leaf = new DrawingButton(); scene.Children.Add(leaf);
        var other = new RoutedCommand("Up", typeof(CommandRoutingContractTests));
        var atHost = 0; var atWindow = 0;
        window.CommandBindings.Add(new CommandBinding(other, (_, e) => { atWindow++; Assert.AreSame(leaf, e.Target); }));
        Assert.IsTrue(other.Execute(null, leaf, null)); Assert.AreEqual(1, atWindow);
        host.CommandBindings.Add(new CommandBinding(other, (_, _) => atHost++));
        Assert.IsTrue(other.Execute(null, leaf, null)); Assert.AreEqual(1, atHost); Assert.AreEqual(1, atWindow);
        leaf.CommandBindings.Add(new CommandBinding(other, (_, e) => e.Handled = false));
        Assert.IsTrue(other.Execute(null, leaf, null)); Assert.AreEqual(2, atHost, "declined on the element, taken outward");
    }

    private sealed class DragProbe : Interaction<DrawingInteractionContext>
    {
        public bool Consume = true; public int Moves, Releases;
        protected internal override bool OnPressed(DrawingInteractionContext context, InteractionPointerInput input) => true;
        protected internal override bool OnMoved(DrawingInteractionContext context, InteractionPointerInput input) { Moves++; return Consume; }
        protected internal override bool OnReleased(DrawingInteractionContext context, InteractionPointerInput input) { Releases++; return Consume; }
    }

    private static PointerEventArgs Pointer(PointerPhase phase, double x, double y, MouseButton button = MouseButton.Left)
        => new(phase, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = 1, Button = button };

    [TestMethod]
    public void DragInteractionsDecideWhetherMovesAndReleasesContinue()
    {
        using var scene = new DrawingScene(); using var leaf = new Leaf(); scene.Children.Add(leaf);
        scene.Arrange(new Rect(0, 0, 200, 100)); leaf.Arrange(new Rect(0, 0, 100, 50)); scene.OnLoaded();
        var drag = new DragProbe(); leaf.Interactions.Add(drag);
        var moved = 0; var released = 0;
        using var moves = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerMoved, (_, _) => moved++);
        using var releases = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerReleased, (_, _) => released++);
        void Drag()
        {
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10, 10)); scene.OnPointerMoved(Pointer(PointerPhase.Moved, 20, 10));
            scene.OnPointerReleased(Pointer(PointerPhase.Released, 20, 10));
        }
        Drag(); Assert.AreEqual((1, 1), (drag.Moves, drag.Releases)); Assert.AreEqual((0, 0), (moved, released), "consumed by default");
        drag.Consume = false; Drag();
        Assert.AreEqual((2, 2), (drag.Moves, drag.Releases)); Assert.AreEqual((1, 1), (moved, released), "the routed move and release continue");
        // Another button's release during the drag stays consumed and does not end it.
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10, 10));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 10, 10, MouseButton.Right));
        Assert.AreEqual(2, drag.Releases); Assert.AreEqual(1, released);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 10, 10)); Assert.AreEqual(3, drag.Releases); Assert.AreEqual(2, released);
    }

    [TestMethod]
    public void NativeTextBoxEditingKeysAreBindingsTheApplicationControls()
    {
        using var window = new Window(); using var panel = new StackPanel(); using var box = new TextBox();
        window.Content = panel; panel.Children.Add(box); Assert.IsTrue(box.Focus());
        var ancestor = 0; panel.InputBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse("Primary+C"), Command = new Command(() => ancestor++, () => true) });
        var windowSaw = 0; window.KeyDown += (_, _) => windowSaw++;
        Assert.IsTrue(box.InputBindings.OfType<KeyBinding>().Any(b => ReferenceEquals(b.Command, ApplicationCommands.Copy)), "the platform's gestures are default bindings");

        // Default: the platform's own gesture is left to the native control; nothing else runs.
        var copy = new KeyEventArgs(Key.C, ModifierKeys.Ctrl); window.OnKeyDown(copy);
        Assert.IsFalse(copy.Handled); Assert.IsTrue(copy.IsLeftToPlatform); Assert.AreEqual((0, 0), (ancestor, windowSaw));
        var direct = new KeyEventArgs(Key.Left); box.OnKeyDown(direct);
        Assert.IsFalse(direct.Handled); Assert.IsTrue(direct.IsLeftToPlatform, "a direct call offers the bindings too");

        // Remove the default: the native control no longer gets the key.
        foreach (var binding in box.InputBindings.OfType<KeyBinding>().Where(b => ReferenceEquals(b.Command, ApplicationCommands.Copy)).ToList()) box.InputBindings.Remove(binding);
        var removed = new KeyEventArgs(Key.C, ModifierKeys.Ctrl); window.OnKeyDown(removed);
        Assert.IsTrue(removed.Handled); Assert.IsFalse(removed.IsLeftToPlatform); Assert.AreEqual(0, ancestor, "still reserved from ancestors");

        // Take the gesture for the application's own command; take over the built-in command on the box.
        var mine = 0; box.InputBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse("Primary+C"), Command = new Command(() => mine++, () => true) });
        window.OnKeyDown(new KeyEventArgs(Key.C, ModifierKeys.Ctrl)); Assert.AreEqual(1, mine);
        var paste = 0; box.CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, (_, _) => paste++));
        var v = new KeyEventArgs(Key.V, ModifierKeys.Ctrl); window.OnKeyDown(v); Assert.AreEqual(1, paste); Assert.IsTrue(v.Handled);
        box.CommandBindings.Clear();

        // A gesture that is not the platform's own runs the command through the text box's editing members.
        box.Text = "hello world"; box.Handler = new EditingHandler(box);
        box.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = ApplicationCommands.SelectAll });
        var f8 = new KeyEventArgs(Key.F8); window.OnKeyDown(f8); Assert.IsTrue(f8.Handled); Assert.IsFalse(f8.IsLeftToPlatform);
        Assert.AreEqual("hello world", box.SelectedText);
        box.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F7), Command = ApplicationCommands.Copy });
        var f7 = new KeyEventArgs(Key.F7); window.OnKeyDown(f7); Assert.IsFalse(f7.Handled, "this platform has no clipboard operation");

        box.InputBindings.ResetToDefaults();
        var restored = new KeyEventArgs(Key.C, ModifierKeys.Ctrl); window.OnKeyDown(restored); Assert.IsTrue(restored.IsLeftToPlatform); Assert.AreEqual(1, mine);
        // Plain text keys are text input, not commands.
        var text = new KeyEventArgs(Key.Q); window.OnKeyDown(text); Assert.IsFalse(text.Handled); Assert.IsFalse(text.IsLeftToPlatform);
    }

    [TestMethod]
    public void TextEditingGesturesFollowThePlatformConvention()
    {
        var apple = TextEditingGestures.For(KeyboardConvention.Apple); var standard = TextEditingGestures.For(KeyboardConvention.Standard);
        bool Has(IReadOnlyList<(RoutedCommand Command, KeyGesture Gesture)> table, RoutedCommand command, Key key, ModifierKeys modifiers)
            => table.Any(entry => ReferenceEquals(entry.Command, command) && entry.Gesture.Matches(new KeyEventArgs(key, modifiers)));
        Assert.IsTrue(Has(apple, EditingCommands.MoveLeftByWord, Key.Left, ModifierKeys.Alt));
        Assert.IsTrue(Has(apple, EditingCommands.MoveToLineStart, Key.Left, ModifierKeys.Cmd));
        Assert.IsTrue(Has(apple, EditingCommands.SelectToDocumentEnd, Key.Down, ModifierKeys.Cmd | ModifierKeys.Shift));
        Assert.IsTrue(Has(apple, EditingCommands.MoveToLineStart, Key.Home, ModifierKeys.None));
        Assert.IsTrue(Has(apple, EditingCommands.MoveToLineEnd, Key.End, ModifierKeys.None));
        Assert.IsTrue(Has(apple, EditingCommands.SelectToLineStart, Key.Home, ModifierKeys.Shift));
        Assert.IsTrue(Has(apple, EditingCommands.SelectToLineEnd, Key.End, ModifierKeys.Shift));
        Assert.IsTrue(Has(apple, EditingCommands.MoveToDocumentStart, Key.Home, ModifierKeys.Cmd));
        Assert.IsTrue(Has(apple, EditingCommands.MoveToDocumentEnd, Key.End, ModifierKeys.Cmd));
        Assert.IsTrue(Has(apple, EditingCommands.SelectToDocumentStart, Key.Home, ModifierKeys.Cmd | ModifierKeys.Shift));
        Assert.IsTrue(Has(apple, EditingCommands.SelectToDocumentEnd, Key.End, ModifierKeys.Cmd | ModifierKeys.Shift));
        Assert.IsTrue(Has(apple, ApplicationCommands.Copy, Key.C, ModifierKeys.Cmd));
        Assert.IsFalse(Has(apple, EditingCommands.MoveLeftByWord, Key.Left, ModifierKeys.Ctrl), "Control+arrow belongs to the system on a Mac");
        Assert.IsTrue(Has(standard, EditingCommands.MoveLeftByWord, Key.Left, ModifierKeys.Ctrl));
        Assert.IsTrue(Has(standard, EditingCommands.MoveToLineStart, Key.Home, ModifierKeys.None));
        Assert.IsTrue(Has(standard, ApplicationCommands.Paste, Key.Insert, ModifierKeys.Shift));
        foreach (var table in new[] { apple, standard })
            Assert.AreEqual(table.Count, table.Select(entry => entry.Gesture.ToString()).Distinct().Count(), "one command per gesture");
    }

    [TestMethod]
    public void AppleNativeHomeAndEndMoveTheCaretInsteadOfScrolling()
    {
        var saved = KeyboardConventions.Current;
        try
        {
            KeyboardConventions.Current = KeyboardConvention.Apple;
            using var window = new Window();
            using var box = new TextBox { Text = "abcdef" };
            box.Handler = new EditingHandler(box);
            window.Content = box;
            Assert.IsTrue(box.Focus());
            foreach (var modifiers in new[] { ModifierKeys.None, ModifierKeys.Cmd })
            foreach (var key in new[] { Key.Home, Key.End })
            foreach (var shift in new[] { ModifierKeys.None, ModifierKeys.Shift })
            {
                box.Select(2, 0);
                var input = new KeyEventArgs(key, modifiers | shift);
                window.OnKeyDown(input);
                Assert.IsTrue(input.Handled);
                Assert.IsFalse(input.IsLeftToPlatform);
                var edge = key == Key.Home ? 0 : 6;
                var anchor = shift == ModifierKeys.Shift ? 2 : edge;
                Assert.AreEqual((Math.Min(edge, anchor), Math.Abs(edge - anchor)), (box.SelectionStart, box.SelectionLength));
            }
        }
        finally { KeyboardConventions.Current = saved; }
    }

    private sealed class EditingHandler(TextBox editor) : IViewHandler
    {
        internal int Start, Length; internal bool Supported = true; internal int Undos;
        public IVirtualView? VirtualView => editor;
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) { }
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (args is not TextBoxEditRequest request || !Supported) return true;
            var text = editor.Text ?? string.Empty;
            switch (request.Operation)
            {
                case TextBoxEditOperation.GetSelection: request.Start = Start; request.Length = Length; break; // caret side unknown
                case TextBoxEditOperation.Select: Start = request.Start; Length = request.Length; editor.OnSelectionChanged(); break;
                case TextBoxEditOperation.ReplaceSelection:
                    editor.OnTextChanged(new(text.Substring(0, Start) + request.Text + text.Substring(Start + Length)));
                    Start += request.Text!.Length; Length = 0; editor.OnSelectionChanged(); break;
                case TextBoxEditOperation.Undo: Undos++; request.Result = true; break;
                case TextBoxEditOperation.QueryUndo: request.Result = true; break;
                default: return true; // copy, cut, paste, redo: unsupported here
            }
            request.Handled = true; return true;
        }
    }

    [TestMethod]
    public void NativeReplaceSelectionConvertsOnlyTheInsertedTextExceptInPasswords()
    {
        using var box = new TextBox { Text = "abc", CharacterCasing = CharacterCasing.Upper };
        box.Handler = new EditingHandler(box);
        box.Select(1, 1);
        Assert.IsTrue(box.ReplaceSelection("x中"));
        Assert.AreEqual("aX中c", box.Text);
        Assert.AreEqual(3, box.CaretIndex);
        box.IsPassword = true;
        Assert.IsTrue(box.ReplaceSelection("y"));
        Assert.AreEqual("aX中yc", box.Text);
    }

    [TestMethod]
    public void NativeTextBoxEditsProgrammaticallyThroughItsHandler()
    {
        using var box = new TextBox { Text = "alpha beta gamma" }; var handler = new EditingHandler(box); box.Handler = handler;
        var changes = 0; box.SelectionChanged += (_, _) => changes++;
        box.Select(6, 4); Assert.AreEqual("beta", box.SelectedText); Assert.AreEqual(10, box.CaretIndex); Assert.AreEqual(1, changes);
        Assert.IsTrue(EditingCommands.SelectLeftByCharacter.Execute(null, box, null));
        Assert.AreEqual((6, 3), (box.SelectionStart, box.SelectionLength), "extends from the anchor");
        box.Select(10, 0);
        Assert.IsTrue(EditingCommands.SelectLeftByWord.Execute(null, box, null));
        Assert.AreEqual((6, 4), (box.SelectionStart, box.SelectionLength));
        Assert.AreEqual(6, box.CaretIndex, "the caret side is kept for a platform that cannot report it");
        Assert.IsTrue(EditingCommands.SelectLeftByCharacter.Execute(null, box, null));
        Assert.AreEqual((5, 5), (box.SelectionStart, box.SelectionLength), "the caret keeps moving away from the anchor");
        Assert.IsTrue(EditingCommands.MoveRightByCharacter.Execute(null, box, null)); Assert.AreEqual((10, 0), (box.SelectionStart, box.SelectionLength), "collapses to the end");
        Assert.IsTrue(EditingCommands.DeletePreviousWord.Execute(null, box, null)); Assert.AreEqual("alpha  gamma", box.Text);
        Assert.IsTrue(ApplicationCommands.Undo.Execute(null, box, null)); Assert.AreEqual(1, handler.Undos);
        Assert.IsFalse(ApplicationCommands.Redo.CanExecute(null, box, null), "the platform does not offer it");
        Assert.IsFalse(ApplicationCommands.Paste.Execute(null, box, null));
        box.IsReadOnly = true; Assert.IsFalse(EditingCommands.Backspace.CanExecute(null, box, null)); Assert.IsTrue(EditingCommands.MoveToLineStart.Execute(null, box, null));
        Assert.AreEqual(0, box.CaretIndex);
        handler.Supported = false; Assert.IsFalse(box.IsEditingSupported); Assert.IsFalse(EditingCommands.MoveToLineEnd.CanExecute(null, box, null));
    }

    [TestMethod]
    public void NativeTextBoxCommandsMoveByTextElementAndTreatPasswordsAsOneWord()
    {
        using var box = new TextBox { Text = "ab😀cd" }; box.Handler = new EditingHandler(box);
        box.CaretIndex = 2; Assert.IsTrue(EditingCommands.SelectRightByCharacter.Execute(null, box, null));
        Assert.AreEqual("😀", box.SelectedText, "a surrogate pair is one character");
        Assert.IsTrue(box.ReplaceSelection("XY")); Assert.AreEqual("abXYcd", box.Text); Assert.AreEqual(4, box.CaretIndex);
        Assert.IsTrue(EditingCommands.Backspace.Execute(null, box, null)); Assert.AreEqual("abXcd", box.Text);
        Assert.IsTrue(EditingCommands.MoveToDocumentStart.Execute(null, box, null)); Assert.AreEqual(0, box.CaretIndex);
        Assert.IsFalse(box.Copy(), "this platform has no clipboard operation");
        box.IsPassword = true; box.SelectAll(); Assert.AreEqual(string.Empty, box.SelectedText);
        box.CaretIndex = 3; Assert.IsTrue(EditingCommands.MoveLeftByWord.Execute(null, box, null)); Assert.AreEqual(0, box.CaretIndex, "a password is one word");
        using var plain = new TextBox { Text = "x" };
        Assert.IsFalse(plain.IsEditingSupported, "a handler that leaves the request unhandled does not support editing");
        Assert.IsFalse(EditingCommands.MoveToLineEnd.CanExecute(null, plain, null));
    }

    [TestMethod]
    public void WordMovementFollowsThePlatform()
    {
        const string text = "one, two  three";
        Assert.AreEqual(5, TextNavigation.NextWord(text, 0, KeyboardConvention.Standard), "start of the next word");
        Assert.AreEqual(3, TextNavigation.NextWord(text, 0, KeyboardConvention.Apple), "end of the word");
        Assert.AreEqual(8, TextNavigation.NextWord(text, 3, KeyboardConvention.Apple));
        Assert.AreEqual(5, TextNavigation.PreviousWord(text, 8));
        Assert.AreEqual(10, TextNavigation.PreviousWord(text, text.Length));
        Assert.AreEqual(0, TextNavigation.PreviousCharacter("e\u0301x", 2));
        Assert.AreEqual(2, TextNavigation.NextCharacter("e\u0301x", 0), "a combining mark moves with its letter");
    }

    [TestMethod]
    public void KeyboardConventionsChooseTheWordModifier()
    {
        var saved = KeyboardConventions.Current;
        try
        {
            KeyboardConventions.Current = KeyboardConvention.Apple; Assert.AreEqual(GestureModifiers.Alt, KeyboardConventions.WordModifier);
            KeyboardConventions.Current = KeyboardConvention.Standard; Assert.AreEqual(GestureModifiers.Ctrl, KeyboardConventions.WordModifier);
        }
        finally { KeyboardConventions.Current = saved; }
    }
}
