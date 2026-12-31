using System.Globalization;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingGridDeclarationContractTests
{
    [TestMethod]
    public void ShorthandAndPropertyElementsUseSharedCoreDefinitions()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:c="using:MicroSugar.Mxui" RowDefinitions="Auto, 24, *, 2*">
              <DrawingGrid.ColumnDefinitions><c:ColumnDefinition Width="1.5*" MinWidth="20" MaxWidth="120"/><c:ColumnDefinition/></DrawingGrid.ColumnDefinitions>
              <DrawingButton Content="cell" DrawingGrid.Row="1" DrawingGrid.Column="1"/>
            </DrawingGrid>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "RowDefinitions.Add(new global::MicroSugar.Mxui.RowDefinition(global::MicroSugar.Mxui.GridLength.Auto))");
        StringAssert.Contains(result.Generated, "GridLength.Pixels(24d)");
        StringAssert.Contains(result.Generated, "GridLength.Star(2d)");
        StringAssert.Contains(result.Generated, "Width = global::MicroSugar.Mxui.GridLength.Star(1.5d), MinWidth = 20d, MaxWidth = 120d");
        StringAssert.Contains(result.Generated, "new global::MicroSugar.Mxui.ColumnDefinition {  }");
    }

    [TestMethod]
    public void TemplateBuildsIndependentTrackCollections()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingGrid ColumnDefinitions="120,*">
                <d:DrawingGrid.RowDefinitions><d:RowDefinition Height="Auto" MinHeight="32"/></d:DrawingGrid.RowDefinitions>
                <d:DrawingTextBlock Text="Template"/>
              </d:DrawingGrid>
            </ControlTemplate>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "ColumnDefinitions.Add(new global::MicroSugar.Mxui.ColumnDefinition");
        StringAssert.Contains(result.Generated, "Height = global::MicroSugar.Mxui.GridLength.Auto, MinHeight = 32d");
    }

    [TestMethod]
    public void NativeGridAndDrawingContentShareTrackDeclarationsButNotStyleSystems()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:r="urn:mxui:render" xmlns:d="urn:mxui:drawing">
              <Grid ColumnDefinitions="160,*">
                <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
                <Button Grid.Column="0" Content="Native"/>
                <r:DrawingContentView Grid.Column="1" Grid.Row="1">
                  <d:DrawingScene><d:DrawingGrid RowDefinitions="*" ColumnDefinitions="24,2*"><d:DrawingButton d:DrawingGrid.Column="1"/></d:DrawingGrid></d:DrawingScene>
                </r:DrawingContentView>
              </Grid>
            </Window>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::MicroSugar.Mxui.Grid()");
        StringAssert.Contains(result.Generated, "global::MicroSugar.Mxui.Grid.SetColumn(");
        StringAssert.Contains(result.Generated, "GridLength.Star(2d)");
        StringAssert.Contains(result.Generated, "DrawingGrid.ColumnProperty, 1");
    }

    [TestMethod]
    public void GridLengthResourcesAndCustomPropertyKindsAreStaticValues()
    {
        var resources = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <d:GridLength x:Key="track">2*</d:GridLength>
            </ResourceDictionary>
            """);
        Assert.AreEqual(0, resources.Code, resources.Errors);
        StringAssert.Contains(resources.Generated, "GridLength.Star(2d)");
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingButton { track: 24; }", """
            {"properties":{"track":{"field":"global::Example.Control.TrackProperty","kind":"GridLength"}}}
            """, extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
        StringAssert.Contains(css.Generated, "GridLength.Pixels(24d)");
    }

    [TestMethod]
    public void GeneratedSampleDefinitionsDriveMeasuredTrackPlacement()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleWindow();
        var native = ((StackPanel)window.Content!).Children.OfType<Grid>().Single(grid => !ReferenceEquals(grid, window.NativeDynamicGrid));
        Assert.AreEqual(GridLength.Pixels(160), native.ColumnDefinitions[0].Width);
        Assert.AreEqual(GridLength.Star(1), native.ColumnDefinitions[1].Width);
        Assert.AreEqual(1, Grid.GetColumn(native.Children.OfType<DrawingContentView>().Single()));
        var scene = native.Children.OfType<DrawingContentView>()
            .Select(view => view.Content).OfType<DrawingScene>().Single(content => content.Children.OfType<DrawingGrid>().Any());
        var grid = scene.Children.OfType<DrawingGrid>().Single();
        Assert.AreEqual(GridLength.Star(1), grid.RowDefinitions.Single().Height);
        Assert.AreEqual(GridLength.Auto, grid.ColumnDefinitions[0].Width);
        Assert.AreEqual(250d, grid.ColumnDefinitions[0].MinWidth);
        Assert.AreEqual(GridLength.Star(2), grid.ColumnDefinitions[1].Width);
        grid.Measure(620, 80);
        grid.Arrange(new Rect(0, 0, 620, 80));
        Assert.AreEqual(262d, grid.Children[1].LayoutRect.X);
        grid.ColumnDefinitions[0].Width = GridLength.Pixels(300);
        grid.Measure(620, 80);
        grid.Arrange(new Rect(0, 0, 620, 80));
        Assert.AreEqual(312d, grid.Children[1].LayoutRect.X);
    }

    [TestMethod]
    public void ParsingIsCultureIndependentAndPreservesDefaultStar()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.AreEqual("global::MicroSugar.Mxui.GridLength.Pixels(1.5d)", DrawingXamlGridCompiler.CompileLength("1.5"));
            Assert.AreEqual("global::MicroSugar.Mxui.GridLength.Star(1d)", DrawingXamlGridCompiler.CompileLength("*"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [TestMethod]
    public void ZeroStarCompilesInBothForms()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" ColumnDefinitions="*,0*">
              <DrawingGrid.RowDefinitions><RowDefinition Height="0*"/></DrawingGrid.RowDefinitions>
            </DrawingGrid>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "GridLength.Star(0d)");
    }

    [TestMethod]
    [DataRow("-1")]
    [DataRow("-2*")]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    [DataRow("1e309")]
    [DataRow("2**")]
    [DataRow("24px")]
    [DataRow("Auto,")]
    [DataRow("{Binding Track}")]
    public void InvalidTrackLiteralsFailDuringCompilation(string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingGrid xmlns=\"urn:mxui:drawing\" RowDefinitions=\"{value}\"/>");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, value.StartsWith("{Binding", StringComparison.Ordinal) ? "MXUI1005" : "MXUI1003");
    }

    [TestMethod]
    public void InvalidCollectionsAndDuplicateDeclarationsFailBeforeRuntime()
    {
        foreach (var body in new[] {
            "<DrawingGrid.RowDefinitions><ColumnDefinition/></DrawingGrid.RowDefinitions>",
            "<DrawingGrid.RowDefinitions><RowDefinition Width=\"32\"/></DrawingGrid.RowDefinitions>",
            "<DrawingGrid.RowDefinitions><RowDefinition MinHeight=\"-1\"/></DrawingGrid.RowDefinitions>",
            "<DrawingGrid.RowDefinitions><RowDefinition MaxHeight=\"Infinity\"/></DrawingGrid.RowDefinitions>",
            "<DrawingGrid.RowDefinitions><RowDefinition><DrawingButton/></RowDefinition></DrawingGrid.RowDefinitions>",
            "<DrawingGrid.RowDefinitions>text</DrawingGrid.RowDefinitions>",
            "<DrawingGrid.RowDefinitions/><DrawingGrid.RowDefinitions/>" })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingGrid xmlns=\"urn:mxui:drawing\">{body}</DrawingGrid>");
            Assert.AreNotEqual(0, result.Code, body);
        }
        var duplicate = BuiltInCompilerMetadataContractTests.Compile("<DrawingGrid xmlns=\"urn:mxui:drawing\" RowDefinitions=\"*\"><DrawingGrid.RowDefinitions/></DrawingGrid>");
        Assert.AreNotEqual(0, duplicate.Code);
        StringAssert.Contains(duplicate.Errors, "Duplicate");
    }

    [TestMethod]
    public void DefinitionNamespacesHonorUsingAndLibraryMappings()
    {
        var valid = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:c="urn:library:core">
              <DrawingGrid.RowDefinitions><c:RowDefinition Height="2*"/></DrawingGrid.RowDefinitions>
            </DrawingGrid>
            """, """{"xmlnsDefinitions":[{"xmlNamespace":"urn:library:core","clrNamespace":"MicroSugar.Mxui"}]}""");
        Assert.AreEqual(0, valid.Code, valid.Errors);
        foreach (var ns in new[] { "using:Wrong.Namespace", "using:MicroSugar.Mxui.DrawControls", "urn:library:core" })
        {
            var invalid = BuiltInCompilerMetadataContractTests.Compile($"""
                <DrawingGrid xmlns="urn:mxui:drawing" xmlns:c="{ns}">
                  <DrawingGrid.RowDefinitions><c:RowDefinition/></DrawingGrid.RowDefinitions>
                </DrawingGrid>
                """);
            Assert.AreNotEqual(0, invalid.Code, ns);
        }
    }

    [TestMethod]
    public void TemplateObjectResourcesAlsoConfigureDefinitionsAndRejectDuplicates()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingContentPresenter>
                <d:DrawingContentPresenter.Resources><d:DrawingGrid x:Key="tracks" RowDefinitions="Auto,*"/></d:DrawingContentPresenter.Resources>
              </d:DrawingContentPresenter>
            </ControlTemplate>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "RowDefinitions.Add(new global::MicroSugar.Mxui.RowDefinition");
        var invalid = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingGrid RowDefinitions="*"><d:DrawingGrid.RowDefinitions/></d:DrawingGrid>
            </ControlTemplate>
            """);
        Assert.AreNotEqual(0, invalid.Code);
        StringAssert.Contains(invalid.Errors, "Duplicate");
    }
}
