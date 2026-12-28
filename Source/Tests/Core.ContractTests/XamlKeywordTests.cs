using System.Reflection;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>XAML keywords NaN / Auto / Infinity compile to each property's declared meaning ([XamlKeywords]).</summary>
[TestClass]
public sealed class XamlKeywordTests
{
    private static string Compiles(string xaml)
    {
        var result = TemplatePartAliasContractTests.Compile(xaml);
        Assert.AreEqual(0, result.Code, result.Errors);
        return result.Generated;
    }
    private static string Fails(string xaml)
    {
        var result = TemplatePartAliasContractTests.Compile(xaml);
        Assert.AreNotEqual(0, result.Code, "Expected a build error.");
        return result.Errors;
    }

    [TestMethod]
    public void LayoutLengthsDistinguishAutoUnlimitedAndExplicitZero()
    {
        var generated = Compiles("""<DrawingBorder xmlns="urn:mxui:drawing" Width="NaN" Height="Auto" MaxWidth="Infinity" MaxHeight="+Infinity" />""");
        StringAssert.Contains(generated, "WidthProperty, double.NaN)");
        StringAssert.Contains(generated, "HeightProperty, double.NaN)");
        StringAssert.Contains(generated, "MaxWidthProperty, double.PositiveInfinity)");
        StringAssert.Contains(generated, "MaxHeightProperty, double.PositiveInfinity)");
        var zero = Compiles("""<DrawingBorder xmlns="urn:mxui:drawing" Width="0" Height="0" />""");
        StringAssert.Contains(zero, "WidthProperty, 0d)");
        StringAssert.Contains(zero, "HeightProperty, 0d)");
    }

    [TestMethod]
    public void HeaderLevelHeightsAcceptAutoEntries()
    {
        var generated = Compiles("""
            <DrawingCanvas xmlns="urn:mxui:drawing">
              <DrawingDataGrid ColumnHeaderLevelHeights="40,Auto" />
            </DrawingCanvas>
            """);
        StringAssert.Contains(generated, "ColumnHeaderLevelHeightsProperty");
        var levels = DoubleCollection.Parse("40,Auto");
        Assert.AreEqual(40d, levels[0]);
        Assert.IsTrue(double.IsNaN(levels[1]), "Auto entries are NaN (automatic).");
    }

    [TestMethod]
    public void PropertiesKeepTheirOwnUnsetValue()
    {
        var generated = Compiles("""
            <DrawingCanvas xmlns="urn:mxui:drawing">
              <DrawingBorder DrawingCanvas.Right="NaN" />
              <DrawingDataGrid RowHeaderWidth="NaN" RowHeight="NaN" ColumnHeaderHeight="Auto" MaxColumnWidth="Infinity" />
              <DrawingTextBlock LineHeight="NaN" />
            </DrawingCanvas>
            """);
        StringAssert.Contains(generated, "RightProperty, double.NaN)", "Canvas positions keep NaN (not set).");
        StringAssert.Contains(generated, "RowHeaderWidthProperty, double.NaN)");
        Assert.IsFalse(generated.Contains("RowHeightProperty", StringComparison.Ordinal), "A theme-sized row keeps its default.");
        StringAssert.Contains(generated, "ColumnHeaderHeightProperty, double.NaN)", "WPF ColumnHeaderHeight Auto is NaN.");
        StringAssert.Contains(generated, "MaxColumnWidthProperty, null)");
        StringAssert.Contains(generated, "LineHeightProperty, null)", "A nullable property takes NaN / Auto as null.");
    }

    [TestMethod]
    public void KeywordsWithoutAMeaningFailAtBuildTime()
    {
        StringAssert.Contains(Fails("""<DrawingTextBlock xmlns="urn:mxui:drawing" FontSize="NaN" />"""), "has no meaning");
        StringAssert.Contains(Fails("""<DrawingBorder xmlns="urn:mxui:drawing" Width="Infinity" />"""), "has no meaning");
        StringAssert.Contains(Fails("""<DrawingStack xmlns="urn:mxui:drawing" Spacing="Auto" />"""), "has no meaning");
    }

    [TestMethod]
    public void StyleSettersFollowTheSameMeanings()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Styles xmlns="urn:mxui:application">
              <Style Selector="DrawingBorder"><Setter Property="Width" Value="Auto" /><Setter Property="MaxHeight" Value="Infinity" /></Style>
            </Styles>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "WidthProperty, double.NaN)");
        StringAssert.Contains(result.Generated, "MaxHeightProperty, double.PositiveInfinity)");
        var unset = Compiles("""
            <DrawingDataGrid xmlns="urn:mxui:drawing">
              <DrawingDataGrid.Styles>
                <Style Selector="DrawingDataGrid"><Setter Property="RowHeight" Value="NaN" /><Setter Property="Opacity" Value="0.5" /></Style>
              </DrawingDataGrid.Styles>
            </DrawingDataGrid>
            """);
        Assert.IsFalse(unset.Contains("RowHeightProperty", StringComparison.Ordinal), "A \"not set\" setter is dropped.");
    }

    // The built-in manifest (used without discovery) declares the same meanings as the framework fields.
    [TestMethod]
    public void BuiltInDeclarationsMatchTheFrameworkAttributes()
    {
        static (XamlKeywordValue Auto, XamlKeywordValue Unlimited) Declared(string field)
        {
            var attribute = typeof(DrawingElement).GetField(field, BindingFlags.Public | BindingFlags.Static)!.GetCustomAttribute<XamlKeywordsAttribute>()!;
            return (attribute.Auto, attribute.Unlimited);
        }
        Assert.AreEqual((XamlKeywordValue.NaN, XamlKeywordValue.Invalid), Declared("WidthProperty"));
        Assert.AreEqual((XamlKeywordValue.NaN, XamlKeywordValue.Invalid), Declared("HeightProperty"));
        Assert.AreEqual((XamlKeywordValue.PositiveInfinity, XamlKeywordValue.PositiveInfinity), Declared("MaxWidthProperty"));
        Assert.AreEqual((XamlKeywordValue.PositiveInfinity, XamlKeywordValue.PositiveInfinity), Declared("MaxHeightProperty"));
        var builtIn = BuiltInCompilerMetadataContractTests.Compile("""<DrawingBorder xmlns="urn:mxui:drawing" Width="NaN" MaxWidth="Infinity" />""");
        Assert.AreEqual(0, builtIn.Code, builtIn.Errors);
        StringAssert.Contains(builtIn.Generated, "WidthProperty, double.NaN)");
    }
}
