using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomSwitchContractTests
{
    private sealed class Model : BindableObject
    {
        private bool? _value = false;
        public bool? Value { get => _value; set => SetProperty(ref _value, value); }
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new();
        internal readonly DrawingSwitch Switch = new() { AutomationName = "Notifications", Content = "Label", CheckedContent = "On", UncheckedContent = "Off" };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture()
        {
            Content.Children.Add(Switch); Scene.Content = Content; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(600, 500); Scene.Arrange(new(0, 0, 600, 500)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new(key)); Scene.OnKeyUp(new(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    [TestMethod, DataRow("Content"), DataRow("CheckedContent"), DataRow("UncheckedContent")]
    public void StandardSwitchMapsPassiveThemeButInteractiveSlotsAndUnknownSubclassesKeepDrawing(string slot)
    {
        using var f = new Fixture(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Switch));
        var editor = new DrawingTextBox { Text = "Editor" };
        if (slot == "Content") f.Switch.Content = editor;
        else if (slot == "CheckedContent") f.Switch.CheckedContent = editor;
        else f.Switch.UncheckedContent = editor;
        f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(f.Switch));
        using var custom = new CustomSwitch(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom));
    }
    [TestMethod]
    public void TwoWayStateKeyboardAndSemanticActivationUseOneGuardedCommand()
    {
        using var f = new Fixture(); var model = new Model(); var calls = 0; var allowed = true;
        var command = new Command(() => calls++, () => allowed); f.Switch.Command = command;
        f.Switch.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<Model, bool?>(model,
            static m => m.Value, nameof(Model.Value), BindingMode.TwoWay, static (m, value) => m.Value = value));
        var id = f.Semantics.GetElementId(f.Switch);
        model.Value = true; f.Layout(); Assert.AreEqual(true, f.Switch.IsChecked);
        Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual(false, model.Value); Assert.AreEqual(1, calls);
        f.Switch.Focus(); f.Key(Key.Space); Assert.AreEqual(true, model.Value); Assert.AreEqual(2, calls);
        f.Scene.OnKeyDown(new(Key.Enter)); f.Scene.OnKeyDown(new(Key.Enter, isRepeat: true)); f.Scene.OnKeyUp(new(Key.Enter));
        Assert.AreEqual(false, model.Value); Assert.AreEqual(3, calls);
        // Switch activation stays two-state even if the inherited nullable binding receives null.
        model.Value = null; Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual(true, model.Value);
        allowed = false; command.RaiseCanExecuteChanged(); Assert.IsFalse(f.Semantics.Invoke(id));
        f.Key(Key.Space); Assert.AreEqual(true, model.Value); Assert.AreEqual(4, calls);
        allowed = true; command.RaiseCanExecuteChanged(); f.Switch.IsEnabled = false;
        Assert.IsFalse(f.Semantics.Invoke(id)); Assert.IsFalse(f.Switch.IsSemanticEnabled);
    }
    [TestMethod]
    public void LoadingPreservesBoundStateRejectsPendingKeyAndPointerAndRestoresActivation()
    {
        using var f = new Fixture(); var calls = 0; f.Switch.Command = new Command(() => calls++);
        f.Switch.Focus(); f.Scene.OnKeyDown(new(Key.Space)); f.Switch.IsLoading = true; f.Scene.OnKeyUp(new(Key.Space)); f.Layout();
        Assert.AreEqual(false, f.Switch.IsChecked); Assert.AreEqual(0, calls);
        var id = f.Semantics.GetElementId(f.Switch); Assert.IsFalse(f.Semantics.Invoke(id));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Switch)); Assert.IsFalse(f.Switch.IsInputEnabled);
        Assert.IsTrue(f.Switch.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch").IsLoading);
        var rect = DrawingVisualGeometry.GetBounds(f.Scene, f.Switch)!.Value;
        f.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = rect.X + 5, Y = rect.Y + rect.Height / 2, PointerId = 1, Button = MouseButton.Left });
        f.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = rect.X + 5, Y = rect.Y + rect.Height / 2, PointerId = 1, Button = MouseButton.Left });
        Assert.AreEqual(false, f.Switch.IsChecked); Assert.AreEqual(0, calls);
        f.Switch.IsChecked = true; f.Layout(); Assert.IsTrue(f.Semantics.TryGetNode(id, out var node)); Assert.AreEqual(true, node.IsChecked);
        f.Switch.IsLoading = false; f.Layout(); Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual(false, f.Switch.IsChecked); Assert.AreEqual(1, calls);
    }
    [TestMethod]
    public void TemplateReplacementAndRemovalRetireOldPartsAndSemanticActions()
    {
        using var f = new Fixture(); var old = f.Switch.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch");
        var id = f.Semantics.GetElementId(f.Switch); f.Switch.IsLoading = true;
        f.Switch.Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "Passive template" }); f.Layout();
        Assert.IsTrue(old.IsDisposed); Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Switch));
        Assert.AreEqual(id, f.Semantics.GetElementId(f.Switch)); Assert.IsFalse(f.Semantics.Invoke(id));
        f.Content.Children.Remove(f.Switch); Assert.IsFalse(f.Semantics.Invoke(id)); Assert.AreEqual(0, f.Semantics.GetElementId(f.Switch));
    }
    private sealed class CustomSwitch : DrawingSwitch { }

    [TestMethod]
    public void DefaultLabelUsesThemeInkAndApplicationForegroundKeepsPriority()
    {
        using var f = new Fixture();
        var label = f.Switch.TemplateNameScope!.Get<DrawingContentPresenter>("PART_Content");
        Assert.IsInstanceOfType<SolidColorBrush>(f.Switch.Foreground);
        Assert.AreSame(f.Switch.Foreground, label.Foreground);
        var applicationInk = new SolidColorBrush(new Color(255, 220, 30, 40));
        f.Switch.Foreground = applicationInk; f.Layout();
        Assert.AreSame(applicationInk, label.Foreground);
        f.Switch.IsEnabled = false; f.Layout(); Assert.AreSame(applicationInk, label.Foreground);
    }
}
