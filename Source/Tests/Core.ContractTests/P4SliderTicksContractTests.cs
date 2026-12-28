using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: Slider.Ticks / TickPlacement (explicit ticks drive snapping, keyboard steps and tick marks).</summary>
[TestClass]
public class P4SliderTicksContractTests
{
    [TestMethod]
    public void TicksAndPlacementCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingSlider xmlns="urn:mxui:drawing" Minimum="0" Maximum="100" Ticks="0, 10 25,60" TickPlacement="BottomRight" IsSnapToTickEnabled="True" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        CollectionAssert.AreEqual(new[] { 0d, 10, 25, 60 }, DoubleCollection.Parse("0, 10 25,60").ToArray());
    }

    [TestMethod]
    public void ExplicitTicksReplaceTheFrequencyGridForSnapping()
    {
        var slider = new DrawingSlider { Minimum = 0, Maximum = 100, TickFrequency = 10, IsSnapToTickEnabled = true };
        slider.SetInteractiveValue(33);
        Assert.AreEqual(30, slider.Value, "Without Ticks the frequency grid applies.");
        slider.Ticks = new DoubleCollection([0, 25, 60]);
        slider.SetInteractiveValue(33);
        Assert.AreEqual(25, slider.Value);
        slider.SetInteractiveValue(90);
        Assert.AreEqual(100, slider.Value, "Maximum stays reachable.");
        CollectionAssert.AreEqual(new[] { 0d, 25, 60 }, slider.TickValues().ToArray());
        slider.Ticks = null;
        Assert.AreEqual(11, slider.TickValues().Count, "Frequency grid 0..100 step 10.");
    }

    [TestMethod]
    public void ArrowKeysMoveBetweenExplicitTicks()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 60));
        using var slider = new DrawingSlider { Minimum = 0, Maximum = 100, SmallChange = 1, IsSnapToTickEnabled = true, Ticks = new DoubleCollection([20, 50, 80]) };
        scene.Children.Add(slider); slider.Arrange(new Rect(0, 0, 300, 32));
        scene.OnGotFocus(EventArgs.Empty); slider.Focus();
        slider.Value = 20;
        slider.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(50, slider.Value);
        slider.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(80, slider.Value);
        slider.OnKeyDown(new KeyEventArgs(Key.Left));
        Assert.AreEqual(50, slider.Value);
    }
}
