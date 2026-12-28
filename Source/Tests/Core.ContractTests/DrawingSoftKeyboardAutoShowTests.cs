using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    private sealed class AutoHardware : IKeyboardProvider, IHardwareKeyboardSource
    {
        public HardwareKeyboardPresence HardwareKeyboard { get; private set; }
        public bool IsSupported => true;
        public bool IsKeyDown(Key key) => false;
        public event EventHandler? HardwareKeyboardChanged;
        internal void Set(HardwareKeyboardPresence value) { HardwareKeyboard = value; HardwareKeyboardChanged?.Invoke(this, EventArgs.Empty); }
    }
    private static void RegisterAuto(MxuiApplication app, DrawingSoftKeyboardOptions configuration)
        => configuration.Compile()(new ApplicationExtensionContext(app, _ => throw new AssertFailedException("No native registration expected."),
            _ => throw new AssertFailedException("No initialization or eager factory expected.")));
    private sealed class AutoFixture : IDisposable
    {
        internal readonly MxuiApplication App = TestAppContext.EnsureInitialized();
        internal readonly AutoHardware Hardware = new();
        internal readonly DrawingScene Scene;
        internal readonly Window Window = new();
        internal readonly KeyboardEnvironmentHandler Environment;
        internal readonly DrawingTextBox Editor = new() { Height = 44, UseSystemSoftKeyboard = false };
        internal readonly DrawingTextBox Second = new() { Height = 44, UseSystemSoftKeyboard = false };
        internal readonly DrawingStack Form = new() { Spacing = 8 };
        internal readonly List<DrawingSoftKeyboard> Created = new();
        internal int Methods;
        internal DrawingSoftKeyboardOptions Options => App.GetDrawingSoftKeyboardOptions();
        internal AutoFixture(bool enabled = false, HardwareKeyboardPresence hardware = HardwareKeyboardPresence.Absent, bool? pane = false)
        {
            Hardware.Set(hardware); App.AttachKeyboardProvider(Hardware);
            RegisterAuto(App, new DrawingSoftKeyboardOptions
            {
                AutoShow = enabled,
                InputMethodFactory = _ => { Methods++; return new Method(); },
                KeyboardFactory = _ =>
                {
                    var keyboard = new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Pinyin, Template = ViewportFixture.Template() };
                    Created.Add(keyboard); return keyboard;
                }
            });
            Environment = new KeyboardEnvironmentHandler(Window) { Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), isInputPaneVisible: pane) };
            Scene = new DrawingScene(App); Scene.Window = Window;
            Form.Children.Add(Editor); Form.Children.Add(Second); Scene.Content = Form;
            Window.OnActivated(EventArgs.Empty); Scene.OnLoaded(); Layout(); Scene.OnGotFocus(EventArgs.Empty); Editor.Focus(); Layout();
        }
        internal void Layout() { Scene.Measure(1000, 700); Scene.Arrange(new Rect(0, 0, 1000, 700)); Scene.UpdateLayout(); Scene.HitTest(Point.Zero); Scene.UpdateLayout(); }
        internal void SetPane(bool? visible)
        { Environment.Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), isInputPaneVisible: visible); Environment.Invalidated?.Invoke(); Layout(); }
        public void Dispose() { Scene.Dispose(); Window.Dispose(); App.AttachKeyboardProvider(null); }
    }

    [TestMethod]
    public void AutoShowIsOptInAndItsBuildSnapshotDoesNotRunFactories()
    {
        var app = TestAppContext.EnsureInitialized();
        Assert.IsFalse(app.TryGetDrawingSoftKeyboardOptions(out var unregistered)); Assert.IsNull(unregistered);
        Assert.ThrowsExactly<InvalidOperationException>(() => app.GetDrawingSoftKeyboardOptions());
        using var isolated = new DrawingScene(app); isolated.OnLoaded();
        Assert.IsNull(DrawingSoftKeyboardRegistration.TryAttach(isolated, app));
        var creations = 0;
        var configuration = new DrawingSoftKeyboardOptions { KeyboardFactory = _ => { creations++; return new DrawingSoftKeyboard(); } };
        RegisterAuto(app, configuration); configuration.AutoShow = true;
        Assert.IsTrue(app.TryGetDrawingSoftKeyboardOptions(out var registered)); Assert.AreSame(registered, app.GetDrawingSoftKeyboardOptions());
        Assert.IsFalse(app.GetDrawingSoftKeyboardOptions().AutoShow); Assert.AreEqual(0, creations);
        Assert.AreSame(app.GetDrawingSoftKeyboardOptions(), app.GetDrawingSoftKeyboardOptions());
        var builder = new ApplicationBuilder(); Assert.AreSame(builder, builder.UseDrawingSoftKeyboard());
    }

    [TestMethod]
    public void RuntimeAutoShowLazilyCreatesOneViewportKeyboardAndBorrowsTheInputMethod()
    {
        using var f = new AutoFixture(); Assert.HasCount(0, f.Created); Assert.AreEqual(0, f.Methods);
        f.Options.AutoShow = true; f.Layout();
        Assert.HasCount(1, f.Created); Assert.AreEqual(1, f.Methods); Assert.IsTrue(f.Created[0].IsOpen);
        Assert.IsTrue(f.Created[0].IsAutomaticKeyboard); Assert.AreEqual(SoftKeyboardPresentationMode.ViewportBottom,
            ((DrawingSoftKeyboardViewportPresenter)f.Created[0].TemplateRoot!).ActualPresentationMode);
        Assert.AreSame(f.Form, f.Scene.Content); Assert.AreEqual(new Rect(0, 0, 1000, 700), f.Scene.LayoutRect);
        f.Options.AutoShow = false; Assert.IsTrue(f.Created[0].IsDisposed); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(HardwareKeyboardPresence.Unknown, false)]
    [DataRow(HardwareKeyboardPresence.Present, false)]
    [DataRow(HardwareKeyboardPresence.Absent, null)]
    [DataRow(HardwareKeyboardPresence.Absent, true)]
    public void AutoShowRequiresObservedAbsentHardwareAndHiddenNativePane(HardwareKeyboardPresence hardware, bool? pane)
    {
        using var f = new AutoFixture(enabled: true, hardware, pane); Assert.HasCount(0, f.Created);
        f.Hardware.Set(HardwareKeyboardPresence.Absent); f.SetPane(false);
        Assert.HasCount(1, f.Created); Assert.IsTrue(f.Created[0].IsOpen);
        f.Hardware.Set(HardwareKeyboardPresence.Present); Assert.IsFalse(f.Created[0].IsOpen);
        f.Hardware.Set(HardwareKeyboardPresence.Absent); Assert.IsTrue(f.Created[0].IsOpen);
        f.SetPane(true); Assert.IsFalse(f.Created[0].IsOpen);
    }

    [TestMethod]
    public void AutoShowReusesManualKeyboardAndDoesNotCloseAManuallyOpenedKeyboardOnDisable()
    {
        using var f = new AutoFixture(); using var manual = new DrawingSoftKeyboard { Template = ViewportFixture.Template(), IsOpen = true };
        f.Form.Children.Add(manual); f.Options.AutoShow = true; f.Layout(); Assert.HasCount(0, f.Created);
        f.Options.AutoShow = false; Assert.IsTrue(manual.IsOpen, "An already-open manual control was never opened by the service.");
        manual.IsOpen = false; f.Options.AutoShow = true; Assert.IsTrue(manual.IsOpen);
        f.Options.AutoShow = false; Assert.IsFalse(manual.IsOpen, "Only the opening performed by the service is withdrawn.");
    }

    [TestMethod]
    public void AutoShowDoesNotReopenAfterEscapeUntilANewEditorFocusCycle()
    {
        using var f = new AutoFixture(enabled: true); var keyboard = f.Created.Single();
        Assert.IsTrue(Stroke(f.Scene, Key.Escape).Handled); Assert.IsFalse(keyboard.IsOpen);
        for (var index = 0; index < 5; index++) { f.Scene.InvalidateVisual(); f.Layout(); }
        f.Hardware.Set(HardwareKeyboardPresence.Present); f.Hardware.Set(HardwareKeyboardPresence.Absent); f.SetPane(false);
        Assert.IsFalse(keyboard.IsOpen); Assert.HasCount(1, f.Created);
        f.Second.Focus(); f.Layout(); Assert.IsTrue(keyboard.IsOpen); Assert.HasCount(1, f.Created);
    }

    [TestMethod]
    public void AutomaticKeyboardEditorHandoffAndTransientFocusGapNeverToggleIsOpen()
    {
        using var f = new AutoFixture(enabled: true); var keyboard = f.Created.Single(); var toggles = 0;
        keyboard.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DrawingSoftKeyboard.IsOpen)) toggles++; };
        f.Second.Focus(); Assert.IsTrue(keyboard.IsOpen); Assert.AreEqual(0, toggles);
        f.Scene.OnLostFocus(EventArgs.Empty); f.Scene.OnGotFocus(EventArgs.Empty); f.Second.Focus();
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(keyboard.IsOpen); Assert.AreEqual(0, toggles, "A valid focus handoff must not close and reopen the keyboard between callbacks.");
        keyboard.AutoHideOnFocusLost = false; using var button = new DrawingButton { Content = "other" }; f.Form.Children.Add(button); button.Focus();
        Assert.IsTrue(keyboard.IsOpen); Assert.AreEqual(0, toggles);
        f.Options.AutoShow = false; Assert.IsFalse(keyboard.IsOpen); Assert.AreEqual(1, toggles);
    }

    [TestMethod]
    public void AutoShowRejectsReadOnlyDisabledAndNonEditorFocus()
    {
        using var f = new AutoFixture(); f.Editor.IsReadOnly = true; f.Options.AutoShow = true;
        Assert.HasCount(0, f.Created); f.Second.IsEnabled = false; f.Second.Focus(); Assert.HasCount(0, f.Created);
        using var button = new DrawingButton { Content = "not an editor" }; f.Form.Children.Add(button); button.Focus(); Assert.HasCount(0, f.Created);
        f.Second.IsEnabled = true; f.Second.Focus(); Assert.HasCount(1, f.Created);
    }

    [TestMethod]
    public void AutomaticKeyboardModalProjectionBelongsToTheCurrentEditorScope()
    {
        using var f = new AutoFixture(enabled: true); using var styles = AntDesignStyles.Attach(f.Scene);
        using var modalEditor = new DrawingTextBox { UseSystemSoftKeyboard = false, Height = 44 };
        using var modal = new DrawingOverlayMessageBox { Title = "input", Content = modalEditor, Width = 600 };
        Assert.IsTrue(modal.Show(f.Editor)); modalEditor.Focus(); f.Layout();
        var keyboard = f.Created.Single(); Assert.IsTrue(keyboard.IsOpen); Assert.IsTrue(keyboard.CanServeAutomaticTarget(modalEditor));
        Assert.IsFalse(keyboard.CanServeAutomaticTarget(f.Editor));
        var host = (DrawingSoftKeyboardViewportPresenter)keyboard.TemplateRoot!;
        var popup = Descendants(f.Scene).OfType<IDrawingViewportPopupPresentation>().Single(value => ReferenceEquals(value.PlacementTarget, modalEditor));
        Assert.IsGreaterThan(0d, popup.LayoutRect.Width);
        var key = Descendants(host.Child!).OfType<DrawingButton>().First(value => value.CommandParameter is SoftKeyboardKey { Text: "n" });
        var point = KeyboardKeyCenter(f.Scene, key);
        Assert.IsTrue(DrawingInputOwnership.BelongsTo(f.Scene.HitTest(point), key), "Automatic keys must be hittable in the modal's input scope.");
        f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 73 });
        f.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 73 });
        Assert.AreEqual("n", keyboard.Preedit); Assert.AreSame(modalEditor, f.Scene.FocusedElement); Assert.AreEqual(string.Empty, f.Editor.Text);
    }

    [TestMethod]
    public void AutomaticKeyboardRetiresWithTheSceneAndRemountCreatesANewOwnedControl()
    {
        using var f = new AutoFixture(enabled: true); var first = f.Created.Single();
        f.Scene.OnUnloaded(); Assert.IsTrue(first.IsDisposed); Assert.HasCount(0, DrawingSoftKeyboard.GetLoadedKeyboards(f.Scene));
        f.Scene.OnLoaded(); f.Scene.OnGotFocus(EventArgs.Empty); f.Editor.Focus(); f.Layout();
        Assert.HasCount(2, f.Created); Assert.IsTrue(f.Created[1].IsOpen);
        f.Scene.Dispose(); f.Hardware.Set(HardwareKeyboardPresence.Absent); Assert.IsTrue(f.Created[1].IsDisposed); Assert.HasCount(2, f.Created);
    }
}
