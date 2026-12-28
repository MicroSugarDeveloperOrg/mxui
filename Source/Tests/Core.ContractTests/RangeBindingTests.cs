using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RangeBindingTests
{
    [TestMethod, DataRow("spinner"), DataRow("number"), DataRow("slider")]
    public void RangeActionsAreReplaceable(string kind)
    {
        using var scene = new DrawingScene();
        using DrawingElement element = kind switch
        {
            "spinner" => new DrawingButtonSpinner { Focusable = true },
            "number" => new DrawingNumericUpDown { Value = 0 },
            _ => new DrawingSlider { Maximum = 100, Value = 0 }
        };
        var spins = 0;
        if (element is DrawingButtonSpinner spinner) spinner.Spin += (_, _) => spins++;
        double Value() => element switch
        {
            DrawingNumericUpDown number => (double)number.Value.GetValueOrDefault(),
            DrawingSlider slider => slider.Value,
            _ => spins
        };
        scene.Content = element;
        scene.Arrange(new Rect(0, 0, 320, 120));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(element.Focus());
        var action = element is DrawingSlider ? DrawingSlider.IncreaseSmallCommand : DrawingButtonSpinner.SpinUpCommand;
        element.InputBindings.Clear();
        element.OnKeyDown(new(Key.Up));
        Assert.AreEqual(0d, Value());
        element.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8, GestureModifiers.Primary), Command = action });
        element.OnKeyDown(new(Key.F8, ModifierKeys.Cmd));
        Assert.IsTrue(Value() > 0);
        var start = Value();
        var count = 0;
        var enabled = false;
        element.CommandBindings.Add(new(action, (_, e) => { count++; e.Handled = true; }, (_, e) => e.CanExecute = enabled));
        element.OnKeyDown(new(Key.F8, ModifierKeys.Ctrl));
        Assert.AreEqual(0, count);
        enabled = true;
        element.OnKeyDown(new(Key.F8, ModifierKeys.Cmd));
        Assert.AreEqual(1, count);
        Assert.AreEqual(start, Value());
        element.CommandBindings.Clear();
        element.InputBindings.ResetToDefaults();
        element.OnKeyDown(new(Key.Up));
        Assert.IsTrue(Value() > start);
    }

    [TestMethod]
    public void DismissalBindingRespectsThePopupHostAndReset()
    {
        using var popup = new DrawingPopup { IsOpen = true };
        popup.InputBindings.Clear();
        Assert.IsFalse(popup.DismissFromKey(new(Key.Escape)));
        Assert.IsTrue(popup.IsOpen);
        popup.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F9), Command = DrawingPopup.DismissPopupCommand });
        popup.OnKeyDown(new(Key.F9));
        Assert.IsTrue(popup.IsOpen);
        Assert.IsTrue(popup.DismissFromKey(new(Key.F9)));
        Assert.IsFalse(popup.IsOpen);
        popup.IsOpen = true;
        popup.InputBindings.ResetToDefaults();
        Assert.IsTrue(popup.DismissFromKey(new(Key.Escape)));
        Assert.IsFalse(popup.IsOpen);
    }

    [TestMethod]
    public void RemovingSliderDragEndsTheGestureAndResetRestoresIt()
    {
        using var scene = new DrawingScene();
        using var slider = new DrawingSlider { Maximum = 100, IsMoveToPointEnabled = true };
        scene.Children.Add(slider);
        scene.Arrange(new Rect(0, 0, 200, 100));
        slider.Arrange(new Rect(0, 0, 200, 45));
        scene.OnLoaded();
        void Press() => slider.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 60, Y = 20, Button = MouseButton.Left });
        Press();
        Assert.IsTrue(slider.IsDragging);
        slider.Interactions.Clear();
        Assert.IsFalse(slider.IsDragging);
        Press();
        Assert.IsFalse(slider.IsDragging);
        slider.Interactions.Reset();
        Press();
        Assert.IsTrue(slider.IsDragging);
    }

    [TestMethod]
    public void NavigationBindingsRouteTheActualKeyAndReset()
    {
        Verify(new DrawingSteps(), DrawingSteps.MoveRightCommand, Key.Right);
        Verify(new DrawingPagination(), DrawingPagination.NextPageCommand, Key.PageDown);
        Verify(new DrawingRadioButton(), DrawingRadioButton.MoveRightCommand, Key.Right);
        Verify(new DrawingGridSplitter(), DrawingGridSplitter.ResizeRightCommand, Key.Right);
        Verify(new DrawingColorSpectrum(), DrawingColorSpectrum.MoveRightCommand, Key.Right);
        Verify(new DrawingColorGradientBar(), DrawingColorGradientBar.MoveRightCommand, Key.Right);
        Verify(new DrawingDrawerResizeThumb(), DrawingDrawerResizeThumb.ResizeRightCommand, Key.Right);
        Verify(new DrawingSplitView(), DrawingSplitView.DismissPaneCommand, Key.Escape);
        Verify(new DrawingSplitButton(), DrawingSplitButton.OpenDropDownCommand, Key.F4);

        Verify(new DrawingComboBox(), DrawingComboBox.ToggleDropDownCommand, Key.F4);
        Verify(new DrawingSegmented(), DrawingSegmented.SegmentMoveRightCommand, Key.Right);
        Verify(new DrawingScrollViewer(), DrawingScrollViewer.MoveRightCommand, Key.Right);
        Verify(new DrawingDatePicker(), DrawingPickerBase.TogglePopupCommand, Key.F4);
        Verify(new DrawingToolBar(), DrawingToolBar.MoveRightCommand, Key.Right);
        Verify(new DrawingMenuItem(), DrawingMenuItem.MoveRightCommand, Key.Right);
        Verify(new DrawingTreeSelect(), DrawingTreeSelect.OpenTreeCommand, Key.Down);
        Verify(new DrawingBreadcrumb(), DrawingBreadcrumb.MoveRightCommand, Key.Right);
        Verify(new DrawingNativeViewHost(), DrawingNativeViewHost.NavigateNativeCommand, Key.Tab);
        Verify(new DrawingImagePreview(), DrawingImagePreview.MoveRightCommand, Key.Right);

        static void Verify(DrawingElement control, RoutedCommand command, Key original)
        {
            using var owner = control;
            var seen = new List<Key>();
            var enabled = true;
            owner.CommandBindings.Add(new(command, (_, e) => { seen.Add(e.Key!.Key); e.Handled = true; },
                (_, e) => e.CanExecute = enabled));
            owner.OnKeyDown(new(original));
            owner.InputBindings.Clear();
            owner.OnKeyDown(new(original));
            owner.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F9, GestureModifiers.Primary), Command = command });
            owner.OnKeyDown(new(Key.F9, ModifierKeys.Cmd));
            enabled = false;
            owner.OnKeyDown(new(Key.F9, ModifierKeys.Ctrl));
            enabled = true;
            owner.InputBindings.ResetToDefaults();
            owner.OnKeyDown(new(original));
            CollectionAssert.AreEqual(new[] { original, Key.F9, original }, seen, owner.GetType().Name);
        }
    }
}
