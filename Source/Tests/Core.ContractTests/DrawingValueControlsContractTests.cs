using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Focused regressions for the selector/range batch. Building this project does not execute these cases.</summary>
[TestClass]
public class DrawingValueControlsContractTests
{
    [TestMethod]
    public void EverySampleSliderPublishesTheChangingValueIncludingVerticalDrag()
    {
        using var sample = new MicroSugar.Mxui.RenderSample.RenderSampleValueControls(2);
        static IEnumerable<IDrawingElement> Walk(IDrawingElement node)
        { yield return node; if (node is IDrawingContainer container) foreach (var child in container.Children) foreach (var item in Walk(child)) yield return item; }
        var sliders = Walk(sample.SliderExamples).OfType<DrawingSlider>().Where(slider => slider.IsEnabled).ToArray();
        foreach (var slider in sliders)
        {
            // Range sliders keep their lower endpoint below UpperValue. Exercise
            // an actual change, including examples already at their endpoint.
            var next = slider.IsRangeEnabled ? slider.UpperValue : slider.Maximum;
            if (next == slider.Value) next = slider.Minimum;
            slider.SetInteractiveValue(next);
            Assert.AreEqual(next, slider.Value);
            Assert.AreEqual($"Value={next:0.##}", sample.ControlStatus.Text);
        }
        var vertical = sliders.Single(slider => slider.Orientation == Orientation.Vertical);
        vertical.Arrange(new Rect(0, 0, 32, 160));
        vertical.IsMoveToPointEnabled = true;
        vertical.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 16, Y = 80, PointerId = 7 });
        Assert.IsTrue(vertical.IsDragging);
        Assert.AreEqual($"Value={vertical.Value:0.##}", sample.ControlStatus.Text);
        vertical.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 16, Y = 7, PointerId = 7 });
        Assert.AreEqual(vertical.Maximum, vertical.Value);
        Assert.AreEqual($"Value={vertical.Maximum:0.##}", sample.ControlStatus.Text);
        vertical.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = 16, Y = 7, PointerId = 7 });
        Assert.IsFalse(vertical.IsDragging);
    }

    [TestMethod]
    public void ReadOnlyTemplateSourcesDoNotMakeOtherOwnersReadOnly()
    {
        var property = new DrawingCssPropertySymbol("", DrawingCssValueKind.Double,
            OwnerFields: new Dictionary<string, string> { ["Example.ReadOnly"] = "Example.ReadOnly.ValueProperty", ["Example.Writable"] = "Example.Writable.ValueProperty" },
            OwnerReadOnly: new Dictionary<string, bool> { ["Example.ReadOnly"] = true });
        var readOnly = property.ForOwner("Example.ReadOnly");
        Assert.IsTrue(readOnly.IsReadOnly); Assert.IsFalse(readOnly.ForOwner("Example.Writable").IsReadOnly);
        Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.CompileLocalAssignment("element", readOnly, "1"));
    }

    [TestMethod]
    public void ControlsRemainLooklessAndHandlerFree()
    {
        using var combo = new DrawingComboBox(); using var expander = new DrawingExpander();
        using var slider = new DrawingSlider(); using var progress = new DrawingProgressBar(); using var tabs = new DrawingTabControl();
        foreach (var control in new DrawingTemplatedControl[] { combo, expander, slider, progress, tabs })
        { Assert.IsNull(control.Template); Assert.IsNull(control.Background); Assert.IsFalse(control is IVirtualView); }
        Assert.IsTrue(slider is IRangeValue); Assert.IsTrue(progress is IRangeValue);
    }

    [TestMethod]
    public void RangeCoercionPreservesProviderAndValidatesFiniteValues()
    {
        using var slider = new DrawingSlider(); var token = new object();
        slider.SetValueFromProvider(DrawingRangeBase.ValueProperty, 80d, BindableValuePriority.Style, token);
        slider.Maximum = 50;
        Assert.AreEqual(50d, slider.Value); Assert.AreEqual(ValueSource.Style, slider.GetValueSource(DrawingRangeBase.ValueProperty));
        slider.Value = double.NaN; Assert.AreEqual(50d, slider.Value);
        slider.Value = double.PositiveInfinity; Assert.AreEqual(50d, slider.Value);
        slider.Minimum = 60; Assert.AreEqual(60d, slider.Maximum); Assert.AreEqual(60d, slider.Value);
        slider.ClearValueFromProvider(DrawingRangeBase.ValueProperty, token);
    }

    [TestMethod]
    public void SliderKeyboardTicksReverseAndDegenerateRangesAreBounded()
    {
        using var slider = new DrawingSlider { Maximum = 10, TickFrequency = 2, IsSnapToTickEnabled = true };
        slider.SetInteractiveValue(3); Assert.AreEqual(4d, slider.Value);
        slider.OnGotFocus(EventArgs.Empty);
        slider.OnKeyDown(new KeyEventArgs(Key.End)); Assert.AreEqual(10d, slider.Value);
        slider.IsDirectionReversed = true;
        slider.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual(8d, slider.Value);
        slider.IsSnapToTickEnabled = false; slider.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual(7d, slider.Value);
        slider.Minimum = 10; Assert.AreEqual(0d, slider.RangeFraction);
    }

    [TestMethod]
    public void DefaultExpanderTemplateDetachesBorrowedContentWithoutDisposingIt()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingTextBox { Text = "retained" };
        using var expander = new DrawingExpander { Header = "Header", Content = content, IsExpanded = true };
        scene.Children.Add(expander); using var styles = AntDesignStyles.Attach(scene);
        expander.Measure(240, 400); var expanded = expander.DesiredSize.Height;
        expander.IsExpanded = false; expander.Measure(240, 400); Assert.IsTrue(expander.DesiredSize.Height < expanded);
        expander.IsExpanded = true; expander.Width = 240; expander.Height = 200;
        expander.Arrange(new Rect(0, 0, 240, 200));
        Assert.AreEqual(new Rect(0, 0, 240, 200), expander.TemplateNameScope!.Get<DrawingBorder>("PART_Outline").LayoutRect,
            "Natural measurement must not stop the outline from filling an explicit arranged size.");
        expander.Dispose(); Assert.IsFalse(content.IsDisposed); Assert.IsNull(content.VisualParent);
    }

    [TestMethod]
    public void ComboPopupDismissRestoresFocusAndMapsObservableMutationsOnlyOnce()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var combo = new DrawingComboBox();
        var items = new ObservableCollection<string> { "A", "B", "C" };
        combo.ItemsSource = items; combo.SelectedIndex = 1; scene.Children.Add(combo);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 320, 300)); combo.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        combo.Focus(); combo.IsDropDownOpen = true;
        var popup = combo.LogicalChildren.OfType<DrawingPopup>().Single();
        Assert.IsNotNull(popup.VisualParent); Assert.AreSame(combo, popup.LogicalParent);
        items.Insert(0, "X"); Assert.AreEqual(2, combo.SelectedIndex); Assert.AreEqual("B", combo.SelectedItem);
        Assert.AreEqual(2, combo.DropDownList.SelectedIndex);
        scene.OnKeyDown(new KeyEventArgs(Key.Escape)); Assert.IsFalse(combo.IsDropDownOpen);
        Assert.AreSame(combo, scene.FocusedElement); Assert.IsNull(popup.VisualParent);
    }

    [TestMethod]
    public void ComboOpenedHandlerMayCloseReentrantly()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false }; using var combo = new DrawingComboBox { ItemsSource = new[] { "A" } };
        scene.Children.Add(combo); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 200, 200)); combo.Arrange(new Rect(0, 0, 180, 32)); scene.OnLoaded();
        combo.DropDownOpened += (_, _) => combo.IsDropDownOpen = false;
        combo.IsDropDownOpen = true;
        Assert.IsFalse(combo.IsDropDownOpen); Assert.IsNull(combo.LogicalChildren.OfType<DrawingPopup>().Single().VisualParent);
    }

    [TestMethod]
    public void TabsPreserveContentAcrossSelectionTemplateReplacementAndRemoval()
    {
        using var scene = new DrawingScene(null); using var firstContent = new DrawingTextBox { Text = "first" };
        using var secondContent = new DrawingTextBox { Text = "second" };
        using var first = new DrawingTabItem { Header = "First", Content = firstContent };
        using var second = new DrawingTabItem { Header = "Second", Content = secondContent };
        var source = new ObservableCollection<DrawingTabItem> { first, second };
        using var tabs = new DrawingTabControl { ItemsSource = source };
        scene.Children.Add(tabs); using var styles = AntDesignStyles.Attach(scene);
        tabs.Arrange(new Rect(0, 0, 300, 200)); Assert.AreSame(firstContent, tabs.SelectedContent);
        tabs.SelectedIndex = 1; Assert.AreSame(secondContent, tabs.SelectedContent); Assert.IsFalse(firstContent.IsDisposed);
        var original = tabs.Template; tabs.Template = null; tabs.Template = original;
        Assert.AreSame(secondContent, tabs.SelectedContent); Assert.IsNotNull(secondContent.VisualParent);
        source.Remove(second); Assert.AreSame(firstContent, tabs.SelectedContent); Assert.IsFalse(secondContent.IsDisposed);
        tabs.Dispose(); Assert.IsFalse(first.IsDisposed); Assert.IsFalse(firstContent.IsDisposed);
    }

    [TestMethod]
    public void ProgressFormatAndClockStopWhenDetached()
    {
        using var progress = new DrawingProgressBar { Value = 45, ShowProgressText = true };
        Assert.AreEqual("45%", progress.ProgressText); progress.ProgressTextFormat = "{0:0}% / {1:0}";
        Assert.AreEqual("45% / 45", progress.ProgressText);
        using var scene = new DrawingScene(null); scene.Children.Add(progress); scene.OnLoaded();
        progress.IsIndeterminate = true; Assert.AreEqual("", progress.ProgressText);
        scene.Children.Remove(progress); Assert.IsNull(progress.VisualRoot);
        progress.IsIndeterminate = false; Assert.AreEqual("45% / 45", progress.ProgressText);
    }
}
