using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Localization;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCommandTargetTests
{
    private sealed class Clipboard : ITextClipboard
    {
        public bool IsTextSupported => true;
        public string? Value;
        public Task<bool> SetTextAsync(string? text) { Value = text; return Task.FromResult(true); }
        public Task<string?> GetTextAsync() => Task.FromResult(Value);
    }

    private sealed class Language : IControlTextSource
    {
        public System.Globalization.CultureInfo FormattingCulture { get; private set; } = new("en-US");
        public event EventHandler? Changed;
        public void Switch() { FormattingCulture = new("zh-CN"); Changed?.Invoke(this, EventArgs.Empty); }
        public string Get(string key, IReadOnlyDictionary<string, object?>? arguments = null)
            => key == "Text.Cut" && FormattingCulture.Name == "zh-CN" ? "剪切" : ControlTextResources.Get(key);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MenuRestoresEditorBeforeExecuting(bool nested)
    {
        var clipboard = new Clipboard();
        using var scene = new DrawingScene { TextClipboard = clipboard, TextClipboardDispatcher = TestAppContext.EnsureInitialized().Dispatcher };
        using var styles = AntDesignStyles.Attach(scene);
        using var container = new DrawingStack();
        using var box = new DrawingTextBox { Text = "abcd" };
        using var menu = new DrawingContextMenu();
        using var group = new DrawingMenuItem { Header = "Edit" };
        using var item = new DrawingMenuItem();
        if (nested) { menu.Items.Add(group); group.Items.Add(item); }
        else menu.Items.Add(item);
        container.Children.Add(box);
        scene.Children.Add(container);
        scene.Arrange(new Rect(0, 0, 640, 480));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        box.Selection = new TextSelection(1, 2);
        void Run(RoutedCommand command)
        {
            item.Command = command;
            Assert.IsTrue(menu.Open(container));
            if (nested) group.OpenSubMenu();
            Assert.IsTrue(item.IsEnabledEffective, command.Name);
            item.OnClick();
            Assert.IsFalse(menu.IsOpen);
            Assert.AreSame(box, scene.FocusedElement);
        }
        Run(ApplicationCommands.Copy);
        Assert.AreEqual("bc", clipboard.Value);
        Run(ApplicationCommands.Cut);
        Assert.AreEqual("ad", box.Text);
        Run(ApplicationCommands.Paste);
        Assert.AreEqual("abcd", box.Text);
        Run(ApplicationCommands.Undo);
        Assert.AreEqual("ad", box.Text);
        Run(ApplicationCommands.SelectAll);
        Assert.AreEqual("ad", box.SelectedText);
    }

    [TestMethod]
    public void ToolbarTracksSelectionAndRestrictions()
    {
        using var scene = new DrawingScene { TextClipboard = new Clipboard() };
        using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingToolBar();
        using var copy = new DrawingButton { Command = ApplicationCommands.Copy };
        using var cut = new DrawingButton { Command = ApplicationCommands.Cut };
        using var box = new DrawingTextBox { Text = "word" };
        bar.Items.Add(copy); bar.Items.Add(cut);
        scene.Children.Add(box); scene.Children.Add(bar);
        scene.Arrange(new Rect(0, 0, 640, 480));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        Assert.IsFalse(copy.IsEnabledEffective);
        scene.OnKeyDown(new KeyEventArgs(Key.A, ModifierKeys.Ctrl));
        Assert.IsTrue(copy.IsEnabledEffective);
        Assert.IsTrue(cut.IsEnabledEffective);
        box.IsReadOnly = true;
        ApplicationCommands.Cut.RaiseCanExecuteChanged();
        Assert.IsFalse(cut.IsEnabledEffective);
        Assert.IsTrue(copy.IsEnabledEffective);
        box.IsPassword = true;
        ApplicationCommands.Copy.RaiseCanExecuteChanged();
        Assert.IsFalse(copy.IsEnabledEffective);
    }

    [TestMethod]
    public void MenuUsesLastEditorAndContextOutsideItUsesPlacementTarget()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new DrawingTextBox();
        using var other = new DrawingButton();
        using var menu = new DrawingMenu();
        using var popup = new DrawingContextMenu();
        var action = new RoutedCommand("Test", typeof(DrawingCommandTargetTests));
        using var top = new DrawingMenuItem { Header = "Run", Command = action };
        using var local = new DrawingMenuItem { Header = "Run", Command = action };
        menu.Items.Add(top);
        popup.Items.Add(local);
        scene.Children.Add(menu); scene.Children.Add(editor); scene.Children.Add(other);
        ICommandTarget? target = null;
        scene.CommandBindings.Add(new CommandBinding(action, (_, e) => target = e.Target));
        scene.Arrange(new Rect(0, 0, 640, 480));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); editor.Focus();
        top.Focus(); top.OnClick();
        Assert.AreSame(editor, target);
        editor.Focus();
        Assert.IsTrue(popup.Open(other));
        local.OnClick();
        Assert.AreSame(other, target);
    }

    [TestMethod]
    public void ReadsUseCacheAndExecutionRechecksAvailability()
    {
        using var scene = new DrawingScene();
        var action = new RoutedCommand("Test", typeof(DrawingCommandTargetTests));
        var queries = 0; var executions = 0; var enabled = true;
        scene.CommandBindings.Add(new CommandBinding(action, (_, _) => executions++,
            (_, e) => { queries++; e.CanExecute = enabled; }));
        using var button = new DrawingButton { Command = action };
        scene.Children.Add(button); scene.OnLoaded();
        var before = queries;
        for (var i = 0; i < 10; i++) Assert.IsTrue(button.IsEnabledEffective);
        Assert.AreEqual(before, queries);
        enabled = false;
        button.OnClick();
        Assert.AreEqual(0, executions);
        action.RaiseCanExecuteChanged();
        Assert.IsFalse(button.IsEnabledEffective);
        scene.Children.Remove(button);
        before = queries;
        action.RaiseCanExecuteChanged();
        Assert.AreEqual(before, queries);
    }

    [TestMethod]
    public void MenuTextFollowsLanguageAndLocalHeaderWins()
    {
        var language = new Language();
        using var scene = new DrawingScene();
        DrawingControlText.SetSource(scene, language);
        using var item = new DrawingMenuItem { Command = ApplicationCommands.Cut };
        scene.Children.Add(item); scene.OnLoaded();
        Assert.AreEqual("Cut", item.Header);
        language.Switch();
        Assert.AreEqual("剪切", item.Header);
        item.Header = "Custom";
        item.Command = ApplicationCommands.Find;
        Assert.AreEqual("Custom", item.Header);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ButtonsRouteToWindowFromThemselves(bool drawn)
    {
        TestAppContext.EnsureInitialized();
        var command = new RoutedCommand("Run", typeof(DrawingCommandTargetTests));
        using var window = new Window();
        using var native = new Button { Command = command };
        using var scene = new DrawingScene();
        using var host = new DrawingContentView(scene);
        using var button = new DrawingButton { Command = command };
        ICommandTarget? target = null;
        window.CommandBindings.Add(new CommandBinding(command, (_, args) => target = args.Target));
        window.Content = drawn ? host : native;
        if (drawn) { scene.Children.Add(button); scene.OnLoaded(); button.OnClick(); }
        else native.OnClick();
        Assert.AreSame(drawn ? (ICommandTarget)button : native, target);
    }

    [TestMethod]
    public void IdleMoveDoesNotQueryOrRequestFrames() => CheckIdleInput(true);

    [TestMethod]
    public void UnchangedKeyDoesNotRequestFrames() => CheckIdleInput(false);

    private static void CheckIdleInput(bool move)
    {
        using var scene = new DrawingScene();
        var command = new RoutedCommand("Run", typeof(DrawingCommandTargetTests));
        int calls = 0, frames = 0;
        scene.CommandBindings.Add(new CommandBinding(command, (_, _) => { },
            (_, e) => { calls++; e.CanExecute = true; }));
        using var button = new DrawingButton { Command = command, Width = 40, Height = 32 };
        scene.Content = button;
        using var host = new Headless.HeadlessSceneHost(scene, new Size(300, 200));
        scene.OnGotFocus(EventArgs.Empty);
        scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 2, Y = 4 });
        host.RunFrame();
        calls = 0;
        scene.Invalidated += (_, _) => frames++;
        if (move)
            for (int i = 0; i < 100; i++)
                scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 3 + i, Y = 4 });
        else scene.OnKeyDown(new KeyEventArgs(Key.F8));
        Assert.AreEqual(0, frames);
        Assert.AreEqual(move ? 0 : 1, calls);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MenuOwnerFallback(bool toolbar)
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene();
        using var window = new Window();
        using var view = new DrawingContentView(scene);
        window.Content = view;
        using var theme = AntDesignStyles.Attach(scene);
        var action = new RoutedCommand("Run", typeof(DrawingCommandTargetTests));
        using var outside = new DrawingTextBox();
        using var panel = new DrawingStack();
        using var bar = new DrawingToolBar();
        using var menu = new DrawingMenu();
        using DrawingButton item = toolbar ? new DrawingButton() : new DrawingMenuItem { Header = "Run" };
        item.Command = action;
        if (toolbar) bar.Items.Add(item); else menu.Items.Add(item);
        ICommandTarget? target = null;
        (toolbar ? panel.CommandBindings : window.CommandBindings).Add(new CommandBinding(action, (_, e) => target = e.Target));
        panel.Children.Add(toolbar ? bar : menu);
        scene.Children.Add(panel);
        if (toolbar) scene.Children.Add(outside);
        scene.Arrange(new Rect(0, 0, 640, 480));
        scene.OnLoaded();
        if (toolbar) { scene.OnGotFocus(EventArgs.Empty); outside.Focus(); }
        else Assert.IsNull(scene.FocusedElement);
        Assert.IsTrue(item.IsEnabledEffective);
        item.OnClick();
        Assert.AreSame(toolbar ? (ICommandTarget)bar : menu, target);
    }
}
