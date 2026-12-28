using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: ButtonSpinner (content with increase / decrease buttons raising Spin).</summary>
[TestClass]
public class P4ButtonSpinnerContractTests
{
    private static (DrawingScene Scene, IDisposable Styles, DrawingButtonSpinner Spinner, List<SpinDirection> Spins) Create()
    {
        var scene = new DrawingScene(null); var styles = AntDesignStyles.Attach(scene);
        var spinner = new DrawingButtonSpinner { Content = new DrawingTextBox { Text = "5" }, Width = 160 };
        var spins = new List<SpinDirection>(); spinner.Spin += (_, e) => spins.Add(e.Direction);
        scene.Children.Add(spinner); scene.Arrange(new Rect(0, 0, 300, 100)); spinner.Arrange(new Rect(0, 0, 160, 32)); scene.OnLoaded(); scene.UpdateLayout();
        return (scene, styles, spinner, spins);
    }

    [TestMethod]
    public void ButtonsRaiseSpinAndValidDirectionsDisableThem()
    {
        var (scene, styles, spinner, spins) = Create();
        using (scene) using (styles) using (spinner)
        {
            var up = spinner.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton");
            var down = spinner.TemplateNameScope.Get<DrawingRepeatButton>("PART_DecreaseButton");
            up.OnClick(); down.OnClick();
            CollectionAssert.AreEqual(new[] { SpinDirection.Increase, SpinDirection.Decrease }, spins);

            spinner.ValidSpinDirection = ValidSpinDirections.Increase;
            Assert.IsTrue(spinner.CanIncrease); Assert.IsFalse(spinner.CanDecrease);
            Assert.IsFalse(down.IsEnabled, "The decrease button follows CanDecrease.");
            Assert.IsFalse(spinner.TrySpin(SpinDirection.Decrease));
            spinner.AllowSpin = false;
            Assert.IsFalse(spinner.CanIncrease); Assert.IsFalse(spinner.TrySpin(SpinDirection.Increase));
            Assert.AreEqual(2, spins.Count);
        }
    }

    [TestMethod]
    public void ArrowKeysSpinAndLocationMovesTheButtons()
    {
        var (scene, styles, spinner, spins) = Create();
        using (scene) using (styles) using (spinner)
        {
            var box = (DrawingTextBox)spinner.Content!;
            scene.OnGotFocus(EventArgs.Empty); box.Focus();
            scene.OnKeyDown(new KeyEventArgs(Key.Up)); scene.OnKeyDown(new KeyEventArgs(Key.Down));
            CollectionAssert.AreEqual(new[] { SpinDirection.Increase, SpinDirection.Decrease }, spins);

            var buttons = spinner.TemplateNameScope!.Get<DrawingGrid>("PART_Spinner");
            Assert.IsTrue(buttons.LayoutRect.X > 100, "Buttons on the right by default.");
            spinner.ButtonSpinnerLocation = SpinnerLocation.Left; scene.UpdateLayout();
            Assert.AreEqual(Dock.Left, spinner.SpinnerDock);
            Assert.IsTrue(buttons.LayoutRect.X < 10, "Buttons on the left.");
            spinner.ShowButtonSpinner = false; scene.UpdateLayout();
            Assert.IsFalse(buttons.IsVisible);
        }
    }

    [TestMethod]
    public void ButtonSpinnerMarkupCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingButtonSpinner xmlns="urn:mxui:drawing" ButtonSpinnerLocation="Left" ValidSpinDirection="Increase" AllowSpin="True" ShowButtonSpinner="True">
              <DrawingTextBox Text="1" />
            </DrawingButtonSpinner>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
