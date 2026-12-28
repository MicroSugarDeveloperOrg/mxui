using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomColorInputContractTests
{
    private sealed class Model : BindableObject
    {
        private Color _color = Colors.Red;
        private LinearGradientBrush _gradient = new(Colors.Red, Colors.Blue);
        private int _selected;
        public Color Color { get => _color; set => SetProperty(ref _color, value); }
        public LinearGradientBrush Gradient { get => _gradient; set => SetProperty(ref _gradient, value); }
        public int Selected { get => _selected; set => SetProperty(ref _selected, value); }
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly Model Model = new();
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new() { Spacing = 12 };
        internal readonly DrawingColorSpectrum Spectrum = new() { Width = 280, Height = 160 };
        internal readonly DrawingColorSlider Slider = new() { Width = 300, Height = 32, Component = ColorComponent.Hue };
        internal readonly DrawingColorGradientBar Gradient = new() { Width = 300, Height = 32 };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture()
        {
            Spectrum.SetBinding(DrawingColorSpectrum.SelectedColorProperty, new TypedBinding<Model, Color>(Model, m => m.Color, nameof(Model.Color), BindingMode.TwoWay, (m, v) => m.Color = v));
            Slider.SetBinding(DrawingColorSlider.SelectedColorProperty, new TypedBinding<Model, Color>(Model, m => m.Color, nameof(Model.Color), BindingMode.TwoWay, (m, v) => m.Color = v));
            Gradient.SetBinding(DrawingColorGradientBar.GradientProperty, new TypedBinding<Model, LinearGradientBrush>(Model, m => m.Gradient, nameof(Model.Gradient), BindingMode.TwoWay, (m, v) => m.Gradient = v));
            Gradient.SetBinding(DrawingColorGradientBar.SelectedIndexProperty, new TypedBinding<Model, int>(Model, m => m.Selected, nameof(Model.Selected), BindingMode.TwoWay, (m, v) => m.Selected = v));
            Content.Children.Add(Spectrum); Content.Children.Add(Slider); Content.Children.Add(Gradient); Scene.Content = Content;
            _styles = AntDesignStyles.Attach(Scene); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new(key)); Scene.OnKeyUp(new(key)); Layout(); }
        internal void Pointer(IDrawingElement target, PointerPhase phase, double x, double y, int id = 5)
        {
            var bounds = DrawingVisualGeometry.GetBounds(Scene, target)!.Value;
            var args = new PointerEventArgs(phase, PointerDeviceType.Mouse) { X = bounds.X + x * bounds.Width, Y = bounds.Y + y * bounds.Height, Button = MouseButton.Left, PointerId = id };
            if (phase == PointerPhase.Pressed) Scene.OnPointerPressed(args); else if (phase == PointerPhase.Moved) Scene.OnPointerMoved(args); else Scene.OnPointerReleased(args);
            Layout();
        }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void VisibleColorInputsShareBindingsAndSpectrumHasTwoAxisGroupSemantics()
    {
        using var f = new Fixture();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Spectrum)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Slider)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Gradient));
        var node = f.Semantics.Snapshot().Single(n => n.Id == f.Semantics.GetElementId(f.Spectrum));
        Assert.AreEqual(DrawingSemanticRole.Group, node.Role); Assert.IsNull(node.RangeState); Assert.IsTrue(node.ValueState!.Value.IsReadOnly);
        Assert.IsTrue(node.ValueState.Value.Value.Contains("Saturation")); Assert.IsTrue(node.ValueState.Value.Value.Contains("#FF0000"));
        var fields = new WasmSemanticSerializer().Serialize(new[] { node }, _ => throw new Exception("Group is not an editor")).Split('\t');
        Assert.AreEqual("group", fields[2]); Assert.AreEqual("", fields[9]); Assert.AreEqual("1", fields[43]);
        f.Model.Color = Colors.Blue; Assert.AreEqual(Colors.Blue, f.Spectrum.SelectedColor); Assert.AreEqual(240d, f.Slider.Value, .01);
        Assert.IsTrue(f.Spectrum.SetPosition(.4, .8)); Assert.AreEqual(f.Spectrum.SelectedColor, f.Model.Color);
        Assert.IsTrue(f.Slider.SetSemanticRangeValue(120)); Assert.AreEqual(f.Slider.SelectedColor, f.Model.Color); Assert.AreEqual(f.Model.Color, f.Spectrum.SelectedColor);
    }
    [TestMethod]
    public void SpectrumNativeFocusKeyboardDragReadOnlyAndDisabledUseTheSharedModel()
    {
        using var f = new Fixture(); f.Semantics.Snapshot(); Assert.IsTrue(f.Semantics.Focus(f.Semantics.GetElementId(f.Spectrum)));
        f.Key(Key.Left); Assert.AreEqual(.99, f.Spectrum.Saturation, .0001); f.Key(Key.Down); Assert.AreEqual(.99, f.Spectrum.Value, .0001);
        f.Pointer(f.Spectrum, PointerPhase.Pressed, .2, .3); f.Pointer(f.Spectrum, PointerPhase.Moved, .7, .6); f.Pointer(f.Spectrum, PointerPhase.Released, .7, .6);
        Assert.AreEqual(.7, f.Spectrum.Saturation, .01); Assert.AreEqual(.4, f.Spectrum.Value, .01); Assert.AreEqual(0, f.Scene.CaptureCount);
        var color = f.Model.Color; f.Spectrum.IsReadOnly = true; Assert.IsFalse(f.Spectrum.SetPosition(.1, .9)); f.Key(Key.Home); Assert.AreEqual(color, f.Model.Color);
        f.Spectrum.IsReadOnly = false; f.Spectrum.IsEnabled = false; Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Spectrum));
        Assert.IsFalse(f.Spectrum.InvokeSemantic()); Assert.IsFalse(f.Spectrum.SetPosition(.1, .9)); Assert.AreEqual(color, f.Model.Color);
        f.Spectrum.IsEnabled = true; Assert.IsFalse(f.Spectrum.SetPosition(double.NaN, .5)); Assert.IsFalse(f.Spectrum.SetPosition(.5, double.PositiveInfinity));
    }
    [TestMethod]
    public void GradientStopsAddSelectDragKeyboardAndVmReplacementRemainTwoWay()
    {
        using var f = new Fixture();
        f.Pointer(f.Gradient, PointerPhase.Pressed, .5, .5); f.Pointer(f.Gradient, PointerPhase.Moved, .7, .5); f.Pointer(f.Gradient, PointerPhase.Released, .7, .5);
        Assert.AreEqual(3, f.Model.Gradient.GradientStops.Count); Assert.AreEqual(f.Gradient.SelectedIndex, f.Model.Selected);
        Assert.AreEqual(.7, f.Model.Gradient.GradientStops[f.Model.Selected].Offset, .02);
        var before = f.Model.Gradient.GradientStops[f.Model.Selected].Offset;
        f.Key(Key.Left); var offset = f.Model.Gradient.GradientStops[f.Model.Selected].Offset;
        Assert.AreEqual(before - .01, offset, .0001); f.Key(Key.Delete); Assert.AreEqual(2, f.Model.Gradient.GradientStops.Count); f.Key(Key.Delete); Assert.AreEqual(2, f.Model.Gradient.GradientStops.Count);
        f.Model.Gradient = new LinearGradientBrush(Colors.Green, Colors.Yellow); f.Model.Selected = 1; Assert.AreEqual(1, f.Gradient.SelectedIndex);
        Assert.IsTrue(f.Gradient.SetSemanticRangeValue(80)); Assert.AreEqual(.8, f.Model.Gradient.GradientStops[f.Model.Selected].Offset, .001);
        var saved = f.Model.Gradient; f.Gradient.IsReadOnly = true; Assert.IsFalse(f.Gradient.SetSemanticRangeValue(20)); Assert.AreSame(saved, f.Model.Gradient);
        f.Gradient.IsReadOnly = false; f.Gradient.IsEnabled = false; Assert.IsFalse(f.Gradient.SetSemanticRangeValue(20)); Assert.AreSame(saved, f.Model.Gradient);
    }
    [TestMethod, DataRow(Orientation.Horizontal, false), DataRow(Orientation.Horizontal, true), DataRow(Orientation.Vertical, false)]
    public void ColorSliderKeyboardAndDragRespectOrientationReversalAndDisabled(Orientation orientation, bool reversed)
    {
        using var f = new Fixture(); f.Slider.Orientation = orientation; f.Slider.IsDirectionReversed = reversed;
        f.Slider.Width = orientation == Orientation.Vertical ? 32 : 300; f.Slider.Height = orientation == Orientation.Vertical ? 160 : 32; f.Layout();
        f.Slider.Focus(); f.Key(Key.End); Assert.AreEqual(360d, f.Slider.Value, .01); f.Key(Key.Home); Assert.AreEqual(0d, f.Slider.Value, .01);
        f.Pointer(f.Slider, PointerPhase.Pressed, .3, .3); f.Pointer(f.Slider, PointerPhase.Moved, .7, .7); f.Pointer(f.Slider, PointerPhase.Released, .7, .7);
        Assert.IsTrue(f.Slider.Value > 30 && f.Slider.Value < 330); Assert.AreEqual(f.Slider.SelectedColor, f.Model.Color);
        var saved = f.Model.Color; f.Slider.IsEnabled = false; Assert.IsFalse(f.Slider.SetSemanticRangeValue(180)); f.Key(Key.End); Assert.AreEqual(saved, f.Model.Color);
    }
    private sealed class CustomSpectrum : DrawingColorSpectrum { }
    private sealed class CustomColorSlider : DrawingColorSlider { }
    private sealed class CustomGradient : DrawingColorGradientBar { }
    [TestMethod]
    public void UnknownInteractiveOrRetiredColorControlsKeepFallbackAndRejectStaleActions()
    {
        using var f = new Fixture(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(new CustomSpectrum()));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(new CustomColorSlider())); Assert.IsFalse(DomNativeControlPolicy.IsSupported(new CustomGradient()));
        f.Spectrum.Template = new DrawingControlTemplate(_ => new DrawingButton { Content = "Custom action" }); f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(f.Spectrum));
        f.Semantics.Snapshot(); var id = f.Semantics.GetElementId(f.Slider); f.Content.Children.Remove(f.Slider); f.Layout(); Assert.IsFalse(f.Semantics.SetRangeValue(id, 160));
        f.Content.Children.Add(f.Slider); f.Layout(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Slider));
        var watch = System.Diagnostics.Stopwatch.StartNew(); var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Slider));
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; watch.Stop();
        Console.WriteLine($"Color input native eligibility, 1000 checks: {watch.Elapsed.TotalMilliseconds:F3} ms / {bytes} B; managed fixture, not browser/P95.");
    }
}
