using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML forms with an existing Mxui counterpart: CompiledBinding, OnFormFactor, SelectableTextBlock.</summary>
[TestClass]
public class AvaloniaP1Batch1ContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private const string Head = """<DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">""";

    [TestMethod]
    public void CompiledBindingIsACompiledBinding()
    {
        var result = TemplatePartAliasContractTests.Compile(Head + """
            <DrawingTextBlock x:Name="Probe" Text="{CompiledBinding Text, ElementName=Probe}" />
            </DrawingStack>
            """);
        TestContext.WriteLine(result.Code == 0 ? "" : result.Errors);
        Assert.AreEqual(0, result.Code, result.Errors);
        var plain = TemplatePartAliasContractTests.Compile(Head + """
            <DrawingTextBlock x:Name="Probe" Text="{Binding Text, ElementName=Probe}" />
            </DrawingStack>
            """);
        // Source-map registrations name the original text (path, hash, extent) and legitimately differ.
        static string Code(string generated) => string.Join("\n", generated.Split('\n').Where(line => !line.Contains("DrawingSourceMap.Register(")));
        Assert.AreEqual(Code(plain.Generated), Code(result.Generated), "{CompiledBinding} compiles exactly like {Binding}.");
    }

    [TestMethod]
    public void OnFormFactorMapsToTheIdiomAxis()
    {
        var result = TemplatePartAliasContractTests.Compile(Head + """
            <DrawingTextBlock Text="x" FontSize="{OnFormFactor Default=14, Desktop=13, Mobile=16}" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "AdaptiveIdiom.Desktop");
        StringAssert.Contains(result.Generated, "AdaptiveIdiom.Phone", "Mobile covers phones.");
        StringAssert.Contains(result.Generated, "AdaptiveIdiom.Tablet", "Mobile covers tablets.");
        var unknown = TemplatePartAliasContractTests.Compile(Head + """<DrawingTextBlock Text="x" FontSize="{OnFormFactor Default=14, Watch=10}" /></DrawingStack>""");
        Assert.AreNotEqual(0, unknown.Code, "Unknown form factors are build errors.");
    }

    [TestMethod]
    public void SelectableTextBlockIsSelectableByDefault()
    {
        using var selectable = new DrawingSelectableTextBlock { Text = "copy me" };
        using var plain = new DrawingTextBlock();
        Assert.IsTrue(selectable.IsSelectable);
        Assert.IsFalse(plain.IsSelectable, "Plain text blocks keep their default.");
        selectable.IsSelectable = false;
        Assert.IsFalse(selectable.IsSelectable);
    }
}
