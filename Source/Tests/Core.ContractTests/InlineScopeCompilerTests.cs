using MicroSugar.Mxui.DrawControls;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class InlineScopeCompilerTests
{
    private static DrawingStack Create(string body)
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="DrawingTextBlock">
            """ + body + "</DrawingStack>");
        Assert.AreEqual(0, result.Code, result.Errors);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(DrawingPanel).Assembly.Location).Append(typeof(BindableObject).Assembly.Location)
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Scope" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(result.Generated)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        return (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
    }

    [TestMethod]
    public void TwoLevels() => NestedControlTemplatesUseNearestOwner("TwoLevels");

    [TestMethod, DataRow("ControlTemplate"), DataRow("ControlTheme"), DataRow("Style"), DataRow("DataTemplate")]
    public void NestedControlTemplatesUseNearestOwner(string host)
    {
        const string inner = """
            <DrawingButton FontSize="23"><DrawingButton.Template>
              <ControlTemplate><DrawingTextBlock FontSize="{TemplateBinding FontSize}"/></ControlTemplate>
            </DrawingButton.Template></DrawingButton>
            """;
        var middle = host == "TwoLevels"
            ? "<DrawingButton FontSize='17'><DrawingButton.Template><ControlTemplate>" + inner +
                "</ControlTemplate></DrawingButton.Template></DrawingButton>"
            : inner;
        var template = "<ControlTemplate TargetType='DrawingButton'>" + middle + "</ControlTemplate>";
        var setter = "<Setter Property='Template'>" + template + "</Setter>";
        var content = host switch
        {
            "ControlTheme" => "<DrawingStack.Resources><ControlTheme x:Key='outer' TargetType='DrawingButton'>" + setter +
                "</ControlTheme></DrawingStack.Resources><DrawingButton Theme='{StaticResource outer}'/>",
            "Style" => "<DrawingStack.Styles><Style Selector='DrawingButton'>" + setter +
                "</Style></DrawingStack.Styles><DrawingButton/>",
            "DataTemplate" => "<DrawingButton><DrawingButton.ContentTemplate><DataTemplate>" + inner +
                "</DataTemplate></DrawingButton.ContentTemplate></DrawingButton>",
            _ => "<DrawingButton><DrawingButton.Template>" + template + "</DrawingButton.Template></DrawingButton>"
        };
        using var page = Create(content);
        var outer = (DrawingButton)page.Children[0];
        outer.FontSize = 14;
        page.Measure(400, 200);
        var nested = (DrawingButton)(host == "DataTemplate" ? outer.ContentTemplate!.Create(null) : outer.TemplateRoot!);
        nested.Measure(300, 100);
        if (host == "TwoLevels")
        {
            nested = (DrawingButton)nested.TemplateRoot!;
            nested.Measure(200, 80);
        }
        var text = (DrawingTextBlock)nested.TemplateRoot!;
        Assert.AreEqual(23d, text.FontSize);
        nested.FontSize = 29;
        Assert.AreEqual(29d, text.FontSize);
        if (host == "DataTemplate") nested.Dispose();
    }
    private const string TextTree = """
        <DrawingTextBlock x:DataType="DrawingTextBlock"><DrawingSpan><DrawingSpan><DrawingRun Text="{Binding Text, FallbackValue={StaticResource msg}, TargetNullValue={StaticResource msg}}"/></DrawingSpan></DrawingSpan></DrawingTextBlock>
        """;

    private static void CheckResource(DrawingTextBlock block, string expected)
    {
        using var model = new DrawingTextBlock { Text = null };
        block.DataContext = model;
        var nested = block.Inlines.OfType<DrawingSpan>().Single().Inlines.OfType<DrawingSpan>().Single();
        var run = nested.Inlines.OfType<DrawingRun>().Single(item => !string.IsNullOrWhiteSpace(item.Text));
        Assert.AreEqual(expected, run.Text);
        model.Text = "changed";
        Assert.AreEqual("changed", run.Text);
    }

    [TestMethod]
    public void InlineResourceFormatting()
    {
        using var page = Create("""
            <DrawingStack.Resources><x:Double x:Key="size">23</x:Double><x:String x:Key="msg">host</x:String></DrawingStack.Resources>
            <DrawingButton><DrawingTextBlock><DrawingSpan FontSize="{StaticResource size}"><DrawingRun Text="A"/><DrawingInlineUIContainer><DrawingTextBlock Text="{StaticResource msg}"/></DrawingInlineUIContainer><DrawingRun Text="B"/></DrawingSpan></DrawingTextBlock></DrawingButton>
            """);
        var block = (DrawingTextBlock)((DrawingButton)page.Children[0]).Content!;
        var span = (DrawingSpan)block.Inlines[0];
        Assert.AreEqual(23d, span.FontSize);
        Assert.AreEqual("A", ((DrawingRun)span.Inlines[0]).Text);
        Assert.AreEqual("host", ((DrawingTextBlock)((DrawingInlineUIContainer)span.Inlines[1]).Child!).Text);
        Assert.AreEqual("B", ((DrawingRun)span.Inlines[2]).Text);
    }

    [TestMethod]
    public void InlineResourcePage()
    {
        using var page = Create("<DrawingStack.Resources><x:String x:Key='msg'>page</x:String></DrawingStack.Resources>" +
            "<DrawingButton>" + TextTree + "</DrawingButton>");
        CheckResource((DrawingTextBlock)((DrawingButton)page.Children[0]).Content!, "page");
    }

    [TestMethod]
    public void InlineResourceDataTemplate()
    {
        using var page = Create("<DrawingButton><DrawingButton.ContentTemplate><DataTemplate><DrawingBorder>" +
            "<DrawingBorder.Resources><x:String x:Key='msg'>ancestor</x:String></DrawingBorder.Resources>" +
            TextTree + "</DrawingBorder></DataTemplate></DrawingButton.ContentTemplate></DrawingButton>");
        using var border = (DrawingBorder)((DrawingButton)page.Children[0]).ContentTemplate!.Create(null);
        CheckResource((DrawingTextBlock)border.Child!, "ancestor");
    }

    [TestMethod]
    public void InlineResourceControlTemplate()
    {
        using var scene = new DrawingScene(null);
        scene.Resources["msg"] = "app";
        using var page = Create("<DrawingContentControl><DrawingContentControl.Template><ControlTemplate>" +
            TextTree + "</ControlTemplate></DrawingContentControl.Template></DrawingContentControl>");
        scene.Children.Add(page);
        page.Measure(400, 200);
        CheckResource((DrawingTextBlock)((DrawingContentControl)page.Children[0]).TemplateRoot!, "app");
    }
}
