using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ColorControlStandardContractTests
{
    [TestMethod]
    public void SpectrumComponentsChooseThePlottedPairAndRangesLimitInput()
    {
        var spectrum = new DrawingColorSpectrum { Components = ColorSpectrumComponents.HueValue };
        Assert.AreEqual(HsvComponent.Saturation, spectrum.ThirdComponent);
        spectrum.SetHsv(0, .5, 1);
        Assert.IsTrue(spectrum.SetPosition(.5, .25));
        Assert.AreEqual(179.5, spectrum.Hue, .01, "First component is hue across the full 0..359 range.");
        Assert.AreEqual(.25, spectrum.Value, .0001);
        Assert.AreEqual(.5, spectrum.Saturation, .0001, "The third component stays fixed.");

        spectrum.MinValue = 50; spectrum.MaxValue = 70;
        Assert.AreEqual(.5, spectrum.Value, .0001, "Narrowing the range clamps the current value.");
        spectrum.SetPosition(0, 1);
        Assert.AreEqual(.7, spectrum.Value, .0001, "Positions map into the limited range.");
        Assert.AreEqual(new HsvColor(0, .5, .7).V, spectrum.HsvColor.V, .0001);
    }

    [TestMethod]
    public void SpectrumColorChangedCarriesOldAndNewColorsAndHsvColorIsTwoWay()
    {
        var spectrum = new DrawingColorSpectrum();
        var changes = new List<(Color Old, Color New)>();
        spectrum.ColorChanged += (_, e) => changes.Add((e.OldColor, e.NewColor));
        spectrum.SelectedColor = Colors.Red;
        Assert.AreEqual((Colors.Black, Colors.Red), changes[^1]);
        Assert.AreEqual(0, spectrum.HsvColor.H, .01); Assert.AreEqual(1, spectrum.HsvColor.S, .01);
        spectrum.HsvColor = new HsvColor(240, 1, 1);
        Assert.AreEqual(Colors.Blue, spectrum.SelectedColor);
        Assert.AreEqual((Colors.Red, Colors.Blue), changes[^1]);
    }

    [TestMethod]
    public void RingSpectrumMapsAngleToHueAndRadiusToTheSecondComponent()
    {
        using var scene = new DrawingScene(null);
        var spectrum = new DrawingColorSpectrum { Components = ColorSpectrumComponents.HueSaturation, Shape = ColorSpectrumShape.Ring, Width = 200, Height = 200 };
        scene.Children.Add(spectrum); scene.OnLoaded(); spectrum.Arrange(new Rect(0, 0, 200, 200));
        Assert.IsTrue(spectrum.IsRing);
        spectrum.SetValue(DrawingColorSpectrum.ValueProperty, 1d);
        spectrum.OnPointerPressed(new Input.PointerEventArgs(Input.PointerPhase.Pressed, Input.PointerDeviceType.Touch) { X = 100, Y = 50, PointerId = 1 });
        Assert.AreEqual(90, spectrum.Hue, 1, "Straight up is 90 degrees.");
        Assert.AreEqual(.5, spectrum.Saturation, .02, "Half the radius is half saturation.");
        spectrum.Components = ColorSpectrumComponents.SaturationValue;
        Assert.IsFalse(spectrum.IsRing, "Pairs without hue on the angle keep the box.");
    }

    [TestMethod]
    public void SliderColorModelAndComponentSelectTheEditedChannel()
    {
        var slider = new DrawingColorSlider { SelectedColor = Color.FromRgb(10, 20, 30) };
        slider.ColorModel = ColorModel.Rgba; slider.ColorComponent = ColorChannel.Component2;
        Assert.AreEqual(Media.ColorComponent.Green, slider.Component);
        Assert.AreEqual(20, slider.Value);
        slider.ColorModel = ColorModel.Hsva;
        Assert.AreEqual(Media.ColorComponent.Saturation, slider.Component);
        slider.ColorComponent = ColorChannel.Alpha;
        Assert.AreEqual(Media.ColorComponent.Alpha, slider.Component);

        var changes = 0; slider.ColorChanged += (_, e) => { changes++; Assert.AreNotEqual(e.OldColor, e.NewColor); };
        slider.ColorModel = ColorModel.Rgba; slider.ColorComponent = ColorChannel.Component1; slider.IsRoundingEnabled = true;
        slider.Value = 99.6;
        Assert.AreEqual(99.6, slider.Value, "The slider keeps its position; the color uses whole steps.");
        Assert.AreEqual((byte)100, slider.SelectedColor.R);
        Assert.IsTrue(changes > 0);
    }

    [TestMethod]
    public void PerceptiveAndAlphaVisibleChangeOnlyTheRamp()
    {
        var slider = new DrawingColorSlider { Component = Media.ColorComponent.Saturation, SelectedColor = Color.FromHsv(0, .5, .2, 128) };
        var dim = (LinearGradientBrush)slider.RampBrush!;
        slider.IsPerceptive = true;
        var bright = (LinearGradientBrush)slider.RampBrush!;
        Assert.IsTrue(bright.GradientStops[^1].Color.R > dim.GradientStops[^1].Color.R, "Perceptive ramps use full value.");
        Assert.AreEqual((byte)255, bright.GradientStops[^1].Color.A);
        slider.IsAlphaVisible = true;
        Assert.AreEqual((byte)128, ((LinearGradientBrush)slider.RampBrush!).GradientStops[^1].Color.A);
        Assert.AreEqual(.5, slider.Value, .01, "The value itself is unchanged.");
    }

    [TestMethod]
    public void PreviewerHsvAccentsAndEvents()
    {
        var previewer = new DrawingColorPreviewer();
        Color? seen = null; previewer.ColorChanged += (_, e) => seen = e.NewColor;
        previewer.HsvColor = new HsvColor(120, 1, .5);
        Assert.AreEqual(Color.FromHsv(120, 1, .5), previewer.Color);
        Assert.AreEqual(previewer.Color, seen);
        Assert.IsTrue(previewer.GetAccentColor(1).G > previewer.Color.G);
        Assert.IsTrue(previewer.GetAccentColor(-1).G < previewer.Color.G);
    }

    [TestMethod]
    public void ColorViewSectionsHexAlphaPositionAndSpectrumSettingsReachTheTemplate()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var view = new DrawingColorView(); scene.Children.Add(view);
        var names = view.TemplateNameScope!;
        view.IsColorSpectrumSliderVisible = false; view.IsColorModelVisible = false;
        Assert.IsFalse(names.Get<DrawingColorSlider>("PART_Hue").IsVisible);
        Assert.IsFalse(names.Get<DrawingComboBox>("PART_Format").IsVisible);
        view.ColorSpectrumComponents = ColorSpectrumComponents.HueValue; view.MaxValue = 80;
        var spectrum = names.Get<DrawingColorSpectrum>("PART_Spectrum");
        Assert.AreEqual(ColorSpectrumComponents.HueValue, spectrum.Components);
        Assert.AreEqual(80, spectrum.MaxValue);

        view.SelectedColor = Color.FromArgb(0x80, 0x11, 0x22, 0x33);
        Assert.AreEqual("#80112233", view.Text);
        view.HexInputAlphaPosition = AlphaComponentPosition.Trailing;
        Assert.AreEqual("#11223380", view.Text);
        view.Text = "#44556677"; Assert.IsTrue(view.CommitText());
        Assert.AreEqual(Color.FromArgb(0x77, 0x44, 0x55, 0x66), view.SelectedColor);
        Assert.AreEqual(view.SelectedColor, Color.FromHsv(view.HsvColor.H, view.HsvColor.S, view.HsvColor.V, (byte)Math.Round(view.HsvColor.A * 255)));
    }
}
