using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingControlTemplateLayoutCompilerTests
{
    private const string P = "global::MicroSugar.Mxui.DrawControls.";
    private static readonly Dictionary<string, DrawingCssPropertySymbol> Properties = new()
    {
        ["Content"] = new(P + "DrawingContentControl.ContentProperty", DrawingCssValueKind.Object, true),
        ["Text"] = new(P + "DrawingTextBlock.TextProperty", DrawingCssValueKind.String, true),
        ["TextAlignment"] = new(P + "DrawingTextBlock.TextAlignmentProperty", DrawingCssValueKind.TextLayoutAlignment),
        ["FontSize"] = new(P + "DrawingElement.FontSizeProperty", DrawingCssValueKind.Double),
        ["Width"] = new(P + "DrawingElement.WidthProperty", DrawingCssValueKind.Double),
        ["Background"] = new(P + "DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush, true),
        ["Foreground"] = new(P + "DrawingTextBlock.ForegroundProperty", DrawingCssValueKind.Brush, true,
            new Dictionary<string,string> { [P + "DrawingButton"] = P + "DrawingTemplatedControl.ForegroundProperty" }),
        ["Padding"] = new(P + "DrawingContentPresenter.PaddingProperty", DrawingCssValueKind.Thickness, false,
            new Dictionary<string,string> { [P + "DrawingButton"] = P + "DrawingTemplatedControl.PaddingProperty" })
    };
    private static readonly Dictionary<string, DrawingXamlObjectSymbol> Objects = new()
    {
        ["DrawingButton"] = new(P + "DrawingButton", DrawingXamlContentKind.None, Properties.Keys.ToArray()),
        ["DrawingBorder"] = new(P + "DrawingBorder", DrawingXamlContentKind.Content, Properties.Keys.ToArray(), P + "DrawingDecorator.ChildProperty"),
        ["DrawingTextBlock"] = new(P + "DrawingTextBlock", DrawingXamlContentKind.None, Properties.Keys.ToArray())
    };
    private const string Body = """
        <d:DrawingBorder Padding="{TemplateBinding Padding}" Background="{TemplateBinding Background}">
          <d:DrawingTextBlock Text="{TemplateBinding Content, StringFormat='{0}'}" Foreground="{TemplateBinding Foreground}" FontSize="{TemplateBinding FontSize}" TextAlignment="Center" />
        </d:DrawingBorder>
        """;
    private static string Compile(string body) => DrawingXamlTemplateCompiler.Compile(
        "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"DrawingButton\">" + body + "</ControlTemplate>",
        "Generated", "ControlLayout", Objects, Properties);
    private static DrawingControlTemplate Load(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(DrawingControlTemplate).Assembly.Location).Append(typeof(BindableObject).Assembly.Location)
            .Append(typeof(MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("ControlLayout" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var output = new MemoryStream(); var result = compilation.Emit(output);
        Assert.IsTrue(result.Success, string.Join("\n", result.Diagnostics));
        return (DrawingControlTemplate)System.Reflection.Assembly.Load(output.ToArray()).GetType("Generated.ControlLayout")!.GetMethod("Create")!.Invoke(null, null)!;
    }
    [TestMethod]
    public void CompiledTemplateReadsOwnerPropertiesAndKeepsFreshOriginalFactoryAndHotReloadPlan()
    {
        var source = Compile(Body); StringAssert.Contains(source, "LayoutPlan = CreateLayoutPlan()");
        var template = Load(source); Assert.IsNotNull(template.LayoutPlan);
        using var owner = new DrawingButton { Theme = null, Content = "caption", Padding = new(12) };
        using var root = template.Create(owner); Assert.IsInstanceOfType<DrawingBorder>(root);
        var text = template.LayoutPlan.Bindings.Single(binding => binding.Property == DrawingTextBlock.TextProperty);
        Assert.AreEqual("caption", text.Read(owner)); Assert.AreSame(DrawingContentControl.ContentProperty, text.SourceProperty);
        owner.Content = 42; Assert.AreEqual("42", text.Read(owner));
        Assert.AreEqual(new Thickness(12), template.LayoutPlan.Bindings.Single(binding => binding.Property == DrawingContentPresenter.PaddingProperty).Read(owner));
        Assert.AreNotSame(template.LayoutPlan, Load(source).LayoutPlan);
        Assert.AreEqual("alternate", Load(Compile(Body.Replace("StringFormat='{0}'", "StringFormat='alternate'")))
            .LayoutPlan!.Bindings.Single(binding => binding.Property == DrawingTextBlock.TextProperty).Read(owner));
    }
    [TestMethod]
    [DataRow("x:Name=\"privatePart\"")]
    [DataRow("Foreground=\"{DynamicResource accent}\"")]
    [DataRow("Width=\"{TemplateBinding Width, Mode=TwoWay}\"")]
    public void NamesResourcesAndSourceWritingKeepOriginalInitialization(string attribute)
    {
        var source = Compile("<d:DrawingBorder " + attribute + "><d:DrawingTextBlock Text=\"literal\" /></d:DrawingBorder>");
        Assert.IsFalse(source.Contains("CreateLayoutPlan", StringComparison.Ordinal));
        StringAssert.Contains(source, "context =>");
    }
    [TestMethod]
    public void TemplateFormattingUsesNormalBindingValidationAndRejectsSourceWriting()
    {
        Assert.ThrowsExactly<FormatException>(() => Compile(Body.Replace("StringFormat='{0}'", "StringFormat='{0}', Mode=TwoWay")));
        Assert.ThrowsExactly<FormatException>(() => Compile(Body.Replace("StringFormat='{0}'", "StringFormat='{'")));
    }
    [TestMethod]
    public void WithResourcesPreservesThePlanButNotAnAdapterFromAnotherDeclarationScope()
    {
        var template = Load(Compile(Body)); var resources = new DrawingResourceDictionary();
        var wrapped = template.WithResources(resources); Assert.AreSame(template.LayoutPlan, wrapped.LayoutPlan);
        Assert.AreNotSame(template.LayoutAdapter, wrapped.LayoutAdapter);
    }
}
