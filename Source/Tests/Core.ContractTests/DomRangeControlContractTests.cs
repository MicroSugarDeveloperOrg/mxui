using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomRangeControlContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new() { Spacing = 8 };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(params DrawingElement[] controls)
        {
            foreach (var control in controls) Content.Children.Add(control);
            Scene.Content = Content; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(600, 600); Scene.Arrange(new Rect(0, 0, 600, 600)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new KeyEventArgs(key)); Scene.OnKeyUp(new KeyEventArgs(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void StandardRangeThemesMapIncludingDisabledAndCompositeEditorWithoutPromotingForeignInputs()
    {
        var slider = new DrawingSlider { IsRangeEnabled = true };
        var number = new DrawingNumericUpDown { Width = 160 };
        InputNumberAssist.SetAlwaysShowControls(number, true);
        using var f = new Fixture(slider, number);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(slider));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(number));
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor((DrawingTextBox)number.EditorPart!));
        slider.Orientation = Orientation.Vertical; slider.IsEnabled = false; number.IsEnabled = false; f.Layout();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(slider)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(number));
        Assert.IsFalse(slider.IsSemanticEnabled); Assert.IsFalse(number.IsSemanticEnabled);
        number.IsEnabled = true; number.IsReadOnly = true; f.Layout();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(number)); Assert.IsTrue(number.SemanticRangeState.IsReadOnly);
        number.InnerLeftContent = new DrawingTextBox { Text = "Independent editor" }; f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(number));
        number.InnerLeftContent = null; f.Layout(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(number));
        f.Content.IsHitTestVisible = false;
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(slider)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(number));
        using var customSlider = new CustomSlider(); using var customNumber = new CustomNumber();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(customSlider)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(customNumber));
    }

    [TestMethod]
    public void RangePeersUseOneTwoWayValueForSemanticChangesEditorCommitKeyboardAndDisabledGuards()
    {
        var model = new Model { Value = 35 };
        var slider = new DrawingSlider { Minimum = 0, Maximum = 100 };
        var number = new DrawingNumericUpDown { Minimum = 0, Maximum = 100, Width = 160 };
        slider.SetBinding(DrawingRangeBase.ValueProperty, new TypedBinding<Model, double>(model,
            static m => (double)m.Value, nameof(Model.Value), BindingMode.TwoWay, static (m, value) => m.Value = (decimal)value));
        number.SetBinding(DrawingNumericUpDown.ValueProperty, new TypedBinding<Model, decimal?>(model,
            static m => m.Value, nameof(Model.Value), BindingMode.TwoWay, static (m, value) => m.Value = value ?? 0));
        using var f = new Fixture(slider, number);
        var sliderId = f.Semantics.GetElementId(slider); var numberId = f.Semantics.GetElementId(number);
        Assert.IsTrue(f.Semantics.SetRangeValue(sliderId, 60)); Assert.AreEqual(60m, model.Value); Assert.AreEqual(60m, number.Value);
        number.EditorPart!.Text = "73"; Assert.IsTrue(number.CommitText());
        Assert.AreEqual(73m, model.Value); Assert.AreEqual(73d, slider.Value);
        number.EditorPart.Focus(); f.Key(Key.Up); Assert.AreEqual(74m, model.Value); Assert.AreEqual(74d, slider.Value);
        slider.Focus(); f.Key(Key.PageDown); Assert.AreEqual(64m, model.Value); Assert.AreEqual(64m, number.Value);
        model.Value = 12; f.Layout(); Assert.AreEqual(12d, slider.Value); Assert.AreEqual("12", number.EditorPart.Text);
        slider.IsEnabled = false; number.IsEnabled = false;
        Assert.IsFalse(f.Semantics.SetRangeValue(sliderId, 20)); Assert.IsFalse(f.Semantics.SetRangeValue(numberId, 20));
        Assert.AreEqual(12m, model.Value);
        number.IsEnabled = true; number.IsReadOnly = true;
        Assert.IsFalse(f.Semantics.SetRangeValue(numberId, 20)); Assert.AreEqual(12m, model.Value);
        f.Content.Children.Remove(slider); Assert.IsFalse(f.Semantics.SetRangeValue(sliderId, 20));
    }

    [TestMethod]
    public void VisibleSliderRetainsTickReversalAndActiveEndpointKeyboardPolicies()
    {
        var slider = new DrawingSlider { Value = 20, IsSnapToTickEnabled = true, Ticks = new DoubleCollection([20, 50, 80]) };
        using var f = new Fixture(slider); slider.Focus(); f.Key(Key.Right); Assert.AreEqual(50d, slider.Value);
        slider.IsDirectionReversed = true; f.Key(Key.Right); Assert.AreEqual(20d, slider.Value);
        slider.IsDirectionReversed = false; slider.Ticks = null; slider.TickFrequency = 10;
        slider.IsRangeEnabled = true; slider.UpperValue = 80;
        slider.ActiveThumb = DrawingSliderThumb.Upper; f.Key(Key.Left); Assert.AreEqual(70d, slider.UpperValue);
        Assert.AreEqual(20d, slider.Value); Assert.AreEqual(70d, slider.SemanticRangeState.Value);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(slider));
        slider.ActiveThumb = DrawingSliderThumb.Lower;
        Assert.AreEqual(20d, slider.SemanticRangeState.Value); Assert.AreEqual(70d, slider.SemanticRangeState.Maximum);
    }

    [TestMethod]
    public void NumericTemplateRetirementCannotKeepItsFormerEditorEligible()
    {
        var number = new DrawingNumericUpDown { Width = 160, Value = 5 };
        using var f = new Fixture(number); var oldEditor = (DrawingTextBox)number.EditorPart!;
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(number));
        number.Template = new DrawingControlTemplate(_ => new DrawingTextBox { IsPassword = true }, c => c.RegisterName("PART_TextBox", c.Root));
        f.Layout(); Assert.IsTrue(oldEditor.IsDisposed); Assert.AreNotSame(oldEditor, number.EditorPart);
        // A protected replacement editor keeps its existing Drawing editor path.
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(number)); Assert.AreEqual(5m, number.Value);
    }

    private sealed class CustomSlider : DrawingSlider { }
    private sealed class CustomNumber : DrawingNumericUpDown { }
    private sealed class Model : BindableObject
    {
        private decimal _value;
        public decimal Value { get => _value; set => SetProperty(ref _value, value); }
    }
}
