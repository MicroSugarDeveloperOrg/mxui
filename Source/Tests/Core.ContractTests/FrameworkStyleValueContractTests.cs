using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FrameworkStyleValueContractTests
{
    private static string Sheet(string property, string value, string selector = "DrawingButton") =>
        "<StyleSheet xmlns=\"urn:mxui:drawing-style\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:c=\"using:MicroSugar.Mxui\" xmlns:m=\"using:MicroSugar.Mxui.Media\" xmlns:f=\"using:MicroSugar.Mxui.Typography\" xmlns:r=\"using:MicroSugar.Mxui.Rendering\"><Style Selector=\"" + selector + "\"><Setter Property=\"" + property + "\"><Setter.Value>" + value + "</Setter.Value></Setter></Style></StyleSheet>";

    internal static void AssertCompiles(string generated)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => path != typeof(FrameworkStyleValueContractTests).Assembly.Location)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("FrameworkValues", [CSharpSyntaxTree.ParseText(generated)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(d => d.ToString())));
    }

    [TestMethod]
    [DataRow("Background", "<m:SolidColorBrush Color=\"#1677ff\"/>", "SolidColorBrush")]
    [DataRow("Background", "<m:LinearGradientBrush><m:GradientStop Offset=\"0\" Color=\"#1677ff\"/><m:GradientStop Offset=\"1\" Color=\"#ffffff\"/></m:LinearGradientBrush>", "LinearGradientBrush")]
    [DataRow("Foreground", "<m:RadialGradientBrush RadiusX=\"0.6\"><m:GradientStop Offset=\"0\" Color=\"#1677ff\"/><m:GradientStop Offset=\"1\" Color=\"#ffffff\"/></m:RadialGradientBrush>", "RadialGradientBrush")]
    [DataRow("Background", "<m:Brush>#1677ff</m:Brush>", "SolidColorBrush")]
    [DataRow("FontFamily", "<f:FontFamily>embedded(&quot;body&quot;), Example Sans, system</f:FontFamily>", "FontFamily.Embedded")]
    [DataRow("FontWeight", "<f:FontWeight>bold</f:FontWeight>", "FontWeight.Bold")]
    [DataRow("FontStyle", "<f:FontStyle>italic</f:FontStyle>", "FontStyle.Italic")]
    [DataRow("Margin", "<c:Thickness>1,2,3,4</c:Thickness>", "Thickness")]
    [DataRow("CornerRadius", "<c:CornerRadius>4,8</c:CornerRadius>", "CornerRadius")]
    [DataRow("width", "<x:Double>32</x:Double>", "32d")]
    [DataRow("Opacity", "<x:Double>0.5</x:Double>", "0.5d")]
    [DataRow("ZIndex", "<x:Int32>2</x:Int32>", ", 2)")]
    [DataRow("IsVisible", "<x:Boolean>true</x:Boolean>", ", true)")]
    [DataRow("HorizontalAlignment", "<c:HorizontalAlignment>center</c:HorizontalAlignment>", "HorizontalAlignment.Center")]
    [DataRow("Content", "<x:String> 中文, (value) </x:String>", " 中文, (value) ")]
    [DataRow("Content", "<x:String>{}{Binding Literal}</x:String>", "{Binding Literal}")]
    [DataRow("RenderTransform", "<r:DrawingTransform>translate(2,3)</r:DrawingTransform>", "DrawingTransform")]
    [DataRow("Effects", "<r:IDrawingEffectChain>opacity(0.5) clip(1,2,3,4)</r:IDrawingEffectChain>", "DrawingEffect")]
    public void FrameworkValuesGenerateTypedStyleSetters(string property, string value, string expected)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Sheet(property, value));
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, expected);
        AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("Source", "<c:ImageSource>asset:badge.png</c:ImageSource>", "DrawingImageView")]
    [DataRow("RowDefinitions", "<c:RowDefinitionCollection><c:RowDefinition Height=\"Auto\"/><c:RowDefinition Height=\"2*\" MinHeight=\"4\"/></c:RowDefinitionCollection>", "DrawingGrid")]
    [DataRow("ColumnDefinitions", "<c:ColumnDefinitionCollection><c:ColumnDefinition Width=\"2*\"/></c:ColumnDefinitionCollection>", "DrawingGrid")]
    public void ImageAndGridValuesUseExistingTypedCatalog(string property, string value, string selector)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Sheet(property, value, selector));
        Assert.AreEqual(0, result.Code, result.Errors);
        AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("Background", "DrawingButton")]
    [DataRow("Foreground", "DrawingButton")]
    [DataRow("Text", "DrawingTextBlock")]
    [DataRow("Source", "DrawingImageView")]
    [DataRow("MaxLines", "DrawingTextBlock")]
    public void NullObjectsRespectExistingNullableProperties(string property, string selector)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Sheet(property, "<x:Null/>", selector));
        Assert.AreEqual(0, result.Code, result.Errors);
        AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("FontFamily", "<x:Null/>")]
    [DataRow("FontSize", "<x:Null/>")]
    [DataRow("Background", "<c:Color>#1677ff</c:Color>")]
    [DataRow("Background", "<m:SolidColorBrush x:Key=\"value\" Color=\"#fff\"/>")]
    [DataRow("Margin", "<c:Thickness Unknown=\"4\"/>")]
    [DataRow("Margin", "<c:Thickness><c:Thickness.Unknown>4</c:Thickness.Unknown></c:Thickness>")]
    [DataRow("FontWeight", "<f:FontWeight>1001</f:FontWeight>")]
    [DataRow("FontFamily", "<f:FontFamily>system, Arial</f:FontFamily>")]
    [DataRow("Opacity", "<x:Double>2</x:Double>")]
    [DataRow("Width", "<x:Double>abc</x:Double>")]
    [DataRow("ZIndex", "<x:Double>2</x:Double>")]
    [DataRow("Background", "<m:Brush>{x:Null}</m:Brush>")]
    [DataRow("Content", "<x:String>{Binding Caption}</x:String>")]
    [DataRow("Content", "<x:String>{DynamicResource caption}</x:String>")]
    [DataRow("Content", "<x:String>{StaticResource caption}</x:String>")]
    [DataRow("Background", "<x:Null Bad=\"1\"/>")]
    [DataRow("Background", "<x:Null>text</x:Null>")]
    [DataRow("Background", "<m:SolidColorBrush Color=\"#fff\"/><m:SolidColorBrush Color=\"#000\"/>")]
    [DataRow("Background", "before<m:SolidColorBrush Color=\"#fff\"/>")]
    [DataRow("Background", "<m:LinearGradientBrush><m:GradientStop Offset=\"2\" Color=\"#fff\"/><m:GradientStop Offset=\"1\" Color=\"#000\"/></m:LinearGradientBrush>")]
    [DataRow("Background", "<m:ImageBrush/>")]
    public void InvalidFrameworkObjectValuesFailAtBuildTime(string property, string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Sheet(property, value));
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "MXUI");
    }

    [TestMethod]
    [DataRow("<Setter Property=\"Background\" Value=\"#fff\"><Setter.Value><x:Null/></Setter.Value></Setter>")]
    [DataRow("<Setter Property=\"Background\"><Setter.Value Bad=\"1\"><x:Null/></Setter.Value></Setter>")]
    [DataRow("<Setter Property=\"Background\"><Setter.Value/></Setter>")]
    [DataRow("<Setter Property=\"Background\"><Setter.Value><x:Null/></Setter.Value><Setter.Value><x:Null/></Setter.Value></Setter>")]
    public void ObjectSettersRejectAmbiguousStructure(string setter)
    {
        var xaml = Sheet("Background", "<x:Null/>");
        var start = xaml.IndexOf("<Setter Property", StringComparison.Ordinal);
        var end = xaml.IndexOf("</Setter>", start, StringComparison.Ordinal) + "</Setter>".Length;
        var result = BuiltInCompilerMetadataContractTests.Compile(xaml[..start] + setter + xaml[end..]);
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    [DataRow("Styles", "using:MicroSugar.Mxui.DrawControls")]
    [DataRow("ControlTheme", "urn:mxui:drawing-theme")]
    public void AssetAndThemeNormalizationPreserveTypedValueNamespaces(string root, string ns)
    {
        var target = root == "ControlTheme" ? " TargetType=\"DrawingButton\"" : "";
        var style = "<Style Selector=\"DrawingButton\"><Setter Property=\"Margin\"><Setter.Value><c:Thickness>4,8</c:Thickness></Setter.Value></Setter><Setter Property=\"FontWeight\"><Setter.Value><f:FontWeight>bold</f:FontWeight></Setter.Value></Setter></Style>";
        var result = BuiltInCompilerMetadataContractTests.Compile("<" + root + " xmlns=\"" + ns + "\" xmlns:c=\"using:MicroSugar.Mxui\" xmlns:f=\"using:MicroSugar.Mxui.Typography\"" + target + ">" + style + "</" + root + ">");
        Assert.AreEqual(0, result.Code, result.Errors);
        AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void InlineControlThemePreservesSetterValueGrammarAndLeafNamespaces()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:f="using:MicroSugar.Mxui.Typography">
              <DrawingScene.Resources><ControlTheme x:Key="{x:Type DrawingButton}" TargetType="DrawingButton">
                <Setter Property="FontWeight"><Setter.Value><f:FontWeight>bold</f:FontWeight></Setter.Value></Setter>
              </ControlTheme></DrawingScene.Resources>
              <DrawingButton Content="typed theme"/>
            </DrawingScene>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void TypedStaticLeafUsesExistingMemberContract()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Sheet("FontFamily", "<f:FontFamily>{x:Static Fonts.Default}</f:FontFamily>"),
            extensions: """
                {"staticMembers":{"Fonts.Default":{"type":"global::MicroSugar.Mxui.Typography.FontFamily","member":"System","kind":"FontFamily"}}}
                """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "FontFamily.System");
        AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void GeneratedSharedSampleAppliesScopedBrushFontAndLayoutObjects()
    {
        TestAppContext.EnsureInitialized();
        using var window = new MicroSugar.Mxui.RenderSample.RenderSampleWindow();
        var stack = (DrawingStack)window.CustomValueScene.Children.Single();
        var button = stack.Children.OfType<DrawingButton>().Single();
        Assert.IsInstanceOfType<LinearGradientBrush>(button.Background);
        Assert.AreEqual(FontFamily.System, button.FontFamily);
        Assert.AreEqual(FontWeight.Bold, button.FontWeight);
        Assert.AreEqual(new CornerRadius(6), button.CornerRadius);
        Assert.AreEqual(new Thickness(15, 5), button.Padding);
        var reading = stack.Children.OfType<MicroSugar.Mxui.RenderSample.DrawingSampleMeter>().Single().SampleReading;
        button.OnClick();
        Assert.AreEqual(reading.Amount + 1, window.MetricExample.Reading.Amount);
    }
}
