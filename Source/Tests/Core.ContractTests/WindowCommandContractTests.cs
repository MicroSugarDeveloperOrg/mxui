using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class WindowCommandContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private IMxuiApplication? _previousApplication;
    [TestInitialize]
    public void Initialize()
    {
        View.CurrentlyFocusedView?.OnLostFocus(EventArgs.Empty);
        _previousApplication = MxuiApplication.SharedApplication;
        // These headless tests have no UI message pump. Do not reuse another test's thread-bound Dispatcher.
        MxuiApplication.SharedApplication = null!;
        TestAppContext.EnsureInitialized();
    }
    [TestCleanup]
    public void Cleanup()
    {
        try { View.CurrentlyFocusedView?.OnLostFocus(EventArgs.Empty); }
        finally { MxuiApplication.SharedApplication = _previousApplication!; }
    }
    private static KeyEventArgs Press(Key key = Key.K, ModifierKeys modifiers = ModifierKeys.Ctrl, bool repeat = false) => new(key, modifiers, repeat);
    private static KeyBinding Binding(Action run, Func<bool>? enabled = null, string gesture = "Ctrl+K") =>
        new() { Gesture = KeyGesture.Parse(gesture), Command = new Command(run, enabled ?? (() => true)) };

    [TestMethod]
    public void NativeScopeFallsBackToAncestorsAndWindowWithoutDuplicateExecution()
    {
        using var window = new Window(); using var panel = new StackPanel(); using var button = new Button();
        window.Content = panel; panel.Children.Add(button); button.Focus();
        var local = 0; var parent = 0; var global = 0; var enabled = true;
        button.InputBindings.Add(Binding(() => local++, () => enabled));
        panel.InputBindings.Add(Binding(() => parent++)); window.InputBindings.Add(Binding(() => global++));
        window.OnKeyDown(Press()); Assert.AreEqual(1, local); Assert.AreEqual(0, parent); Assert.AreEqual(0, global);
        window.OnKeyDown(Press(repeat: true)); Assert.AreEqual(1, local);
        enabled = false; window.OnKeyDown(Press()); Assert.AreEqual(1, parent);
        panel.InputBindings.Clear(); window.OnKeyDown(Press()); Assert.AreEqual(1, global);
        window.OnKeyUp(Press()); Assert.AreEqual(1, global);
    }

    [TestMethod]
    public void BindingsComeBeforeEachNativeScopesHandlersAndTunnelHandlersComeFirst()
    {
        // on each view the bindings run before its KeyDown handlers (WPF/Avalonia order); a tunnel handler
        // (window -> focused view) sees the key before both and before the window's own defaults.
        using var window = new Window(); using var button = new Button(); window.Content = button; button.Focus();
        var executed = 0; var handlerSaw = 0; button.InputBindings.Add(Binding(() => executed++)); window.InputBindings.Add(Binding(() => executed++));
        button.KeyDown += (_, _) => handlerSaw++;
        window.OnKeyDown(Press()); Assert.AreEqual(1, executed); Assert.AreEqual(0, handlerSaw, "the binding handled it first");
        using var tunnel = window.AddKeyDownHandler((_, e) => e.Handled = true, MicroSugar.Mxui.DrawControls.DrawingRoutingStrategy.Tunnel);
        var refused = Press(); window.OnKeyDown(refused); Assert.IsTrue(refused.Handled); Assert.AreEqual(1, executed, "the tunnel handler took it first");
        tunnel.Dispose();
        button.OnLostFocus(EventArgs.Empty);
        window.KeyDown += (_, e) => e.Handled = true;
        window.OnKeyDown(Press()); Assert.AreEqual(1, executed, "unfocused: the window's KeyDown handler still runs before the window's bindings");
    }

    [TestMethod]
    public void WindowTraversalAndFullScreenEscapeAreRebindable()
    {
        using var window = new Window(); using var panel = new StackPanel(); using var first = new Button(); using var second = new Button();
        window.Content = panel; panel.Children.Add(first); panel.Children.Add(second); first.Focus();
        window.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.AreSame(second, window.FocusedView, "default Tab");
        // A tunnel handler keeps Tab from traversing.
        using (window.AddKeyDownHandler((_, e) => { if (e.Key == Key.Tab) e.Handled = true; }, MicroSugar.Mxui.DrawControls.DrawingRoutingStrategy.Tunnel))
        { window.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.Shift)); Assert.AreSame(second, window.FocusedView); }
        // Rebind: F6 traverses, Tab does not.
        foreach (var binding in window.WindowBindings.OfType<KeyBinding>().Where(b => ReferenceEquals(b.Command, window.MoveFocusNextCommand))) binding.Gesture = new KeyGesture(Key.F6);
        window.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.AreSame(second, window.FocusedView);
        window.OnKeyDown(new KeyEventArgs(Key.F6)); Assert.AreSame(first, window.FocusedView, "F6 wraps to the first stop");
        // Point Escape at the application's own command instead of leaving full screen.
        var mine = 0; window.IsFullScreen = true;
        window.WindowBindings.OfType<KeyBinding>().First(b => ReferenceEquals(b.Command, window.ExitFullScreenCommand)).Command = new Command(() => mine++);
        window.OnKeyDown(new KeyEventArgs(Key.Escape)); Assert.AreEqual(1, mine); Assert.IsTrue(window.IsFullScreen);
        window.WindowBindings.ResetToDefaults();
        window.OnKeyDown(new KeyEventArgs(Key.Escape)); Assert.IsFalse(window.IsFullScreen, "defaults restored");
        window.OnKeyDown(new KeyEventArgs(Key.Tab)); Assert.AreSame(second, window.FocusedView);
    }

    [TestMethod]
    public void OnlyFocusedDrawingSurfaceParticipatesInWindowCommands()
    {
        using var window = new Window(); using var panel = new StackPanel(); window.Content = panel;
        using var left = new DrawingScene(null); using var right = new DrawingScene(null);
        using var leftHost = new DrawingContentView(left); using var rightHost = new DrawingContentView(right);
        panel.Children.Add(leftHost); panel.Children.Add(rightHost);
        using var leftButton = new DrawingButton(); using var rightButton = new DrawingButton();
        left.Children.Add(leftButton); right.Children.Add(rightButton);
        left.Arrange(new Rect(0, 0, 200, 100)); right.Arrange(new Rect(0, 0, 200, 100));
        // A no-op test handler has no native focus lease: wire the same two callbacks as Render.
        leftHost.GotFocus += (_, e) => left.OnGotFocus(e); leftHost.LostFocus += (_, e) => left.OnLostFocus(e);
        leftHost.KeyDown += (_, e) => left.OnKeyDown(e);
        rightHost.GotFocus += (_, e) => right.OnGotFocus(e); rightHost.LostFocus += (_, e) => right.OnLostFocus(e);
        rightHost.KeyDown += (_, e) => right.OnKeyDown(e);
        leftHost.Focusable = rightHost.Focusable = true;
        var a = 0; var b = 0; var global = 0;
        left.InputBindings.Add(Binding(() => a++)); right.InputBindings.Add(Binding(() => b++)); window.InputBindings.Add(Binding(() => global++));
        leftHost.Focus(); window.OnKeyDown(Press()); Assert.AreEqual(1, a); Assert.AreEqual(0, b); Assert.AreEqual(0, global);
        rightHost.Focus(); window.OnKeyDown(Press()); Assert.AreEqual(1, a); Assert.AreEqual(1, b);
        right.InputBindings.Clear(); window.OnKeyDown(Press()); Assert.AreEqual(1, global);
        Assert.IsFalse(left.IsFocused); Assert.AreSame(rightHost, window.FocusedView);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeEditorReservesEditingKeysButAllowsExplicitNonEditingShortcut(bool apple)
    {
        var saved = KeyboardConventions.Current;
        try
        {
            KeyboardConventions.Current = apple ? KeyboardConvention.Apple : KeyboardConvention.Standard;
            ReservesEditingKeys(apple);
        }
        finally { KeyboardConventions.Current = saved; }
    }

    private static void ReservesEditingKeys(bool apple)
    {
        using var window = new Window(); using var editor = new TextBox(); window.Content = editor; editor.Focus();
        var executed = 0;
        foreach (var gesture in new[] { "Ctrl+A", "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+Y", "Ctrl+Space", "Home", "Shift+Left", "Enter", "Escape", "A", "Ctrl+Alt+K" })
        {
            var parsed = KeyGesture.Parse(gesture);
            window.InputBindings.Add(Binding(() => executed++, gesture: gesture));
            var args = Press(parsed.Key, parsed.Modifiers); window.OnKeyDown(args);
            Assert.IsTrue(args.IsTextInputReserved, gesture);
            // On Apple the editor moves the caret for Home itself, because AppKit only scrolls.
            Assert.AreEqual(apple && gesture == "Home", args.Handled, gesture);
        }
        window.InputBindings.Add(Binding(() => executed++)); window.OnKeyDown(Press()); Assert.AreEqual(1, executed);
    }

    [TestMethod]
    public void NativeCompositionHandlerPreventsCommandsAndTabWithoutConsumingPlatformInput()
    {
        using var window = new Window(); using var editor = new TextBox(); using var button = new Button();
        using var panel = new StackPanel(); window.Content = panel; panel.Children.Add(editor); panel.Children.Add(button); editor.Focus();
        editor.Handler = new CompositionHandler();
        var executed = 0; window.InputBindings.Add(Binding(() => executed++));
        foreach (var key in new[] { Key.K, Key.Tab, Key.Escape })
        { var args = Press(key); window.OnKeyDown(args); Assert.IsTrue(args.IsComposing); Assert.IsFalse(args.Handled); }
        Assert.AreEqual(0, executed); Assert.AreSame(editor, window.FocusedView);
    }

    [TestMethod]
    public void DrawingCompositionRetainsKeysAndDoesNotDismissPopupOrExecuteAncestorCommands()
    {
        using var scene = new DrawingScene(null); using var editor = new DrawingTextBox { Width = 200, Height = 40 };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 240, 80)); scene.OnGotFocus(EventArgs.Empty); editor.Focus();
        var count = 0; scene.InputBindings.Add(Binding(() => count++));
        scene.OnTextComposition(new TextCompositionEventArgs("拼音"));
        var key = Press(); scene.OnKeyDown(key);
        Assert.IsTrue(key.IsComposing); Assert.IsFalse(key.Handled); Assert.AreEqual(0, count);
        scene.OnTextComposition(new TextCompositionEventArgs("")); scene.OnKeyDown(Press()); Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void ExplicitComposingHandledAndImeProcessedEventsNeverExecuteBindings()
    {
        using var window = new Window(); var count = 0; window.InputBindings.Add(Binding(() => count++));
        window.OnKeyDown(new(Key.K, ModifierKeys.Ctrl) { IsComposing = true });
        window.OnKeyDown(new(Key.K, ModifierKeys.Ctrl) { Handled = true });
        window.OnKeyDown(new(Key.ImeProcessed)); Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void ModifiedTabDoesNotRunNativeOrDrawingFocusTraversal()
    {
        using var window = new Window(); using var panel = new StackPanel(); using var first = new Button(); using var second = new Button();
        window.Content = panel; panel.Children.Add(first); panel.Children.Add(second); first.Focus();
        var args = Press(Key.Tab); window.OnKeyDown(args); Assert.IsFalse(args.Handled); Assert.AreSame(first, window.FocusedView);
        using var scene = new DrawingScene(null); using var a = new DrawingButton(); using var b = new DrawingButton();
        scene.Children.Add(a); scene.Children.Add(b); scene.OnGotFocus(EventArgs.Empty); a.Focus();
        var drawingArgs = Press(Key.Tab); scene.OnKeyDown(drawingArgs); Assert.IsFalse(drawingArgs.Handled); Assert.AreSame(a, scene.FocusedElement);
    }

    [TestMethod]
    public void FocusMembershipTracksContentContainersTitleBarReparentingAndDisposal()
    {
        using var window = new Window(); using var other = new Window(); using var control = new UserControl(); using var button = new Button();
        window.Content = control; control.Content = button; button.Focus(); Assert.AreSame(button, window.FocusedView);
        control.Content = null; Assert.IsNull(window.FocusedView);
        window.TitleBarContent = button; Assert.AreSame(button, window.FocusedView);
        window.TitleBarContent = null; other.Content = button; Assert.IsNull(window.FocusedView); Assert.AreSame(button, other.FocusedView);
        button.Dispose(); Assert.IsNull(other.FocusedView); Assert.IsFalse(button.Focus());
    }

    [TestMethod]
    public void CanExecuteRemovingDeclarationOrDisposingScopeDoesNotExecuteStaleCommand()
    {
        using var window = new Window(); using var button = new Button(); window.Content = button; button.Focus();
        var count = 0; var fallback = 0; KeyBinding? declaration = null;
        declaration = Binding(() => count++, () => { button.InputBindings.Remove(declaration!); return true; });
        button.InputBindings.Add(declaration); window.InputBindings.Add(Binding(() => fallback++));
        window.OnKeyDown(Press()); Assert.AreEqual(0, count); Assert.AreEqual(1, fallback);
        window.InputBindings.Clear(); window.InputBindings.Add(Binding(() => count++, () => { window.Dispose(); return true; }));
        window.OnKeyDown(Press()); Assert.AreEqual(0, count);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        public int Subscriptions;
        private PropertyChangedEventHandler? _changed;
        public event PropertyChangedEventHandler? PropertyChanged { add { Subscriptions++; _changed += value; } remove { Subscriptions--; _changed -= value; } }
        public ICommand? Command { get; set; }
        public void Notify() => _changed?.Invoke(this, new(nameof(Command)));
    }

    [TestMethod]
    public void ExplicitSourceNativeBindingUnsubscribesOnRemovalReplacementAndDisposal()
    {
        using var window = new Window(); var model = new Model { Command = new Command(() => { }) };
        var binding = new KeyBinding(); window.InputBindings.Add(binding);
        window.BindInputBinding(binding, InputBinding.CommandProperty, new TypedBinding<Model, ICommand?>(model, m => m.Command, nameof(Model.Command)));
        Assert.AreEqual(1, model.Subscriptions); Assert.AreSame(model.Command, binding.Command);
        window.BindInputBinding(binding, InputBinding.CommandProperty, new TypedBinding<Model, ICommand?>(model, m => m.Command, nameof(Model.Command)));
        Assert.AreEqual(1, model.Subscriptions);
        window.InputBindings.Remove(binding); Assert.AreEqual(0, model.Subscriptions);
        window.InputBindings.Add(binding);
        window.BindInputBinding(binding, InputBinding.CommandProperty, new TypedBinding<Model, ICommand?>(model, m => m.Command, nameof(Model.Command)));
        window.Dispose(); Assert.AreEqual(0, model.Subscriptions);
    }

    [TestMethod]
    public void InitialBindingWriteMayRemoveDeclarationWithoutRetainingSource()
    {
        using var window = new Window(); var model = new Model { Command = new Command(() => { }) }; var binding = new KeyBinding();
        window.InputBindings.Add(binding);
        binding.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(InputBinding.Command)) window.InputBindings.Remove(binding); };
        window.BindInputBinding(binding, InputBinding.CommandProperty, new TypedBinding<Model, ICommand?>(model, m => m.Command, nameof(Model.Command)));
        Assert.AreEqual(0, model.Subscriptions); Assert.AreEqual(0, window.InputBindings.Count);
    }

    [TestMethod]
    public void NativeResourcesUseNearestScopeAndLocalTheme()
    {
        using var window = new Window(); using var button = new Button(); window.Content = button;
        window.Resources["command"] = "parent"; button.Resources["command"] = "local";
        Assert.AreEqual("local", button.FindResource("command")); button.Resources.Remove("command");
        Assert.AreEqual("parent", button.FindResource("command"));
        var dark = new DrawingResourceDictionary(); dark["command"] = "dark";
        window.Resources.ThemeDictionaries[ThemeVariant.Dark.Key] = dark; window.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual("dark", button.FindResource("command"));
        var application = TestAppContext.EnsureInitialized(); var appDark = new DrawingResourceDictionary();
        var appKey = new object(); appDark[appKey] = "app dark";
        var hadDark = application.Resources.ThemeDictionaries.TryGetValue(ThemeVariant.Dark.Key, out var previousDark);
        application.Resources.ThemeDictionaries[ThemeVariant.Dark.Key] = appDark;
        try { Assert.AreEqual("app dark", button.FindResource(appKey)); }
        finally
        {
            if (hadDark) application.Resources.ThemeDictionaries[ThemeVariant.Dark.Key] = previousDark!;
            else application.Resources.ThemeDictionaries.Remove(ThemeVariant.Dark.Key);
        }
    }

    [TestMethod]
    public void MarkupValueSourcesReleaseWhenDeclarationLeavesNativeScope()
    {
        using var window = new Window(); var source = new ValueSource(); var declaration = new KeyBinding(); window.InputBindings.Add(declaration);
        window.BindInputBindingValue(declaration, InputBinding.CommandProperty, new ValueFactory(source));
        Assert.AreEqual(1, source.Subscribers); Assert.AreSame(source.Value, declaration.Command);
        window.InputBindings.Clear(); Assert.AreEqual(0, source.Subscribers);
        window.InputBindings.Add(declaration); window.BindInputBindingValue(declaration, InputBinding.CommandProperty, new ValueFactory(source));
        window.Dispose(); Assert.AreEqual(0, source.Subscribers);
    }

    [TestMethod]
    public void WindowSampleCompilesAndBindsSharedNavigationCommands()
    {
        using var sample = new MicroSugar.Mxui.RenderSample.RenderSampleGalleryWindow();
        Assert.AreEqual(3, sample.InputBindings.Count);
        foreach (var declaration in sample.InputBindings) Assert.IsNotNull(declaration.Command);
        var key = Press(Key.F8, ModifierKeys.Ctrl | ModifierKeys.Shift); sample.OnKeyDown(key); Assert.IsTrue(key.Handled);
        var home = Press(Key.F6, ModifierKeys.Ctrl | ModifierKeys.Shift); sample.OnKeyDown(home); Assert.IsTrue(home.Handled);
    }

    private sealed class ValueFactory(ValueSource source) : IBindableValueFactory
    { public object Evaluate(BindableObject target, BindableProperty property) => source; }
    private sealed class ValueSource : IBindableValueSource
    {
        public ICommand Value { get; } = new Command(() => { });
        public int Subscribers;
        public IDisposable Subscribe(Action<bool, object?> publish)
        { Subscribers++; publish(true, Value); return new Lease(this); }
        private sealed class Lease(ValueSource source) : IDisposable
        { private bool disposed; public void Dispose() { if (!disposed) { disposed = true; source.Subscribers--; } } }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmCommandRoutingHasNoPerKeyCollectionSnapshotAllocation()
    {
        using var window = new Window(); using var panel = new StackPanel(); window.Content = panel;
        var buttons = Enumerable.Range(0, 300).Select(_ => new Button()).ToArray();
        foreach (var button in buttons) panel.Children.Add(button);
        var count = 0; window.InputBindings.Add(Binding(() => count++)); buttons[^1].Focus();
        var args = Press();
        for (var i = 0; i < 200; i++) { args.Handled = false; window.OnKeyDown(args); }
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 10000; i++) { args.Handled = false; window.OnKeyDown(args); }
        watch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.WriteLine($"10000 warmed routes, 300 siblings, single reused event: {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} managed bytes.");
        Assert.AreEqual(10200, count); Assert.IsTrue(allocated < 1024L, $"Unexpected hot-route allocation: {allocated}");
        foreach (var button in buttons) button.Dispose();
    }

    private sealed class CompositionHandler : IViewHandler, IKeyboardCompositionSource
    {
        public bool IsComposing => true;
        public IVirtualView? VirtualView => null; public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) { } public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => false; public void DisconnectHandler() { }
    }
}
