using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingCursorStyleTests
{
    private static PointerEventArgs Mouse(double x = 10, double y = 10) =>
        new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = 1 };

    [TestMethod]
    public void DisabledButtonUsesStyleWithoutReceivingInputOrChildCursor()
    {
        using var scene = new DrawingScene(null);
        using var theme = new AntDesignTheme().Attach(scene);
        using var button = new DrawingButton { Width = 100, Height = 50,
            Content = new DrawingTextBlock { Text = "content", Cursor = CursorShape.Cross } };
        scene.Content = button; scene.Measure(200, 100); scene.Arrange(new Rect(0, 0, 200, 100)); scene.UpdateLayout();
        scene.OnLoaded(); scene.OnPointerMoved(Mouse());
        button.IsEnabled = false;
        Assert.AreEqual(CursorShape.No, button.Cursor);
        Assert.AreEqual(CursorShape.No, scene.CurrentCursor);
        Assert.AreNotSame(button, scene.HitTest(new Point(10, 10)));
        var clicks = 0; button.Click += (_, _) => clicks++;
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 1, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 10, Y = 10, PointerId = 1, Button = MouseButton.Left });
        Assert.AreEqual(0, clicks); Assert.IsNull(scene.CapturedElement);
        button.Content = "plain"; button.IsEnabled = true;
        Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
        button.IsVisible = false; Assert.IsNull(scene.CurrentCursor);
    }

    [TestMethod]
    public void CommandAndInheritedDisabledStatesRefreshStationaryMouse()
    {
        using var scene = new DrawingScene(null);
        using var theme = new AntDesignTheme().Attach(scene);
        using var panel = new DrawingGrid();
        var enabled = true;
        var command = new Command(() => { }, () => enabled);
        using var button = new DrawingButton { Width = 100, Height = 50, Command = command };
        panel.Children.Add(button); scene.Content = panel;
        scene.Measure(200, 100); scene.Arrange(new Rect(0, 0, 200, 100)); scene.UpdateLayout(); scene.OnLoaded();
        scene.OnPointerMoved(Mouse()); Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
        enabled = false; command.RaiseCanExecuteChanged(); Assert.AreEqual(CursorShape.No, scene.CurrentCursor);
        enabled = true; command.RaiseCanExecuteChanged(); Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
        panel.IsEnabled = false; Assert.AreEqual(CursorShape.No, scene.CurrentCursor);
        panel.IsEnabled = true; Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
    }

    [TestMethod]
    public void ThirdPartyDisabledStyleAndLocalValueTakePrecedence()
    {
        using var scene = new DrawingScene(null);
        using var theme = new AntDesignTheme().Attach(scene);
        using var button = new DrawingButton { Width = 100, Height = 50, IsEnabled = false };
        var selector = DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForState("disabled"));
        scene.Styles.Add(new DrawingStyleSheet(new[] { new DrawingStyleRule(selector,
            new[] { new DrawingStyleSetter(DrawingElement.CursorProperty, CursorShape.Help) }) }));
        scene.Content = button; scene.Measure(200, 100); scene.Arrange(new Rect(0, 0, 200, 100)); scene.UpdateLayout();
        scene.OnPointerMoved(Mouse()); Assert.AreEqual(CursorShape.Help, scene.CurrentCursor);
        button.Cursor = CursorShape.Arrow; Assert.AreEqual(CursorShape.Arrow, scene.CurrentCursor);
        button.ClearValue(DrawingElement.CursorProperty); Assert.AreEqual(CursorShape.Help, scene.CurrentCursor);
        scene.Styles.Clear(); Assert.AreEqual(CursorShape.No, scene.CurrentCursor);
    }

    [TestMethod]
    public void IndependentThemesHaveNormalAndDisabledCursors()
    {
        using var scene = new DrawingScene(null);
        using var theme = new AntDesignTheme().Attach(scene);
        DrawingControl[] controls = { new DrawingToggleButton(), new DrawingCheckBox(), new DrawingRadioButton(),
            new DrawingSwitch(), new DrawingTabHeader(), new DrawingComboBox(), new DrawingMultiSelect(),
            new DrawingSlider(), new DrawingSegmented(), new DrawingSegmentedItem(), new DrawingThumb(),
            new DrawingTextBox(), new DrawingNumericUpDown(), new DrawingDatePicker(), new DrawingDateRangePicker(), new DrawingTimePicker() };
        foreach (var control in controls)
        {
            scene.Content = control; scene.Measure(400, 100); scene.Arrange(new Rect(0, 0, 400, 100)); scene.UpdateLayout();
            Assert.IsNotNull(control.Cursor, control.GetType().Name);
            control.IsEnabled = false;
            Assert.AreEqual(CursorShape.No, control.Cursor, control.GetType().Name);
            scene.Content = null; control.Dispose();
        }
    }

    [TestMethod]
    public void DisabledMetadataRespectsTransformsVisibilityAndVisualOrder()
    {
        using var scene = new DrawingScene(null);
        using var bottom = new DrawingButton { Cursor = CursorShape.Hand };
        using var top = new DrawingButton { IsEnabled = false, Cursor = CursorShape.No,
            RenderTransform = MicroSugar.Mxui.Rendering.DrawingTransform.Translation(20, 0) };
        scene.Arrange(new Rect(0, 0, 200, 100));
        scene.Children.Add(bottom); scene.Children.Add(top);
        bottom.Arrange(new Rect(0, 0, 100, 50)); top.Arrange(new Rect(0, 0, 50, 50));
        scene.OnPointerMoved(Mouse(30)); Assert.AreEqual(CursorShape.No, scene.CurrentCursor);
        Assert.AreSame(bottom, scene.HitTest(new Point(30, 10)));
        scene.OnPointerMoved(Mouse(10)); Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
        top.IsHitTestVisible = false;
        scene.OnPointerMoved(Mouse(30)); Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
        scene.OnPointerExited(); Assert.IsNull(scene.CurrentCursor);
    }

    [TestMethod]
    public void DisabledCursorDoesNotEscapeAnAncestorClip()
    {
        using var scene = new DrawingScene(null);
        using var bottom = new DrawingButton { Cursor = CursorShape.Hand };
        using var clip = new DrawingPanel { ClipToBounds = true };
        using var disabled = new DrawingButton { Cursor = CursorShape.No, IsEnabled = false };
        scene.Arrange(new Rect(0, 0, 200, 100));
        scene.Children.Add(bottom); scene.Children.Add(clip); clip.Children.Add(disabled);
        bottom.Arrange(new Rect(0, 0, 100, 50)); clip.Arrange(new Rect(0, 0, 30, 50));
        disabled.Arrange(new Rect(0, 0, 100, 50));
        scene.OnPointerMoved(Mouse(20)); Assert.AreEqual(CursorShape.No, scene.CurrentCursor);
        scene.OnPointerMoved(Mouse(40)); Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
    }
}
