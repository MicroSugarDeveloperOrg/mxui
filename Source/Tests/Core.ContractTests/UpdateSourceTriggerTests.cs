using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard UpdateSourceTrigger on two-way drawing bindings: PropertyChanged writes at once, LostFocus when the
/// editor loses focus, Explicit only through UpdateSource.</summary>
[TestClass]
public sealed class UpdateSourceTriggerTests
{
    private sealed class Model : INotifyPropertyChanged
    {
        private string _text = "start";
        public string Text { get => _text; set { if (_text == value) return; _text = value; PropertyChanged?.Invoke(this, new(nameof(Text))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static (DrawingScene Scene, DrawingTextBox Box, DrawingButton Other, Model Model) Mount(UpdateSourceTrigger trigger)
    {
        var model = new Model();
        var scene = new DrawingScene(); AntDesignStyles.Attach(scene);
        var box = new DrawingTextBox { DataContext = model }; var other = new DrawingButton { Content = "Other" };
        var stack = new DrawingStack(); stack.Children.Add(box); stack.Children.Add(other); scene.Content = stack;
        scene.OnLoaded(); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.OnGotFocus(EventArgs.Empty);
        box.SetBinding(DrawingTextBox.TextProperty, new DrawingDataContextBinding(
            new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay, updateSourceTrigger: trigger),
            new DrawingBindingPathSegment(typeof(Model), value => ((Model)value).Text, nameof(Model.Text), (value, text) => ((Model)value).Text = (string)text!)));
        box.Focus();
        return (scene, box, other, model);
    }

    [TestMethod]
    public void PropertyChangedWritesAtOnce()
    {
        var (scene, box, _, model) = Mount(UpdateSourceTrigger.PropertyChanged); using var _s = scene;
        box.Text = "typed"; Assert.AreEqual("typed", model.Text);
    }

    [TestMethod]
    public void LostFocusWritesWhenTheEditorLosesFocus()
    {
        var (scene, box, other, model) = Mount(UpdateSourceTrigger.LostFocus); using var _s = scene;
        box.Text = "typed"; Assert.AreEqual("start", model.Text, "The edit stays pending while the editor is focused.");
        other.Focus(); Assert.AreEqual("typed", model.Text, "Losing focus writes it back.");
        box.Focus(); box.Text = "second"; model.Text = "from source";
        Assert.AreEqual("from source", box.Text);
        other.Focus(); Assert.AreEqual("from source", model.Text, "A source change replaces the pending edit.");
    }

    [TestMethod]
    public void ExplicitWritesOnlyThroughUpdateSource()
    {
        var (scene, box, other, model) = Mount(UpdateSourceTrigger.Explicit); using var _s = scene;
        box.Text = "typed"; other.Focus();
        Assert.AreEqual("start", model.Text, "Neither typing nor losing focus writes an Explicit binding.");
        Assert.IsTrue(box.UpdateSource(DrawingTextBox.TextProperty));
        Assert.AreEqual("typed", model.Text);
        Assert.IsFalse(other.UpdateSource(DrawingElement.OpacityProperty), "No source-writing binding: nothing to update.");
    }

    [TestMethod]
    public void CompilerEmitsTheTrigger()
    {
        var code = MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Text, Mode=TwoWay, UpdateSourceTrigger=LostFocus}");
        Assert.AreEqual("LostFocus", code.UpdateSourceTrigger);
        Assert.ThrowsExactly<FormatException>(() => MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Text, UpdateSourceTrigger=Sometimes}"));
    }
}

/// <summary>Standard BindingPriority: a binding at a non-local priority yields to higher priorities and is withdrawn with the binding.</summary>
[TestClass]
public sealed class BindingPriorityTests
{
    private sealed class Model { public double Value { get; init; } }

    [TestMethod]
    public void StylePriorityBindingYieldsToLocalAndHigherPrioritiesAndIsWithdrawn()
    {
        using var target = new DrawingBorder { DataContext = new Model { Value = 0.3 } };
        var lease = target.SetDataContextBinding(DrawingElement.OpacityProperty, BindableValuePriority.Style, null,
            new DrawingBindingPathSegment(typeof(Model), value => ((Model)value).Value, nameof(Model.Value)));
        Assert.AreEqual(0.3, target.Opacity, 1e-9);
        Assert.AreEqual(ValueSource.Style, target.GetValueSource(DrawingElement.OpacityProperty), "It contributes at style priority, not as the local value.");
        target.Opacity = 0.5; Assert.AreEqual(0.5, target.Opacity, 1e-9, "A local value wins.");
        target.ClearValue(DrawingElement.OpacityProperty); Assert.AreEqual(0.3, target.Opacity, 1e-9, "Clearing it shows the binding again.");
        var trigger = new object();
        target.SetValueFromProvider(DrawingElement.OpacityProperty, 0.8, BindableValuePriority.StyleTrigger, trigger);
        Assert.AreEqual(0.8, target.Opacity, 1e-9, "A higher priority wins over the style-priority binding.");
        target.ClearValueFromProvider(DrawingElement.OpacityProperty, trigger);
        Assert.AreEqual(0.3, target.Opacity, 1e-9, "The binding's value shows again.");
        lease.Dispose();
        Assert.AreEqual(1d, target.Opacity, 1e-9, "Disposing the lease withdraws its value.");
        Assert.ThrowsExactly<ArgumentException>(() => target.SetDataContextBinding(DrawingElement.OpacityProperty, BindableValuePriority.Style,
            new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay), new DrawingBindingPathSegment(typeof(Model), value => ((Model)value).Value, nameof(Model.Value), (_, _) => { })));
    }

    [TestMethod]
    public void CompilerParsesPriority()
    {
        Assert.AreEqual("Style", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Value, Priority=Style}").Priority);
        Assert.IsNull(MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Value, Priority=LocalValue}").Priority);
        Assert.ThrowsExactly<FormatException>(() => MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Value, Priority=Inherited}"));
    }
}
