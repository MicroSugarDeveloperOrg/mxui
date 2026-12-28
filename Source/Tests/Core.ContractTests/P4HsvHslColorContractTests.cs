using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: HsvColor / HslColor value types over Color's existing HSV / HSL conversions.</summary>
[TestClass]
public class P4HsvHslColorContractTests
{
    [TestMethod]
    public void ConvertsThroughColorAndKeepsHueAtZeroSaturation()
    {
        var red = HsvColor.FromColor(Colors.Red);
        Assert.AreEqual(0, red.H, 1e-9); Assert.AreEqual(1, red.S, 1e-9); Assert.AreEqual(1, red.V, 1e-9);
        Assert.AreEqual(Colors.Red, red.ToColor());

        var grey = new HsvColor(210, 0, 0.5);
        Assert.AreEqual(210, grey.H, "The hue survives where an 8-bit Color would lose it.");
        Assert.AreEqual(grey.ToColor().R, grey.ToColor().B);

        var hsl = new HslColor(120, 1, 0.5);
        Assert.AreEqual(Color.FromHsl(120, 1, 0.5), hsl.ToColor());
        var roundTrip = hsl.ToHsv().ToHsl();
        Assert.AreEqual(hsl.H, roundTrip.H, 1e-9); Assert.AreEqual(hsl.S, roundTrip.S, 1e-9); Assert.AreEqual(hsl.L, roundTrip.L, 1e-9);
        Assert.AreEqual(380 % 360, new HsvColor(380, 1, 1).H, "Hue wraps.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HsvColor(0, 1.5, 1));
    }

    [TestMethod]
    public void ParsesCssAndPlainForms()
    {
        Assert.AreEqual(new HsvColor(210, 0.8, 0.5), HsvColor.Parse("hsv(210, 80%, 50%)"));
        Assert.AreEqual(new HsvColor(210, 0.8, 0.5, 0.25), HsvColor.Parse("hsva(210, 80%, 50%, 0.25)"));
        Assert.AreEqual(new HslColor(10, 0.2, 0.3), HslColor.Parse("10, 0.2, 0.3"));
        Assert.ThrowsExactly<FormatException>(() => HslColor.Parse("hsl(1, 2)"));
    }
}
