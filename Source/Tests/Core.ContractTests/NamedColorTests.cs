using System.Reflection;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard named colours: Colors matches the CSS / WPF table that Color.ParseCss reads, and Brushes mirrors it.</summary>
[TestClass]
public sealed class NamedColorTests
{
    private static readonly FieldInfo[] ColorFields = typeof(Colors).GetFields(BindingFlags.Public | BindingFlags.Static);

    [TestMethod]
    public void EveryNamedColorMatchesItsCssValue()
    {
        Assert.AreEqual(141, ColorFields.Length, "The standard set (140 named colours and Transparent).");
        foreach (var field in ColorFields)
        {
            var color = (Color)field.GetValue(null)!;
            Assert.AreEqual(Color.ParseCss(field.Name.ToLowerInvariant()), color, field.Name);
        }
        Assert.AreEqual(Color.FromRgb(169, 169, 169), Colors.DarkGray, "DarkGray is the standard #A9A9A9.");
    }

    [TestMethod]
    public void BrushesMirrorColors()
    {
        var brushes = typeof(Brushes).GetFields(BindingFlags.Public | BindingFlags.Static).ToDictionary(field => field.Name);
        foreach (var field in ColorFields)
        {
            Assert.IsTrue(brushes.TryGetValue(field.Name, out var brush), field.Name);
            Assert.AreEqual((Color)field.GetValue(null)!, ((SolidColorBrush)brush!.GetValue(null)!).Color, field.Name);
        }
        Assert.AreEqual(ColorFields.Length, brushes.Count);
    }

    [TestMethod]
    public void StandardStaticValues()
    {
        Assert.AreEqual(Size.Infinite, Size.Infinity);
        Assert.AreEqual(new MicroSugar.Mxui.Rendering.RelativePoint(1, 1, MicroSugar.Mxui.Rendering.RelativeUnit.Relative), MicroSugar.Mxui.Rendering.RelativePoint.BottomRight);
    }
}
