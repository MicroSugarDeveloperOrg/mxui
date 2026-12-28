using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TextTypographyContractTests
{
    [TestMethod]
    public void FontFeaturesParseCssLikeSettingsAndLastSettingWins()
    {
        var features = FontFeatureCollection.Parse("liga=0, +kern, -calt, smcp, ss01=2, liga=on");
        CollectionAssert.AreEqual(new[] { "kern", "calt", "smcp", "ss01", "liga" }, features.Select(feature => feature.Tag).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 0, 1, 2, 1 }, features.Select(feature => feature.Value).ToArray());
        Assert.AreEqual("\"kern\" 1, \"calt\" 0, \"smcp\" 1, \"ss01\" 2, \"liga\" 1", features.ToCss());
        Assert.AreEqual(features, FontFeatureCollection.Parse("kern,calt=0,smcp,ss01=2,liga"));
        Assert.ThrowsExactly<ArgumentException>(() => FontFeatureCollection.Parse("lig"));
        Assert.ThrowsExactly<FormatException>(() => FontFeatureCollection.Parse("liga=x"));
    }

    [TestMethod]
    public void DescriptorDerivationKeepsTypographyAndParticipatesInEquality()
    {
        var plain = new FontDescriptor("Arial", 10);
        var styled = plain.WithTypography(FontStretch.Condensed, 2, FontFeatureCollection.Parse("smcp"));
        Assert.AreNotEqual(plain, styled);
        Assert.AreEqual(plain, plain.WithTypography(FontStretch.Normal, 0, null));
        var derived = styled.WithFontSize(20).WithWeight(FontWeight.Bold).WithStyle(FontStyle.Italic);
        Assert.AreEqual(FontStretch.Condensed, derived.Stretch);
        Assert.AreEqual(2d, derived.LetterSpacing);
        Assert.AreEqual(1, derived.Features.Count);
        var scaled = styled.Scale(1.5);
        Assert.AreEqual(15d, scaled.FontSize); Assert.AreEqual(3d, scaled.LetterSpacing);
        Assert.AreNotEqual(new TextLayoutRequest("a", plain), new TextLayoutRequest("a", styled));
        Assert.AreNotEqual(new TextLayoutRequest("a", plain), new TextLayoutRequest("a", plain) { LineSpacing = 4 });
        Assert.AreEqual(new TextLayoutRequest("a", styled) { LineSpacing = 4 }, new TextLayoutRequest("a", styled) { LineSpacing = 4 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plain.WithTypography((FontStretch)10, 0, null));
    }

    [TestMethod]
    public void TextBlocksInheritTypographyAndScaleSpacingWithSystemText()
    {
        using var panel = new DrawingPanel { FontStretch = FontStretch.Expanded, LetterSpacing = 1.5, FontFeatures = FontFeatureCollection.Parse("tnum") };
        using var text = new DrawingTextBlock { FontSize = 10 };
        panel.Children.Add(text);
        Assert.AreEqual(FontStretch.Expanded, text.TextStyle.Stretch);
        Assert.AreEqual(1.5, text.TextStyle.LetterSpacing);
        Assert.AreEqual("tnum", text.TextStyle.Features.Single().Tag);
        panel.SystemTextScale = 2;
        Assert.AreEqual(20d, text.TextStyle.FontSize); Assert.AreEqual(3d, text.TextStyle.LetterSpacing);
    }

    [TestMethod]
    public void MarkupSetsTypographyWithStaticLiterals()
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-typography-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Concat(new[] { typeof(DrawingPanel).Assembly.Location, typeof(BindableObject).Assembly.Location }).Distinct();
            var context = Path.Combine(root, "types.txt");
            File.WriteAllLines(context, references.Select(path => "R|" + path));
            var result = BuiltInCompilerMetadataContractTests.Compile("""
                <DrawingScene xmlns="urn:mxui:drawing">
                  <DrawingTextBlock Text="Ab" LetterSpacing="1.5" LineSpacing="4" FontStretch="Condensed" FontFeatures="liga=0, smcp" />
                </DrawingScene>
                """, discoveryContext: context);
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "FontFeatureCollection.Parse(");
            StringAssert.Contains(result.Generated, "FontStretch.Condensed");
            StringAssert.Contains(result.Generated, "LineSpacing");
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void InlinesOverrideAndInheritTypography()
    {
        using var text = new DrawingTextBlock { LetterSpacing = 1 };
        text.Inlines!.Add(new DrawingRun { Text = "a" });
        text.Inlines.Add(new DrawingRun { Text = "b", LetterSpacing = 4, FontFeatures = FontFeatureCollection.Parse("smcp") });
        var runs = text.RichText!.Runs;
        Assert.AreEqual(4d, runs.Single(run => run.Text == "b").Style.Font!.LetterSpacing);
        Assert.AreEqual("smcp", runs.Single(run => run.Text == "b").Style.Font!.Features.Single().Tag);
    }
}
