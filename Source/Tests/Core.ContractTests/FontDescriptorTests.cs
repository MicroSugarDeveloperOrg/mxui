using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FontDescriptorTests
{
    [TestMethod]
    public void DefaultsRequestApplicationFontWithExplicitSystemOptOut()
    {
        var style = new FontDescriptor();
        Assert.IsNull(style.FontFamily);
        Assert.AreEqual(FontFamily.Application, style.Family);
        Assert.AreNotEqual(FontFamily.System, style.Family);
        Assert.AreEqual(14d, style.FontSize);
        Assert.AreEqual(FontWeight.Normal, style.Weight);
        Assert.AreEqual(FontStyle.Normal, style.Style);
        Assert.AreEqual(FontFamily.Application, new FontDescriptor(null).Family);
    }

    [TestMethod]
    public void ValuesAreRetained()
    {
        var style = new FontDescriptor("Example Sans", 18, FontWeight.Bold, FontStyle.Italic);
        Assert.AreEqual("Example Sans", style.FontFamily);
        Assert.AreEqual(FontFamily.Installed("Example Sans"), style.Family);
        Assert.AreEqual(18d, style.FontSize);
        Assert.AreEqual(FontWeight.Bold, style.Weight);
        Assert.AreEqual(FontStyle.Italic, style.Style);
    }

    [TestMethod]
    public void FontFamilyRetainsOrderedSourcesAndParticipatesInLayoutIdentity()
    {
        var family = FontFamily.Embedded("app-body")
            .WithFallback(new FontFamilySource(FontFamilySourceKind.Installed, "Example Sans"));
        var equivalent = FontFamily.Embedded("app-body")
            .WithFallback(new FontFamilySource(FontFamilySourceKind.Installed, "Example Sans"));
        Assert.AreEqual(family, equivalent);
        Assert.AreEqual("Example Sans", FontDescriptor.ForFamily(family).FontFamily);
        var first = new MicroSugar.Mxui.Rendering.TextLayoutRequest("hello", FontDescriptor.ForFamily(family));
        var second = new MicroSugar.Mxui.Rendering.TextLayoutRequest("hello", FontDescriptor.ForFamily(equivalent));
        var different = new MicroSugar.Mxui.Rendering.TextLayoutRequest("hello",
            FontDescriptor.ForFamily(FontFamily.Installed("Example Sans")));
        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreNotEqual(first, different);
    }

    [TestMethod]
    public void InvalidValuesAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new FontDescriptor(""));
        foreach (var size in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontDescriptor(fontSize: size));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontDescriptor(weight: (FontWeight)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontDescriptor(style: (FontStyle)99));
    }
}
