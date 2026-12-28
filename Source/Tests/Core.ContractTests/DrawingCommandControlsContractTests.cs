using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCommandControlsContractTests
{
    [TestMethod]
    public void FocusScopePrefersNearestBindingAndHonorsEditorsCommandsAndRepeats()
    {
        using var scene = new DrawingScene(null); using var panel = new DrawingStack();
        using var editor = new DrawingTextBox { Width = 200, Height = 44 };
        scene.Children.Add(panel); panel.Children.Add(editor);
        scene.Arrange(new Rect(0, 0, 300, 200)); panel.Arrange(new Rect(0, 0, 300, 200));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.Focus());
        var local = 0; var global = 0; var enabled = true;
        editor.InputBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K"), Command = new Command(() => local++, () => enabled) });
        scene.InputBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K"), Command = new Command(() => global++) });
        KeyEventArgs Press(bool repeat = false) => new(Key.K, ModifierKeys.Ctrl, repeat);
        var key = Press(); scene.OnKeyDown(key); Assert.IsTrue(key.Handled); Assert.AreEqual(1, local); Assert.AreEqual(0, global);
        scene.OnKeyDown(Press(true)); Assert.AreEqual(1, local); Assert.AreEqual(0, global);
        enabled = false; scene.OnKeyDown(Press()); Assert.AreEqual(1, global);
        editor.InputBindings.Clear(); scene.OnKeyDown(Press()); Assert.AreEqual(2, global);
        scene.OnLostFocus(EventArgs.Empty); scene.OnKeyDown(Press()); Assert.AreEqual(2, global);
    }

    [TestMethod]
    public void EditorHandledGesturesDoNotLeakIntoPageBindingsAndCommandParameterIsStable()
    {
        using var scene = new DrawingScene(null); using var editor = new DrawingTextBox { Text = "abc", Width = 200, Height = 40 };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 300, 100)); editor.Arrange(new Rect(0, 0, 200, 40));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.Focus());
        var calls = 0;
        scene.InputBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+A"), Command = new Command(() => calls++) });
        var select = new KeyEventArgs(Key.A, ModifierKeys.Ctrl); scene.OnKeyDown(select);
        Assert.IsTrue(select.Handled); Assert.AreEqual(0, calls); Assert.AreEqual(3, editor.Selection.Length);
        var binding = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K"), CommandParameter = "before" };
        object? executed = null;
        binding.Command = new Command<object?>(value => executed = value, value => { binding.CommandParameter = "after"; return true; });
        Assert.IsTrue(binding.TryInvoke(new KeyEventArgs(Key.K, ModifierKeys.Ctrl)));
        Assert.AreEqual("before", executed);
    }

    [TestMethod]
    public void AnElementsOwnBindingsComeBeforeItsKeyHandlingAndMayTakeReservedEditingKeys()
    {
        // bindings run on each element before that element's own handling, so an application binding on the
        // editor replaces what the editor would do with Ctrl+A; the page binding still cannot take it from the editor.
        using var scene = new DrawingScene(null); using var editor = new DrawingTextBox { Text = "abc", Width = 200, Height = 40 };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 300, 100)); editor.Arrange(new Rect(0, 0, 200, 40));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.Focus());
        var own = 0; var page = 0;
        var mine = new KeyBinding { Gesture = new KeyGesture(Key.A, GestureModifiers.Primary), Command = new Command(() => own++) };
        editor.InputBindings.Add(mine);
        scene.InputBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+A"), Command = new Command(() => page++) });
        var select = new KeyEventArgs(Key.A, ModifierKeys.Ctrl); scene.OnKeyDown(select);
        Assert.IsTrue(select.Handled); Assert.AreEqual(1, own); Assert.AreEqual(0, page); Assert.AreEqual(0, editor.Selection.Length, "the binding replaced select-all");
        scene.OnKeyDown(new KeyEventArgs(Key.A, ModifierKeys.Cmd)); Assert.AreEqual(2, own, "Primary also matches Cmd");
        editor.InputBindings.Remove(mine);
        scene.OnKeyDown(new KeyEventArgs(Key.A, ModifierKeys.Ctrl));
        Assert.AreEqual(3, editor.Selection.Length, "without it the editor selects all again"); Assert.AreEqual(0, page);
    }

    [TestMethod]
    public void ControlDefaultsAreReplaceableBindingsToRoutedCommandsThatApplicationsCanTakeOver()
    {
        // reference migration: DrawingTag closes on Delete/Backspace and DrawingExpander toggles on Space/Enter
        // through default KeyBindings to routed commands implemented by class command bindings.
        using var scene = new DrawingScene(null); using var panel = new DrawingStack();
        using var tag = new DrawingTag { Content = "tag", IsClosable = true, Width = 80, Height = 30 };
        using var expander = new DrawingExpander { Header = "more", Width = 120, Height = 30 };
        scene.Children.Add(panel); panel.Children.Add(tag); panel.Children.Add(expander);
        scene.Arrange(new Rect(0, 0, 300, 200)); panel.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);

        CollectionAssert.AreEqual(new[] { Key.Delete, Key.Back }, tag.InputBindings.OfType<KeyBinding>().Select(b => b.Gesture!.Value.Key).ToArray());
        Assert.IsTrue(tag.Focus());
        // The application takes over Close: its binding runs first and may leave the default to run as well.
        var asked = 0; var letDefaultRun = false;
        tag.CommandBindings.Add(new CommandBinding(DrawingTag.CloseTagCommand, (_, e) => { asked++; e.Handled = !letDefaultRun; }));
        var key = new KeyEventArgs(Key.Delete); scene.OnKeyDown(key);
        Assert.IsTrue(key.Handled); Assert.AreEqual(1, asked); Assert.IsFalse(tag.IsClosed, "the application handled the command");
        // Rebinding: Delete no longer closes; Ctrl+W does.
        tag.InputBindings.Clear();
        tag.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.W, GestureModifiers.Primary), Command = DrawingTag.CloseTagCommand });
        scene.OnKeyDown(new KeyEventArgs(Key.Delete)); Assert.AreEqual(1, asked);
        letDefaultRun = true; scene.OnKeyDown(new KeyEventArgs(Key.W, ModifierKeys.Cmd));
        Assert.AreEqual(2, asked); Assert.IsTrue(tag.IsClosed, "Handled = false lets the tag's own implementation run");
        tag.InputBindings.ResetToDefaults();
        CollectionAssert.AreEqual(new[] { Key.Delete, Key.Back }, tag.InputBindings.OfType<KeyBinding>().Select(b => b.Gesture!.Value.Key).ToArray());

        // Expander: Space toggles by default; a disabled command (CanExecute false) leaves the key unhandled.
        Assert.IsTrue(expander.Focus()); Assert.IsFalse(expander.IsExpanded);
        scene.OnKeyDown(new KeyEventArgs(Key.Space)); Assert.IsTrue(expander.IsExpanded);
        expander.CommandBindings.Add(new CommandBinding(DrawingExpander.ToggleExpandedCommand) );
        expander.CommandBindings[0].CanExecute += (_, e) => e.CanExecute = false;
        var space = new KeyEventArgs(Key.Space); scene.OnKeyDown(space);
        Assert.IsFalse(space.Handled); Assert.IsTrue(expander.IsExpanded);
        Assert.IsFalse(DrawingExpander.ToggleExpandedCommand.CanExecute(null, expander));
        expander.CommandBindings.Clear();
        Assert.IsTrue(DrawingExpander.ToggleExpandedCommand.CanExecute(null, expander));
        Assert.IsFalse(((System.Windows.Input.ICommand)DrawingExpander.ToggleExpandedCommand).CanExecute(null), "a routed command needs a target");
    }

    [TestMethod]
    public void ButtonKeyboardActivationIsAReplaceableInteraction()
    {
        // Space/Enter activation is DrawingButtonKeyActivation in DrawingElement.Interactions, not hardcoded.
        using var scene = new DrawingScene(null); using var button = new DrawingButton { Content = "ok", Width = 80, Height = 30 };
        scene.Children.Add(button); scene.Arrange(new Rect(0, 0, 200, 100)); button.Arrange(new Rect(0, 0, 80, 30));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(button.Focus());
        var clicks = 0; button.Click += (_, _) => clicks++;
        var activation = button.Interactions.Find<DrawingButtonKeyActivation>(); Assert.IsNotNull(activation);
        scene.OnKeyDown(new KeyEventArgs(Key.Return)); scene.OnKeyUp(new KeyEventArgs(Key.Return)); Assert.AreEqual(1, clicks);
        activation.ImmediateKeys.Clear(); activation.ImmediateKeys.Add(Key.F2);
        scene.OnKeyDown(new KeyEventArgs(Key.Return)); scene.OnKeyUp(new KeyEventArgs(Key.Return)); Assert.AreEqual(1, clicks, "Enter no longer activates");
        scene.OnKeyDown(new KeyEventArgs(Key.F2)); scene.OnKeyUp(new KeyEventArgs(Key.F2)); Assert.AreEqual(2, clicks);
        button.Interactions.Clear();
        scene.OnKeyDown(new KeyEventArgs(Key.Space)); scene.OnKeyUp(new KeyEventArgs(Key.Space)); Assert.AreEqual(2, clicks, "no keyboard activation");
        button.Interactions.Reset();
        scene.OnKeyDown(new KeyEventArgs(Key.Space)); Assert.IsTrue(button.IsPressed); scene.OnKeyUp(new KeyEventArgs(Key.Space)); Assert.AreEqual(3, clicks);
        // An element used without a scene runs its interactions from OnKeyDown as well.
        using var standalone = new DrawingButton(); standalone.OnGotFocus(EventArgs.Empty); var direct = 0; standalone.Click += (_, _) => direct++;
        standalone.OnKeyDown(new KeyEventArgs(Key.Return)); Assert.AreEqual(1, direct);
    }

    private sealed class YieldingLeaf : DrawingElement
    {
        public static readonly RoutedCommand Act = new("Act", typeof(YieldingLeaf));
        public int YieldAsks; public bool Yield;
        protected override bool YieldsDefaultKey(KeyEventArgs e) { YieldAsks++; return Yield; }
    }

    [TestMethod]
    public void RoutedCommandsSeeTheirInputReportTheResultAndDefaultsCanBeYielded()
    {
        // handlers get the triggering key (real modifiers, repeat); a handler that does not
        // take the command leaves the key unhandled so it keeps routing; an element yields only its default bindings,
        // and is asked once per key.
        InputDefaults.Register(typeof(YieldingLeaf), static () => new InputBinding[] { new KeyBinding { Gesture = new KeyGesture(Key.K, GestureModifiers.Primary), Command = YieldingLeaf.Act } });
        using var registration = CommandManager.RegisterClassCommandBinding(typeof(YieldingLeaf), new CommandBinding(YieldingLeaf.Act,
            static (_, e) => e.Handled = e.Key?.Modifiers == ModifierKeys.Cmd));
        try
        {
            using var scene = new DrawingScene(null); using var leaf = new YieldingLeaf { Focusable = true };
            scene.Children.Add(leaf); scene.Arrange(new Rect(0, 0, 100, 100)); leaf.Arrange(new Rect(0, 0, 50, 50));
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(leaf.Focus());
            Assert.IsTrue(leaf.InputBindings[0].IsDefault);
            var page = 0; scene.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.K, GestureModifiers.Primary), Command = new Command(() => page++) });
            var cmd = new KeyEventArgs(Key.K, ModifierKeys.Cmd); scene.OnKeyDown(cmd);
            Assert.IsTrue(cmd.Handled); Assert.AreEqual(0, page, "the handler saw Cmd and took it");
            var ctrl = new KeyEventArgs(Key.K, ModifierKeys.Ctrl); scene.OnKeyDown(ctrl);
            Assert.AreEqual(1, page, "not taken: the key kept routing to the page binding"); Assert.IsTrue(ctrl.Handled);
            Assert.AreEqual(2, leaf.YieldAsks, "asked once per key");
            leaf.Yield = true; var mine = 0;
            leaf.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.J, GestureModifiers.Primary), Command = new Command(() => mine++) });
            scene.OnKeyDown(new KeyEventArgs(Key.K, ModifierKeys.Cmd)); Assert.AreEqual(2, page, "the default yielded; the page binding ran");
            scene.OnKeyDown(new KeyEventArgs(Key.J, ModifierKeys.Cmd)); Assert.AreEqual(1, mine, "application bindings never yield");
        }
        finally { InputDefaults.Unregister(typeof(YieldingLeaf)); }

        // The text editor's reservations are its yield decision, asked once per key.
        using var host = new DrawingScene(null); using var editor = new DrawingTextBox { Text = "abc", Width = 200, Height = 40 };
        host.Children.Add(editor); host.Arrange(new Rect(0, 0, 300, 100)); editor.Arrange(new Rect(0, 0, 200, 40));
        host.OnLoaded(); host.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.Focus());
        var asks = 0; using var reservation = editor.RegisterKeyReservation(key => { asks++; return key.Key == Key.Down; });
        host.OnKeyDown(new KeyEventArgs(Key.Down)); Assert.AreEqual(1, asks);
        host.OnKeyDown(new KeyEventArgs(Key.A, ModifierKeys.Ctrl)); Assert.AreEqual(2, asks); Assert.AreEqual(3, editor.Selection.Length);
    }

    [TestMethod]
    public void SplitButtonKeepsRichContentBorrowedAcrossTemplateReplacementAndDisabledFlyout()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var rich = new DrawingTextBlock { Text = "rich" };
        using var split = new DrawingSplitButton { Content = rich, Width = 200, Height = 40 };
        using var flyout = new DrawingFlyout { Content = new DrawingTextBlock { Text = "menu" } };
        scene.Children.Add(split); scene.Arrange(new Rect(0, 0, 300, 100)); split.Arrange(new Rect(0, 0, 200, 40)); scene.OnLoaded();
        split.DropDownFlyout = flyout;
        Assert.AreSame(split, rich.LogicalParent); Assert.IsNotNull(rich.VisualParent);
        Assert.IsTrue(split.OpenDropDown()); split.IsEnabled = false; Assert.IsFalse(flyout.IsOpen); Assert.IsFalse(split.OpenDropDown());
        split.Template = null; Assert.IsFalse(rich.IsDisposed); Assert.IsNull(rich.VisualParent); Assert.AreSame(split, rich.LogicalParent);
        split.Dispose(); Assert.IsFalse(rich.IsDisposed); Assert.IsNull(rich.LogicalParent);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private ICommand? _command;
        public ICommand? Command { get => _command; set { _command = value; PropertyChanged?.Invoke(this, new(nameof(Command))); } }
    }
    [TestMethod]
    public void NonvisualBindingsFollowOwnerContextAndUnsubscribeWhenRemoved()
    {
        using var owner = new DrawingPanel(); var binding = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K") };
        var model = new Model { Command = new Command(() => { }) };
        owner.DataContext = model; owner.InputBindings.Add(binding);
        owner.BindInputBinding(binding, InputBinding.CommandProperty, null,
            new DrawingBindingPathSegment(typeof(Model), value => ((Model)value).Command, nameof(Model.Command)));
        Assert.AreSame(model.Command, binding.Command);
        model.Command = new Command(() => { }); Assert.AreSame(model.Command, binding.Command);
        owner.InputBindings.Clear(); var old = binding.Command;
        model.Command = new Command(() => { }); Assert.AreSame(old, binding.Command);
        Assert.AreNotEqual(ValueSource.Binding, binding.GetValueSource(InputBinding.CommandProperty));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void InitialBindingNotificationsCanRemoveDeclarationWithoutLeavingSubscriptions(bool removeDuringAttach)
    {
        using var owner = new DrawingPanel(); var declaration = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K") };
        var model = new Model { Command = new Command(() => { }) }; owner.DataContext = model; owner.InputBindings.Add(declaration);
        var canRemove = removeDuringAttach;
        declaration.PropertyChanged += (_, args) => { if (canRemove && args.PropertyName == nameof(InputBinding.Command)) owner.InputBindings.Clear(); };
        owner.BindInputBinding(declaration, InputBinding.CommandProperty, null,
            new DrawingBindingPathSegment(typeof(Model), value => ((Model)value).Command, nameof(Model.Command)));
        if (!removeDuringAttach) { canRemove = true; model.Command = new Command(() => { }); }
        var original = declaration.Command; model.Command = new Command(() => { });
        Assert.AreSame(original, declaration.Command); Assert.AreEqual(0, owner.InputBindings.Count);
        Assert.AreNotEqual(ValueSource.Binding, declaration.GetValueSource(InputBinding.CommandProperty));
    }

    [TestMethod, DataRow(292d, false), DataRow(900d, true)]
    public void CommandPageButtonsStayInsideAPhoneWidthAndOnOneRowOnADesktop(double width, bool oneRow)
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        using var page = new RenderSampleCommands(); scene.Children.Add(page);
        scene.Arrange(new Rect(0, 0, width, 1600)); page.Arrange(new Rect(0, 0, width, 1600)); scene.OnLoaded();
        DrawingButton Button(string name) => (DrawingButton)page.FindName(name)!;
        // Captions have no real width without a text backend; only the fixed-width group can be measured here.
        Assert.IsInstanceOfType<DrawingWrapPanel>(Button("QuerySoftKeyboard").VisualParent);
        var buttons = new[] { "AddTool", "RemoveTool", "MoveTool", "ResizeTool" }.Select(Button).ToArray();
        foreach (var button in buttons)
            Assert.IsTrue(button.LayoutRect.Width >= 64 && button.LayoutRect.Right <= width + .5, $"{button.Content}: {button.LayoutRect}");
        Assert.AreEqual(oneRow, buttons.All(button => button.LayoutRect.Y == buttons[0].LayoutRect.Y), string.Join("; ", buttons.Select(button => button.LayoutRect)));
    }

    [TestMethod]
    public void GeneratedCommandPageUsesStaticKeyBindingAndLooklessBorrowedParts()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var page = new RenderSampleCommands(); scene.Children.Add(page);
        scene.Arrange(new Rect(0, 0, 700, 500)); page.Arrange(new Rect(0, 0, 700, 500));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        try
        {
            Assert.AreEqual(1, page.InputBindings.Count); Assert.IsNotNull(page.InputBindings[0].Command);
            var toolbar = page.Commands; var borrowed = toolbar.Items[0];
            Assert.IsNotNull(toolbar.TemplateRoot); Assert.AreSame(toolbar, borrowed.LogicalParent);
            Assert.IsInstanceOfType<DrawingToolBarPresenter>(borrowed.VisualParent,
                $"bar={toolbar.LayoutRect}; root={toolbar.TemplateRoot!.LayoutRect}; strip={toolbar.TemplateNameScope!.Get<DrawingToolBarPresenter>("PART_ItemsPresenter").LayoutRect}; overflow={toolbar.OverflowItems.Count}; items={toolbar.Items.Count}");
            var key = new KeyEventArgs(Key.K, ModifierKeys.Ctrl); scene.OnKeyDown(key);
            Assert.IsTrue(key.Handled); StringAssert.Contains(page.Status.Text!, "page shortcut");
            page.Split.OnClick(); StringAssert.Contains(page.Status.Text!, "split primary");
            var secondary = page.Split.TemplateNameScope!.Get<DrawingButton>("PART_SecondaryButton");
            secondary.OnClick(); Assert.IsTrue(page.Split.DropDownFlyout!.IsOpen);
            StringAssert.Contains(page.Status.Text!, "split primary");
            page.Split.Template = null; Assert.IsFalse(page.Split.DropDownFlyout.IsOpen);
            toolbar.Template = null; Assert.IsNull(borrowed.VisualParent); Assert.IsFalse(borrowed.IsDisposed);
            Assert.AreSame(toolbar, borrowed.LogicalParent);
        }
        finally { page.Dispose(); }
    }
}
