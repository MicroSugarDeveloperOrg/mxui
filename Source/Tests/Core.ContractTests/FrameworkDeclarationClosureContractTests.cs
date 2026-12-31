using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FrameworkDeclarationClosureContractTests
{
    private const string Ns = " xmlns:d='urn:mxui:drawing' xmlns:c='using:MicroSugar.Mxui' xmlns:m='using:MicroSugar.Mxui.Media' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
    private const string Insets = "<c:Thickness Left='4' Bottom='8'><c:Thickness.Top><x:Double>2</x:Double></c:Thickness.Top></c:Thickness>";
    private const string Corners = "<c:CornerRadius TopLeft='6' BottomRight='4'/>";
    private const string Brush = "<m:LinearGradientBrush><m:LinearGradientBrush.StartPoint>0,0</m:LinearGradientBrush.StartPoint><m:LinearGradientBrush.GradientStops><m:GradientStop><m:GradientStop.Offset><x:Double>0</x:Double></m:GradientStop.Offset><m:GradientStop.Color><m:Color>#1677ff</m:Color></m:GradientStop.Color></m:GradientStop><m:GradientStop Offset='1' Color='#fff'/></m:LinearGradientBrush.GradientStops></m:LinearGradientBrush>";

    [TestMethod]
    [DataRow("property")]
    [DataRow("style")]
    [DataRow("dictionary")]
    [DataRow("theme-dictionary")]
    [DataRow("local-resource")]
    [DataRow("local-theme")]
    [DataRow("template")]
    [DataRow("owned")]
    [DataRow("blueprint")]
    [DataRow("application")]
    public void StructuredFrameworkValuesShareEveryFrontend(string path)
    {
        var values = Insets.Replace("<c:Thickness ", "<c:Thickness x:Key='insets' ", StringComparison.Ordinal) + Corners.Replace("<c:CornerRadius ", "<c:CornerRadius x:Key='corners' ", StringComparison.Ordinal) + Brush.Replace("<m:LinearGradientBrush>", "<m:LinearGradientBrush x:Key='brush'>", StringComparison.Ordinal);
        var button = "<d:DrawingButton><d:DrawingButton.Margin>" + Insets + "</d:DrawingButton.Margin><d:DrawingButton.CornerRadius>" + Corners + "</d:DrawingButton.CornerRadius><d:DrawingButton.Background>" + Brush + "</d:DrawingButton.Background></d:DrawingButton>";
        var setters = "<Setter Property='Margin'><Setter.Value>" + Insets + "</Setter.Value></Setter><Setter Property='CornerRadius'><Setter.Value>" + Corners + "</Setter.Value></Setter><Setter Property='Background'><Setter.Value>" + Brush + "</Setter.Value></Setter>";
        var input = path switch
        {
            "property" => button.Replace("<d:DrawingButton>", "<d:DrawingButton" + Ns + ">", StringComparison.Ordinal),
            "style" => "<StyleSheet xmlns='urn:mxui:drawing-style'" + Ns + "><Style Selector='DrawingButton'>" + setters + "</Style></StyleSheet>",
            "dictionary" => "<ResourceDictionary xmlns='urn:mxui:drawing-resources'" + Ns + ">" + values + "</ResourceDictionary>",
            "theme-dictionary" => "<ResourceDictionary xmlns='urn:mxui:drawing-resources'" + Ns + "><ThemeDictionary Variant='Dark'>" + values + "</ThemeDictionary></ResourceDictionary>",
            "local-resource" or "local-theme" => "<d:DrawingPanel" + Ns + "><d:DrawingPanel.Resources>" + (path == "local-theme" ? "<d:ThemeDictionary Variant='Dark'>" + values + "</d:ThemeDictionary>" : values) + "</d:DrawingPanel.Resources></d:DrawingPanel>",
            "application" => "<Application xmlns='using:MicroSugar.Mxui' x:Class='Example.Generated'" + Ns + "><Application.Resources><ResourceDictionary>" + values + "</ResourceDictionary></Application.Resources></Application>",
            _ => "<ControlTemplate xmlns='urn:mxui:drawing-template' TargetType='DrawingContentControl'" + Ns + ">" + (path == "template" ? button : path == "owned" ? "<d:DrawingContentControl><d:DrawingContentControl.Content>" + button + "</d:DrawingContentControl.Content></d:DrawingContentControl>" : "<d:DrawingPanel><d:DrawingPanel.Resources>" + button.Replace("<d:DrawingButton>", "<d:DrawingButton x:Key='clone' x:Shared='False'>", StringComparison.Ordinal) + "</d:DrawingPanel.Resources><d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content></d:DrawingContentControl></d:DrawingPanel>") + "</ControlTemplate>"
        };
        var result = BuiltInCompilerMetadataContractTests.Compile(input);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Thickness(4d, 2d, 0d, 8d)");
        StringAssert.Contains(result.Generated, "CornerRadius(6d, 0d, 4d, 0d)");
        StringAssert.Contains(result.Generated, "LinearGradientBrush");
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated + (path == "application" ? "\npublic abstract partial class Generated : global::MicroSugar.Mxui.MxuiApplication { }\n" : ""));
    }

    [TestMethod]
    [DataRow("<c:GridLength Value='0' GridUnitType='Star'/>", "GridLength.Star(0d)")]
    [DataRow("<c:GridLength Value='2' GridUnitType='Star'/>", "GridLength.Star(2d)")]
    [DataRow("<c:GridLength GridUnitType='Star'/>", "GridLength.Star(1d)")]
    [DataRow("<c:GridLength GridUnitType='Auto'/>", "GridLength.Auto")]
    [DataRow("<c:GridLength><c:GridLength.Value><x:Double>32</x:Double></c:GridLength.Value></c:GridLength>", "GridLength.Pixels(32d)")]
    public void GridLengthNamedDeclarationsKeepTrackValidation(string value, string expected)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("<ResourceDictionary xmlns='urn:mxui:drawing-resources'" + Ns + ">" + value.Insert("<c:GridLength".Length, " x:Key='track'") + "</ResourceDictionary>");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, expected);
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("<c:Thickness Left='NaN'/>")]
    [DataRow("<c:Thickness Left='4'>2</c:Thickness>")]
    [DataRow("<c:Thickness Left='4'><c:Thickness.Left>2</c:Thickness.Left></c:Thickness>")]
    [DataRow("<c:Thickness Left='{Binding X}'/>")]
    [DataRow("<c:Thickness Left='{x:Static Palette.Left}'/>")]
    [DataRow("<c:Thickness left='4'/>")]
    [DataRow("<c:CornerRadius><c:CornerRadius.TopLeft><x:Int32>2</x:Int32></c:CornerRadius.TopLeft></c:CornerRadius>")]
    [DataRow("<c:GridLength Value='-1'/>")]
    [DataRow("<c:GridLength Value='2' GridUnitType='Auto'/>")]
    [DataRow("<c:GridLength GridUnitType='1'/>")]
    [DataRow("<m:SolidColorBrush Color='#fff'><m:SolidColorBrush.Color>#000</m:SolidColorBrush.Color></m:SolidColorBrush>")]
    [DataRow("<m:SolidColorBrush Color='#fff'><m:SolidColorBrush.GradientStops/></m:SolidColorBrush>")]
    public void InvalidNamedFrameworkValuesFailBeforeCodeGeneration(string value)
    {
        var kind = value.Contains("Thickness", StringComparison.Ordinal) ? DrawingCssValueKind.Thickness : value.Contains("CornerRadius", StringComparison.Ordinal) ? DrawingCssValueKind.CornerRadius : value.Contains("GridLength", StringComparison.Ordinal) ? DrawingCssValueKind.GridLength : DrawingCssValueKind.Brush;
        var root = System.Xml.Linq.XElement.Parse("<Value" + Ns + ">" + value + "</Value>");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlValueCompiler.Compile(root, kind, false));
    }

    [TestMethod]
    [DataRow("margin: 4px 8px", "Thickness(8d, 4d, 8d, 4d)")]
    [DataRow("margin: 1px 2px 3px", "Thickness(2d, 1d, 2d, 3d)")]
    [DataRow("margin: 1px 2px 3px 4px", "Thickness(4d, 1d, 2d, 3d)")]
    [DataRow("margin: 1,2,3,4", "Thickness(1d, 2d, 3d, 4d)")]
    [DataRow("corner-radius: 1px 2px 3px", "CornerRadius(1d, 2d, 3d, 2d)")]
    [DataRow("--insets: thickness(4px 8px); margin: var(--insets)", "Thickness(8d, 4d, 8d, 4d)")]
    [DataRow("margin: 12pt", "Thickness(16d)")]
    [DataRow("margin: calc(1px + 3px) 8px", "Thickness(8d, 4d, 8d, 4d)")]
    public void CssLayoutShorthandUsesCssOrderingWithoutBreakingCommaSyntax(string declaration, string expected)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("DrawingButton { " + declaration + "; }", extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, expected);
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("margin: 1px 2px 3px 4px 5px")]
    [DataRow("margin: 1em 2% / 3px")]
    [DataRow("margin: NaN")]
    [DataRow("margin: 1,2,3")]
    [DataRow("Margin: 2; margin: 4")]
    public void InvalidCssLayoutsAndPropertyAliasesFailAtBuildTime(string declaration)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("DrawingButton { " + declaration + "; }", extension: ".mxcss");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "MXUI");
    }

    [TestMethod]
    public void MappedFrameworkNamespacesAndBrushesWorkWithoutSymbols()
    {
        var extensions = "{\"xmlnsDefinitions\":[{\"xmlNamespace\":\"urn:library:values\",\"clrNamespace\":\"MicroSugar.Mxui\"},{\"xmlNamespace\":\"urn:library:values\",\"clrNamespace\":\"MicroSugar.Mxui.Media\"}]}";
        var result = BuiltInCompilerMetadataContractTests.Compile("<d:DrawingButton" + Ns + " xmlns:v='urn:library:values'><d:DrawingButton.Margin><v:Thickness Left='4'/></d:DrawingButton.Margin><d:DrawingButton.Background><v:SolidColorBrush><v:SolidColorBrush.Color>#1677ff</v:SolidColorBrush.Color></v:SolidColorBrush></d:DrawingButton.Background></d:DrawingButton>", extensions);
        Assert.AreEqual(0, result.Code, result.Errors);
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("<d:DrawingButton Margin='2' margin='4'/>")]
    [DataRow("<d:DrawingButton Margin='2'><d:DrawingButton.margin>4</d:DrawingButton.margin></d:DrawingButton>")]
    [DataRow("<StyleSheet xmlns='urn:mxui:drawing-style'><Style Selector='DrawingButton'><Setter Property='Margin' Value='2'/><Setter Property='margin' Value='4'/></Style></StyleSheet>")]
    public void XamlAliasesCannotDeclareTheSamePropertyTwice(string body)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(body.Insert(body.IndexOf('>'), Ns));
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    [DataRow("<ResourceDictionary xmlns='urn:mxui:drawing-resources'>", "</ResourceDictionary>")]
    [DataRow("<d:DrawingPanel><d:DrawingPanel.Resources>", "</d:DrawingPanel.Resources></d:DrawingPanel>")]
    public void ResourceValuesPreserveStringWhitespaceAndStaticMemberAccess(string begin, string end)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(begin.Insert(begin.IndexOf('>'), Ns) + "<x:String x:Key='label'>  中文 label  </x:String><c:Thickness x:Key='insets'>{x:Static Insets.Default}</c:Thickness>" + end,
            extensions: "{\"staticMembers\":{\"Insets.Default\":{\"type\":\"global::MicroSugar.Mxui.Thickness\",\"member\":\"Zero\",\"kind\":\"Thickness\"}}}");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "  中文 label  ");
        StringAssert.Contains(result.Generated, "Thickness.Zero");
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void SharedSampleKeepsItsLayoutAndCssContributions()
    {
        TestAppContext.EnsureInitialized();
        using var window = new MicroSugar.Mxui.RenderSample.RenderSampleWindow();
        var children = ((DrawingStack)window.CustomValueScene.Children.Single()).Children;
        Assert.AreEqual(new Thickness(15, 5), children.OfType<DrawingButton>().Single().Padding);
        var meter = children.OfType<MicroSugar.Mxui.RenderSample.DrawingSampleMeter>().Single();
        Assert.AreEqual(new Thickness(4, 0), meter.SampleLayout.Insets);
        Assert.AreEqual(GridLength.Star(2), meter.SampleLayout.Track);
    }
}
