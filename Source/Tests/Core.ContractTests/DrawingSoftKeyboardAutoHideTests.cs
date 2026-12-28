using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    [TestMethod]
    public void AutoHideDefaultsToTrueAndClosesAfterEditingFocusMovesToAnOrdinaryControl()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Keyboard.AutoHideOnFocusLost);
        var button = new DrawingButton { Content = "Leave editing" }; ((DrawingStack)f.Scene.Content!).Children.Add(button);
        Type(f.Keyboard, "ni"); button.Focus(); _dispatcher.Drain(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsFalse(f.Keyboard.IsOpen); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Assert.AreSame(button, f.Scene.FocusedElement); Assert.IsTrue(button.IsFocused);
    }

    [TestMethod]
    public void AutoHideNeverClosesBetweenDrawingEditorsOrAcrossATemporaryEmptyFocusGap()
    {
        using var f = new Fixture(); f.Keyboard.Target = null;
        var closes = 0; f.Keyboard.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(f.Keyboard.IsOpen) && !f.Keyboard.IsOpen) closes++; };
        Type(f.Keyboard, "ni"); f.Second.Focus(); _dispatcher.Drain();
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreEqual(string.Empty, f.Keyboard.Preedit); Assert.AreSame(f.Second, f.Scene.FocusedElement);
        f.Scene.OnLostFocus(EventArgs.Empty); Assert.IsTrue(f.Keyboard.IsOpen);
        f.Scene.OnGotFocus(EventArgs.Empty); f.Editor.Focus(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); _dispatcher.Drain();
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreEqual(0, closes); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void AutoHideKeepsTheKeyboardOpenForItsOwnTouchKeysAndCandidates()
    {
        using var f = new ViewportFixture(390, 780);
        var q = Descendants(f.Host.Child!).OfType<DrawingButton>().Single(button => button.CommandParameter is SoftKeyboardKey { Text: "q", Kind: SoftKeyboardKeyKind.Text });
        var point = KeyboardKeyCenter(f.Scene, q);
        f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 71 });
        f.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = point.X, Y = point.Y, PointerId = 71 });
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreEqual("q", f.Keyboard.Preedit); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        f.Keyboard.SelectCandidateCommand.Execute(f.Keyboard.Candidates[0]); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void AutoHidePreservesNativeEditorTransfersAndTheKeyboardSurfaceButClosesForANativeButton()
    {
        using var f = new Fixture(); using var window = new Window(); using var form = new StackPanel();
        using var first = new TextBox { UseSystemSoftKeyboard = false }; using var second = new TextBox { UseSystemSoftKeyboard = false };
        using var surface = new KeyboardSurface(); using var button = new Button();
        first.Handler = new NativeHandler(first); second.Handler = new NativeHandler(second);
        form.Children.Add(first); form.Children.Add(second); form.Children.Add(surface); form.Children.Add(button); window.Content = form;
        f.Scene.Window = window; f.Keyboard.Target = null; first.Focus(); f.Scene.OnLostFocus(EventArgs.Empty);
        Type(f.Keyboard, "ni"); second.Focus(); _dispatcher.Drain();
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        surface.Focus(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreSame(second, WindowTextInputFocus.For(window).Target);
        button.Focus(); _dispatcher.Drain(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); Assert.IsFalse(f.Keyboard.IsOpen); Assert.AreSame(button, window.FocusedView);
    }

    private sealed class AutoHideModel : BindableObject
    {
        private bool _open = true, _automatic = true;
        public bool Open { get => _open; set => SetProperty(ref _open, value); }
        public bool Automatic { get => _automatic; set => SetProperty(ref _automatic, value); }
    }

    [TestMethod]
    public void AutoHideAndIsOpenBindingsKeepViewModelControlAndTwoWayDismissal()
    {
        using var f = new Fixture(); var model = new AutoHideModel();
        f.Keyboard[!DrawingSoftKeyboard.IsOpenProperty] = TypedBinding.Create(model, static value => value.Open, nameof(model.Open), static (value, open) => value.Open = open);
        f.Keyboard[!DrawingSoftKeyboard.AutoHideOnFocusLostProperty] = TypedBinding.Create(model, static value => value.Automatic, nameof(model.Automatic));
        var button = new DrawingButton(); ((DrawingStack)f.Scene.Content!).Children.Add(button);
        model.Automatic = false; button.Focus(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.IsTrue(model.Open);
        var close = Stroke(f.Scene, Key.Escape); Assert.IsTrue(close.Handled); Assert.IsFalse(model.Open); Assert.AreSame(button, f.Scene.FocusedElement);
        f.Editor.Focus(); model.Open = true; model.Automatic = true; button.Focus(); _dispatcher.Drain(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsFalse(model.Open); Assert.IsFalse(f.Keyboard.IsOpen);
        Assert.AreEqual(ValueSource.Binding, f.Keyboard.GetValueSource(DrawingSoftKeyboard.IsOpenProperty));
        f.Editor.Focus(); model.Open = true; Assert.IsTrue(f.Keyboard.IsOpen);
    }

    [TestMethod]
    public void AutoHideDisabledLetsAWindowWithoutEditorFocusDismissTheKeyboardWithEscape()
    {
        using var f = new Fixture(); using var window = new Window(); using var button = new Button(); window.Content = button;
        f.Keyboard.AutoHideOnFocusLost = false; f.Scene.Window = window; button.Focus(); f.Scene.OnLostFocus(EventArgs.Empty);
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); Assert.IsTrue(f.Keyboard.IsOpen);
        var escape = new KeyEventArgs(Key.Escape); window.OnKeyDown(escape);
        Assert.IsTrue(escape.Handled); Assert.IsFalse(f.Keyboard.IsOpen); Assert.AreSame(button, window.FocusedView);
        window.OnKeyUp(new(Key.Escape));
    }

    [TestMethod]
    public void AutoHideStandaloneSceneWithoutAnEditorCanDismissAnInitiallyOpenInlineKeyboard()
    {
        using var scene = new DrawingScene(null);
        var keyboard = new DrawingSoftKeyboard { Template = ViewportFixture.Template() }; scene.Content = keyboard;
        scene.OnLoaded(); scene.Measure(1000, 700); scene.Arrange(new Rect(0, 0, 1000, 700)); scene.UpdateLayout(); scene.OnGotFocus(EventArgs.Empty);
        var host = (DrawingSoftKeyboardViewportPresenter)keyboard.TemplateRoot!; host.PresentationMode = SoftKeyboardPresentationMode.Inline; scene.UpdateLayout();
        Assert.IsTrue(scene.IsFocused); Assert.IsNull(scene.FocusedElement); Assert.IsTrue(keyboard.IsOpen);
        Assert.AreEqual(SoftKeyboardPresentationMode.Inline, host.ActualPresentationMode);
        var escape = new KeyEventArgs(Key.Escape); scene.OnKeyDown(escape);
        Assert.IsTrue(escape.Handled); Assert.IsFalse(keyboard.IsOpen); Assert.IsNull(scene.FocusedElement);
        var held = new KeyEventArgs(Key.Escape, isRepeat: true); scene.OnKeyDown(held); Assert.IsTrue(held.Handled);
        scene.OnKeyUp(new(Key.Escape)); var later = new KeyEventArgs(Key.Escape); scene.OnKeyDown(later); Assert.IsFalse(later.Handled);
    }

    [TestMethod]
    public void SoftKeyboardWindowBackWithoutNativeOrDrawingFocusClosesThenPermitsNativeFallback()
    {
        using var window = new Window(); using var scene = new DrawingScene(null);
        var keyboard = new DrawingSoftKeyboard { Template = ViewportFixture.Template() }; scene.Content = keyboard; scene.Window = window;
        scene.OnLoaded(); scene.Measure(1000, 700); scene.Arrange(new Rect(0, 0, 1000, 700)); scene.UpdateLayout();
        var presenter = (DrawingSoftKeyboardViewportPresenter)keyboard.TemplateRoot!;
        presenter.PresentationMode = SoftKeyboardPresentationMode.Inline; scene.UpdateLayout();
        Assert.IsNull(window.FocusedView); Assert.IsFalse(scene.IsFocused); Assert.IsNull(scene.FocusedElement); Assert.IsTrue(keyboard.IsOpen);
        Assert.AreEqual(SoftKeyboardPresentationMode.Inline, presenter.ActualPresentationMode);
        // Android's gesture bridge pairs Escape down/up even when no input view owns native focus.
        bool Back()
        {
            var down = new KeyEventArgs(Key.Escape);
            try { window.OnKeyDown(down); }
            finally { window.OnKeyUp(new(Key.Escape)); }
            return down.Handled;
        }
        Assert.IsTrue(Back()); Assert.IsFalse(keyboard.IsOpen);
        Assert.IsFalse(Back(), "After dismissal, an unconsumed Back must reach platform navigation.");
        Assert.IsNull(window.FocusedView); Assert.IsFalse(scene.IsFocused); Assert.IsNull(scene.FocusedElement);
    }

    [TestMethod]
    public void AutoHidePausesBehindAModalWithoutDiscardingTheRequestedOpenState()
    {
        using var f = new ViewportFixture(390, 780); Type(f.Keyboard, "ni");
        var editor = new DrawingTextBox { UseSystemSoftKeyboard = false };
        using var modal = new DrawingDrawer
        {
            IsModal = true, Content = editor,
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.RegisterName("PART_ContentPresenter", context.Root))
        };
        Assert.IsTrue(modal.Show(f.Editor)); editor.Focus(); f.Scene.UpdateLayout(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.IsNull(f.Popup); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        modal.CloseImmediately(); f.Editor.Focus(); f.Scene.UpdateLayout();
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.IsNotNull(f.Popup);
    }

    [TestMethod]
    public void AutoHideDoesNotTreatRendererRecreationOrReleasedCaretGeometryAsFocusLoss()
    {
        TestSnapshots.Capture(800, 780, drawing =>
        {
            using var f = new ViewportFixture(390, 780); Type(f.Keyboard, "ni");
            Adaptive.SetIdiom(f.Scene, AdaptiveIdiom.Phone);
            var token = f.Editor.EditingState!.EditorToken; var renderer = f.Scene.CreateRenderer(); var surface = new KeyboardFrameSurface(drawing);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            try
            {
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); renderer.Detach();
                Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
                surface.Info = new(new Size(800, 250), 800, 250, 1, 2); Adaptive.SetViewportWidth(f.Scene, 800);
                renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
                Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreEqual("ni", f.Keyboard.Preedit); Assert.AreSame(token, f.Editor.EditingState!.EditorToken); Assert.IsNotNull(f.Popup);
            }
            finally { renderer.Detach(); }
        });
    }

    [TestMethod]
    public void AutoHideFixedTargetRemovalWaitsForOneStableFrameAndDoesNotRefocusTheRetiredEditor()
    {
        using var f = new Fixture(); Assert.AreSame(f.Editor, f.Keyboard.Target);
        ((DrawingStack)f.Scene.Content!).Children.Remove(f.Editor);
        Assert.IsTrue(f.Keyboard.IsOpen, "An empty focus notification is allowed one ordinary frame to become a valid editor transfer.");
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); _dispatcher.Drain();
        Assert.IsFalse(f.Keyboard.IsOpen); Assert.IsNull(f.Scene.FocusedElement); Assert.IsFalse(f.Editor.IsFocused);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AutoHideWindowDeactivationHonorsTheBindablePolicy(bool automatic)
    {
        using var f = new Fixture(); using var window = new Window(); f.Scene.Window = window; window.OnActivated(EventArgs.Empty);
        f.Keyboard.AutoHideOnFocusLost = automatic; f.Editor.Focus(); window.OnDeactivated(EventArgs.Empty);
        Assert.AreEqual(!automatic, f.Keyboard.IsOpen);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void AutoHideFocusTransfersKeepTheSameRowsAndHaveBoundedNonAotCost()
    {
        using var f = new Fixture(); f.Keyboard.Target = null; var rows = f.Keyboard.Rows;
        f.Second.Focus(); f.Editor.Focus();
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var index = 0; index < 500; index++) { f.Second.Focus(); f.Editor.Focus(); }
        watch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.IsTrue(f.Keyboard.IsOpen); Assert.AreSame(rows, f.Keyboard.Rows); Assert.AreEqual(new Rect(0, 0, 1000, 700), f.Scene.LayoutRect);
        Console.WriteLine($"AutoHide, 1000 logical drawing-editor focus transfers, 1000x700 scene, non-AOT/no native rendering: {watch.Elapsed.TotalMilliseconds:F3} ms; {allocated} B.");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(128L * 1024 * 1024, allocated);
    }
}
