using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 batch 6: color controls (renames, ColorSlider component resolution, PaletteColors).</summary>
[TestClass]
public class P4ColorContractTests
{
    [TestMethod]
    public void ConvertedColorPageCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing">
              <DrawingColorView SelectedColor="#FF336699" Format="Hsb" IsPaletteVisible="False" IsHexVisible="True" IsSpectrumVisible="True" />
              <DrawingColorPicker SelectedColor="Red" Format="Rgb" />
              <DrawingColorSpectrum SelectedColor="Blue" />
              <DrawingColorSlider Component="Saturation" SelectedColor="Green" />
              <DrawingColorSlider Component="Blue" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void PaletteColorsBecomeAPalette()
    {
        using var view = new DrawingColorView();
        view.PaletteColors = new[] { Colors.Red, Colors.Blue };
        Assert.AreEqual(2, view.Palette!.Count);
        CollectionAssert.AreEqual(new[] { Colors.Red, Colors.Blue }, view.PaletteColors!.ToList());
        view.PaletteColors = null;
        Assert.IsNull(view.Palette);
    }
}
