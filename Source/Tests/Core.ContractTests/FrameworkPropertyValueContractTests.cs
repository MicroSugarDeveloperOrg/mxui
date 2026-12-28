using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FrameworkPropertyValueContractTests
{
    private const string Namespaces = " xmlns=\"urn:mxui:drawing\" xmlns:d=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:c=\"using:MicroSugar.Mxui\" xmlns:m=\"using:MicroSugar.Mxui.Media\" xmlns:f=\"using:MicroSugar.Mxui.Typography\" xmlns:r=\"using:MicroSugar.Mxui.Rendering\"";
    private static string Object(string owner, string property, string value) => "<" + owner + Namespaces + "><" + owner + "." + property + ">" + value + "</" + owner + "." + property + "></" + owner + ">";

    [TestMethod]
    [DataRow("DrawingButton", "Margin", "<c:Thickness>4,8</c:Thickness>")]
    [DataRow("DrawingButton", "FontFamily", "<f:FontFamily>Example Sans, system</f:FontFamily>")]
    [DataRow("DrawingButton", "FontWeight", "<f:FontWeight>bold</f:FontWeight>")]
    [DataRow("DrawingButton", "FontStyle", "<f:FontStyle>italic</f:FontStyle>")]
    [DataRow("DrawingButton", "CornerRadius", "<c:CornerRadius>4,8</c:CornerRadius>")]
    [DataRow("DrawingButton", "Background", "<m:SolidColorBrush Color=\"#1677ff\"/>")]
    [DataRow("DrawingButton", "Foreground", "<m:Brush>#1677ff</m:Brush>")]
    [DataRow("DrawingButton", "Foreground", "<x:Null/>")]
    [DataRow("DrawingButton", "Content", "<x:String> 中文, (value) </x:String>")]
    [DataRow("DrawingButton", "Content", "<x:String>{}{Binding literal}</x:String>")]
    [DataRow("DrawingButton", "Opacity", "<x:Double>0.5</x:Double>")]
    [DataRow("DrawingButton", "ZIndex", "<x:Int32>2</x:Int32>")]
    [DataRow("DrawingButton", "IsVisible", "<x:Boolean>true</x:Boolean>")]
    [DataRow("DrawingButton", "RenderTransform", "<r:DrawingTransform>translate(2,3)</r:DrawingTransform>")]
    [DataRow("DrawingButton", "Effects", "<r:IDrawingEffectChain>opacity(0.5)</r:IDrawingEffectChain>")]
    [DataRow("DrawingImageView", "Source", "<c:ImageSource>asset:badge.png</c:ImageSource>")]
    [DataRow("DrawingImageView", "Source", "<x:Null/>")]
    [DataRow("DrawingTextBlock", "Text", "<x:Null/>")]
    [DataRow("DrawingTextBlock", "MaxLines", "<x:Null/>")]
    [DataRow("DrawingGrid", "ColumnDefinitions", "<c:ColumnDefinitionCollection><c:ColumnDefinition Width=\"Auto\"/><c:ColumnDefinition Width=\"2*\"/></c:ColumnDefinitionCollection>")]
    public void DrawingPropertiesReuseTheStyleTypedValueCatalog(string owner, string property, string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Object(owner, property, value));
        Assert.AreEqual(0, result.Code, result.Errors);
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("visual")]
    [DataRow("owned")]
    [DataRow("blueprint")]
    public void TemplatesUseTypedValuesOnVisualOwnedAndBlueprintPaths(string path)
    {
        var button = "<d:DrawingButton><d:DrawingButton.Margin><c:Thickness>4,8</c:Thickness></d:DrawingButton.Margin><d:DrawingButton.FontFamily><f:FontFamily>system</f:FontFamily></d:DrawingButton.FontFamily><d:DrawingButton.Opacity><x:Double>0.5</x:Double></d:DrawingButton.Opacity></d:DrawingButton>";
        var content = path switch
        {
            "visual" => button,
            "owned" => "<d:DrawingContentControl><d:DrawingContentControl.Content>" + button + "</d:DrawingContentControl.Content></d:DrawingContentControl>",
            _ => "<d:DrawingPanel><d:DrawingPanel.Resources>" + button.Replace("<d:DrawingButton>", "<d:DrawingButton x:Key=\"clone\" x:Shared=\"False\">", StringComparison.Ordinal) + "</d:DrawingPanel.Resources><d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content></d:DrawingContentControl></d:DrawingPanel>"
        };
        var result = BuiltInCompilerMetadataContractTests.Compile("<ControlTemplate" + Namespaces.Replace("xmlns=\"urn:mxui:drawing\"", "xmlns=\"urn:mxui:drawing-template\"", StringComparison.Ordinal) + " TargetType=\"DrawingContentControl\">" + content + "</ControlTemplate>");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, path == "visual" ? "context.Set(" : ".SetValue(");
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void NativeRootChildAndDrawingHostAcceptTypedScalarProperties()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:r="using:MicroSugar.Mxui.Rendering.Hosting" xmlns:d="urn:mxui:drawing">
              <Window.Title><x:String>typed window</x:String></Window.Title>
              <StackPanel><Button><Button.Content><x:String>native button</x:String></Button.Content><Button.Width><x:Double>120</x:Double></Button.Width></Button>
                <r:DrawingContentView><r:DrawingContentView.Width><x:Double>640</x:Double></r:DrawingContentView.Width><d:DrawingScene><d:DrawingButton/></d:DrawingScene></r:DrawingContentView>
              </StackPanel>
            </Window>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".Title = \"typed window\"");
        StringAssert.Contains(result.Generated, ".Width = 640d");
        FrameworkStyleValueContractTests.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("DrawingButton", "FontFamily", "<x:Null/>")]
    [DataRow("DrawingTextBox", "Text", "<x:Null/>")]
    [DataRow("DrawingButton", "Margin", "<c:Thickness Unknown=\"4\"/>")]
    [DataRow("DrawingButton", "Margin", "<c:Thickness><c:Thickness.Unknown>4</c:Thickness.Unknown></c:Thickness>")]
    [DataRow("DrawingButton", "Opacity", "<x:Double>2</x:Double>")]
    [DataRow("DrawingButton", "Width", "<x:Double>NaN</x:Double>")]
    [DataRow("DrawingButton", "ZIndex", "<x:Double>2</x:Double>")]
    [DataRow("DrawingButton", "Content", "<x:String>{Binding Caption}</x:String>")]
    [DataRow("DrawingButton", "FontFamily", "<f:FontFamily>{DynamicResource font}</f:FontFamily>")]
    [DataRow("DrawingButton", "Background", "<m:SolidColorBrush Color=\"#fff\" x:Key=\"value\"/>")]
    [DataRow("DrawingButton", "Background", "<m:Color>#fff</m:Color>")]
    [DataRow("DrawingButton", "FontWeight", "<f:FontWeight>1001</f:FontWeight>")]
    [DataRow("DrawingButton", "Margin", "<c:Thickness>1</c:Thickness><c:Thickness>2</c:Thickness>")]
    [DataRow("DrawingButton", "Margin", "text<c:Thickness>1</c:Thickness>")]
    public void InvalidTypedPropertyValuesFailBeforeGeneratedCode(string owner, string property, string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(Object(owner, property, value));
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "MXUI");
    }

    [TestMethod]
    [DataRow("<DrawingButton Margin=\"1\"><DrawingButton.Margin><c:Thickness>2</c:Thickness></DrawingButton.Margin></DrawingButton>")]
    [DataRow("<DrawingButton margin=\"1\"><DrawingButton.Margin><c:Thickness>2</c:Thickness></DrawingButton.Margin></DrawingButton>")]
    [DataRow("<DrawingButton><DrawingButton.Margin Bad=\"1\"><c:Thickness>2</c:Thickness></DrawingButton.Margin></DrawingButton>")]
    [DataRow("<DrawingButton><DrawingButton.Margin><c:Thickness>2</c:Thickness></DrawingButton.Margin><DrawingButton.Margin><c:Thickness>3</c:Thickness></DrawingButton.Margin></DrawingButton>")]
    public void DuplicateAndMalformedPropertySectionsAreRejected(string body)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(body.Insert(body.IndexOf('>'), Namespaces));
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    [DataRow("<Button Width=\"120\"><Button.Width><x:Double>140</x:Double></Button.Width></Button>")]
    [DataRow("<Button><Button.Width><x:String>140</x:String></Button.Width></Button>")]
    [DataRow("<r:DrawingContentView Width=\"640\"><r:DrawingContentView.Width><x:Double>600</x:Double></r:DrawingContentView.Width><d:DrawingScene/></r:DrawingContentView>")]
    [DataRow("<r:DrawingContentView><r:DrawingContentView.Width><x:String>600</x:String></r:DrawingContentView.Width><d:DrawingScene/></r:DrawingContentView>")]
    public void NativeAndDrawingHostKeepDuplicateAndTypeChecks(string body)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("<Window xmlns=\"using:MicroSugar.Mxui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:r=\"using:MicroSugar.Mxui.Rendering.Hosting\" xmlns:d=\"urn:mxui:drawing\">" + body + "</Window>");
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    public void GeneratedSampleUsesLocalTypedFontWithoutLosingItsBinding()
    {
        TestAppContext.EnsureInitialized();
        using var window = new MicroSugar.Mxui.RenderSample.RenderSampleWindow();
        var meter = ((DrawingStack)window.CustomValueScene.Children.Single()).Children.OfType<MicroSugar.Mxui.RenderSample.DrawingSampleMeter>().Single();
        Assert.AreEqual(FontFamily.System, meter.FontFamily);
        Assert.AreEqual(FontWeight.Bold, meter.FontWeight);
        Assert.AreEqual(new CornerRadius(6), meter.CornerRadius);
        window.MetricExample.Advance();
        Assert.AreEqual(window.MetricExample.Reading, meter.SampleReading);
    }
}
