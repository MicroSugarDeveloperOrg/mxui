using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Core NumericUpDown affordances (InnerLeft/RightContent, ShowButtonSpinner) usable by any theme.</summary>
[TestClass]
public class DrawingNumericUpDownAffordanceContractTests
{
    [TestMethod]
    public void SpinnerVisibilityFollowsTheSwitchInputStateAndReadOnly()
    {
        using var number = new DrawingNumericUpDown();
        Assert.IsTrue(number.IsButtonSpinnerVisible);
        number.IsReadOnly = true; Assert.IsFalse(number.IsButtonSpinnerVisible, "Read-only numbers offer no spinner.");
        number.IsReadOnly = false; number.ShowButtonSpinner = false; Assert.IsFalse(number.IsButtonSpinnerVisible);
        number.ShowButtonSpinner = true; number.IsEnabled = false; Assert.IsFalse(number.IsButtonSpinnerVisible);
        number.IsEnabled = true; Assert.IsTrue(number.IsButtonSpinnerVisible);
    }

    [TestMethod]
    public void InputNumberAssistAliasesAreTheCoreProperties()
    {
        using var number = new DrawingNumericUpDown();
        InputNumberAssist.SetPrefix(number, "$"); InputNumberAssist.SetSuffix(number, "kg"); InputNumberAssist.SetShowControls(number, false);
        Assert.AreEqual("$", number.InnerLeftContent); Assert.AreEqual("kg", number.InnerRightContent); Assert.IsFalse(number.ShowButtonSpinner);
    }

    [TestMethod]
    public void ACoreOnlyTemplateSpinsThroughTheExistingParts()
    {
        var template = new DrawingControlTemplate(_ =>
        {
            var dock = new DrawingDockPanel();
            var up = new DrawingButton { Content = "+" }; DrawingDockPanel.SetDock(up, Dock.Right);
            var down = new DrawingButton { Content = "-" }; DrawingDockPanel.SetDock(down, Dock.Right);
            var suffix = new DrawingContentPresenter(); DrawingDockPanel.SetDock(suffix, Dock.Right);
            dock.Children.Add(up); dock.Children.Add(down); dock.Children.Add(suffix); dock.Children.Add(new DrawingTextBox());
            return dock;
        }, context =>
        {
            var dock = (DrawingDockPanel)context.Root;
            context.RegisterName("PART_IncreaseButton", dock.Children[0]); context.RegisterName("PART_DecreaseButton", dock.Children[1]);
            context.RegisterName("PART_Suffix", dock.Children[2]); context.RegisterName("PART_TextBox", dock.Children[3]);
            context.Bind((DrawingElement)dock.Children[0], DrawingElement.IsVisibleProperty, DrawingNumericUpDown.IsButtonSpinnerVisibleProperty);
            context.Bind((DrawingElement)dock.Children[1], DrawingElement.IsVisibleProperty, DrawingNumericUpDown.IsButtonSpinnerVisibleProperty);
            context.Bind((DrawingElement)dock.Children[2], DrawingContentPresenter.ContentProperty, DrawingNumericUpDown.InnerRightContentProperty);
        });
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var number = new DrawingNumericUpDown { Template = template, Value = 5, Increment = 1, InnerRightContent = "kg", Width = 200, Height = 32 };
        scene.Children.Add(number); number.Arrange(new Rect(0, 0, 200, 32)); number.UpdateLayout();
        var names = number.TemplateNameScope!;
        Assert.AreEqual("kg", names.Get<DrawingContentPresenter>("PART_Suffix").Content);
        var up = names.Get<DrawingButton>("PART_IncreaseButton");
        Assert.IsTrue(up.IsVisible);
        up.OnClick();
        Assert.AreEqual(6m, number.Value, "The existing PART_IncreaseButton wiring spins.");
        number.ShowButtonSpinner = false; number.UpdateLayout();
        Assert.IsFalse(up.IsVisible);
        scene.Children.Remove(number);
    }
}
