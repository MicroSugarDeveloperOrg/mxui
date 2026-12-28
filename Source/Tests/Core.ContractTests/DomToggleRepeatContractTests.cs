using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomToggleRepeatContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new();
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(params DrawingElement[] controls)
        {
            foreach (var control in controls) Content.Children.Add(control);
            Scene.Content = Content; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(600, 600); Scene.Arrange(new Rect(0, 0, 600, 600)); Scene.UpdateLayout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ExactStandardButtonsMapTheirThemeButInteractiveContentAndUnknownSubclassesKeepDrawing(bool repeat)
    {
        DrawingButton button = repeat ? new DrawingRepeatButton { Content = "Repeat" } : new DrawingToggleButton { Content = "Toggle" };
        using var f = new Fixture(button); Assert.IsTrue(DomNativeControlPolicy.IsSupported(button));
        button.IsEnabled = false; Assert.IsTrue(DomNativeControlPolicy.IsSupported(button)); Assert.IsFalse(button.IsSemanticEnabled);
        button.IsEnabled = true; button.Content = new DrawingTextBox { Text = "Editor" }; f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(button));
        button.Content = "Passive"; f.Layout(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(button));
        button.Template = new DrawingControlTemplate(_ => new DrawingPanel { Focusable = true }); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(button));
        using var customToggle = new CustomToggle(); using var customRepeat = new CustomRepeat();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(customToggle)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(customRepeat));
        f.Content.Children.Remove(button); Assert.IsFalse(f.Semantics.Invoke(f.Semantics.GetElementId(button)));
    }

    [TestMethod]
    public void ToggleSemanticAndKeyboardShareThreeStateTwoWayBindingAndOneGuardedCommand()
    {
        var model = new Model(); var calls = 0; var allowed = true;
        var toggle = new DrawingToggleButton { Content = "Toggle", IsThreeState = true, Command = new Command(() => calls++, () => allowed) };
        toggle.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<Model, bool?>(model,
            static m => m.Checked, nameof(Model.Checked), BindingMode.TwoWay, static (m, value) => m.Checked = value));
        using var f = new Fixture(toggle); var id = f.Semantics.GetElementId(toggle);
        foreach (var expected in new bool?[] { true, null, false })
        { Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual(expected, model.Checked); }
        toggle.Focus(); f.Scene.OnKeyDown(new(Key.Space)); Assert.AreEqual(false, model.Checked);
        f.Scene.OnKeyUp(new(Key.Space)); Assert.AreEqual(true, model.Checked); Assert.AreEqual(4, calls);
        model.Checked = null; f.Layout(); Assert.IsTrue(f.Semantics.TryGetNode(id, out var node)); Assert.IsNull(node.IsChecked);
        f.Scene.OnKeyDown(new(Key.Enter)); f.Scene.OnKeyDown(new(Key.Enter, isRepeat: true)); f.Scene.OnKeyUp(new(Key.Enter));
        Assert.AreEqual(false, model.Checked); Assert.AreEqual(5, calls);
        toggle.IsEnabled = false; Assert.IsFalse(f.Semantics.Invoke(id));
        toggle.IsEnabled = true; allowed = false; Assert.IsFalse(f.Semantics.Invoke(id)); Assert.AreEqual(5, calls);
    }

    [TestMethod, DataRow(Key.Space, ClickMode.Release), DataRow(Key.Enter, ClickMode.Release),
        DataRow(Key.Space, ClickMode.Press), DataRow(Key.Enter, ClickMode.Press)]
    public void RepeatRetainsSharedFramePacingAndStopsOnReleaseFocusLossAndCommandDenial(Key key, ClickMode mode)
    {
        var calls = 0; var allowed = true;
        var command = new Command(() => calls++, () => allowed);
        var repeat = new DrawingRepeatButton { Content = "Repeat", ClickMode = mode, Delay = 100, Interval = 50, Command = command };
        using var f = new Fixture(repeat); repeat.Focus();
        f.Scene.OnKeyDown(new(key)); Assert.AreEqual(1, calls);
        repeat.AdvanceRepeat(TimeSpan.FromMilliseconds(99)); Assert.AreEqual(1, calls);
        repeat.AdvanceRepeat(TimeSpan.FromSeconds(30)); Assert.AreEqual(2, calls);
        f.Scene.OnKeyDown(new(key, isRepeat: true)); Assert.AreEqual(2, calls);
        f.Scene.OnKeyUp(new(key)); repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(2, calls);
        f.Scene.OnKeyDown(new(key)); Assert.AreEqual(3, calls);
        allowed = false; command.RaiseCanExecuteChanged(); repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(3, calls);
        allowed = true; command.RaiseCanExecuteChanged(); f.Scene.OnKeyUp(new(key)); repeat.Focus();
        f.Scene.OnKeyDown(new(key)); Assert.AreEqual(4, calls);
        f.Scene.OnLostFocus(EventArgs.Empty); repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(4, calls);
    }

    [TestMethod, DataRow(ClickMode.Release), DataRow(ClickMode.Press)]
    public void MatchingPointerCancelStopsRepeatAndDoesNotActivateOnTheSubsequentRelease(ClickMode mode)
    {
        var calls = 0; var repeat = new DrawingRepeatButton { Content = "Repeat", ClickMode = mode, Delay = 0, Command = new Command(() => calls++) };
        using var f = new Fixture(repeat); repeat.Arrange(new(0, 0, 100, 40));
        PointerEventArgs Pointer(PointerPhase phase, int id) => new(phase, PointerDeviceType.Mouse)
        { PointerId = id, X = 10, Y = 10, Button = MouseButton.Left };
        repeat.OnPointerPressed(Pointer(PointerPhase.Pressed, 5)); Assert.AreEqual(1, calls);
        repeat.OnPointerCancelled(Pointer(PointerPhase.Cancelled, 6)); repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(2, calls);
        repeat.OnPointerCancelled(Pointer(PointerPhase.Cancelled, 5));
        repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); repeat.OnPointerReleased(Pointer(PointerPhase.Released, 5));
        Assert.AreEqual(2, calls); Assert.IsFalse(repeat.IsPressed);
        repeat.OnPointerPressed(Pointer(PointerPhase.Pressed, 5)); Assert.AreEqual(3, calls);
        repeat.IsEnabled = false; repeat.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(3, calls);
    }
    private sealed class CustomToggle : DrawingToggleButton { }
    private sealed class CustomRepeat : DrawingRepeatButton { }
    private sealed class Model : BindableObject
    {
        private bool? _checked = false;
        public bool? Checked { get => _checked; set => SetProperty(ref _checked, value); }
    }
}
