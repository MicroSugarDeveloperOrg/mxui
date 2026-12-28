using MicroSugar.Mxui.Drawing.Css.Compiler;
using System.Xml.Linq;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlIncludeExpanderContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [TestMethod]
    public void NestedRelativeFragmentsExpandBeforeObjectCompilation()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        var resourcePath = Path.GetFullPath(Path.Combine("fixtures", "Parts", "resources.mxaml"));
        var colorPath = Path.GetFullPath(Path.Combine("fixtures", "colors.mxaml"));
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [resourcePath] = $"""
                <x:Fragment xmlns:x="{XamlNamespace}" xmlns="urn:mxui:drawing">
                  <x:Double x:Key="size">31</x:Double>
                  <x:Include Source="../colors.mxaml" />
                </x:Fragment>
                """,
            [colorPath] = $"""
                <x:Fragment xmlns:x="{XamlNamespace}">
                  <x:String x:Key="label">Included</x:String>
                </x:Fragment>
                """
        };
        var source = $$"""
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="{{XamlNamespace}}">
              <DrawingPanel.Resources><x:Include Source="Parts/resources.mxaml" /></DrawingPanel.Resources>
              <DrawingButton width="{StaticResource size}" content="{StaticResource label}" />
            </DrawingPanel>
            """;
        var expanded = DrawingXamlIncludeExpander.Expand(source, root, path => files[path]);
        Assert.IsFalse(XDocument.Parse(expanded).Descendants(XNamespace.Get(XamlNamespace) + "Include").Any());
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["width", "content"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double),
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String)
        };
        var generated = DrawingXamlObjectCompiler.Compile(expanded, "Generated", "Factory", objects, properties);
        StringAssert.Contains(generated, "Resources.Add(\"size\", 31d)");
        StringAssert.Contains(generated, "Resources.Add(\"label\", \"Included\")");
    }

    [TestMethod]
    public void IncludesExpandForStyleFrontendToo()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "styles.mxaml"));
        var part = Path.GetFullPath(Path.Combine("fixtures", "Parts", "button.mxaml"));
        var source = $"""
            <StyleSheet xmlns="urn:mxui:drawing-style" xmlns:x="{XamlNamespace}">
              <x:Include Source="Parts/button.mxaml" />
            </StyleSheet>
            """;
        var expanded = DrawingXamlIncludeExpander.Expand(source, root, path => path == part
            ? $"<Style Selector=\"DrawingButton\" xmlns=\"urn:mxui:drawing-style\"><Setter Property=\"content\" Value=\"Included\" /></Style>"
            : throw new InvalidOperationException(path));
        var generated = DrawingXamlStyleCompiler.Compile(expanded, "Generated", "Factory",
            new Dictionary<string, string> { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
            new Dictionary<string, DrawingCssPropertySymbol>
            {
                ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String)
            });
        StringAssert.Contains(generated, "\"Included\"");
    }

    [TestMethod]
    public void NestedIncludeBindingErrorPointsToOriginalFileAndLine()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        var outer = Path.GetFullPath(Path.Combine("fixtures", "Parts", "outer.mxaml"));
        var leaf = Path.GetFullPath(Path.Combine("fixtures", "Parts", "leaf.mxaml"));
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [outer] = $"<x:Fragment xmlns:x=\"{XamlNamespace}\"><x:Include Source=\"leaf.mxaml\" /></x:Fragment>",
            [leaf] = $$"""
                <x:Fragment xmlns:x="{{XamlNamespace}}" xmlns="urn:mxui:drawing">
                  <DrawingButton content="{Binding Missing}" />
                </x:Fragment>
                """
        };
        var source = $"<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"{XamlNamespace}\"><x:Include Source=\"Parts/outer.mxaml\" /></DrawingPanel>";
        var document = DrawingXamlIncludeExpander.ExpandWithOrigins(source, root, path => files[path], out var expanded);
        Assert.IsTrue(expanded);
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["content"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String)
        };
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(document,
            "Generated", "Factory", objects, properties,
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>()));
        StringAssert.Contains(error.Message, leaf);
        StringAssert.Contains(error.Message, "line 2, column");
        StringAssert.Contains(error.Message, "Binding Missing");
    }

    [TestMethod]
    public void TemplateIncludeBindingErrorPointsToIncludedFile()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "template.mxaml"));
        var part = Path.GetFullPath(Path.Combine("fixtures", "Parts", "button.mxaml"));
        var source = $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:x=\"{XamlNamespace}\" TargetType=\"DrawingContentControl\"><x:Include Source=\"Parts/button.mxaml\" /></ControlTemplate>";
        var included = """
            <d:DrawingButton xmlns:d="urn:mxui:drawing">
              <d:DrawingButton.content>{Binding Missing}</d:DrawingButton.content>
            </d:DrawingButton>
            """;
        var document = DrawingXamlIncludeExpander.ExpandWithOrigins(source, root,
            path => path == part ? included : throw new InvalidOperationException(path), out _);
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["content"]),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl", DrawingXamlContentKind.Content, [])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String)
        };
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(document,
            "Generated", "Factory", objects, properties,
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>()));
        StringAssert.Contains(error.Message, part);
        StringAssert.Contains(error.Message, "line 2, column");
        StringAssert.Contains(error.Message, "<DrawingButton>.DrawingButton.content");
    }

    [TestMethod]
    public void RootBindingErrorPointsToInputFileWithoutIncludes()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        var source = """
            <DrawingButton xmlns="urn:mxui:drawing"
                           content="{Binding Missing}" />
            """;
        var document = DrawingXamlIncludeExpander.ExpandWithOrigins(source, root,
            _ => throw new InvalidOperationException("No include should be read."), out var expanded);
        Assert.IsFalse(expanded);
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["content"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String)
        };
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(document,
            "Generated", "Factory", objects, properties,
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>()));
        StringAssert.Contains(error.Message, root);
        StringAssert.Contains(error.Message, "line 2, column");
    }

    [TestMethod]
    public void IncludedUnknownPropertyAndResourceErrorsUseOriginalLocations()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        var part = Path.GetFullPath(Path.Combine("fixtures", "part.mxaml"));
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["content"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String)
        };
        FormatException Compile(string source, string included)
        {
            var document = DrawingXamlIncludeExpander.ExpandWithOrigins(source, root,
                path => path == part ? included : throw new InvalidOperationException(path), out _);
            return Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(document,
                "Generated", "Factory", objects, properties,
                new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
                new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
                new Dictionary<string, DrawingXamlBindingConverterSymbol>()));
        }
        var propertySource = $"<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"{XamlNamespace}\"><x:Include Source=\"part.mxaml\" /></DrawingPanel>";
        var propertyError = Compile(propertySource, """
            <DrawingButton xmlns="urn:mxui:drawing"
                           unknown="bad" />
            """);
        StringAssert.Contains(propertyError.Message, part);
        StringAssert.Contains(propertyError.Message, "line 2, column");
        StringAssert.Contains(propertyError.Message, "<DrawingButton>.unknown");

        var resourceSource = $"<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"{XamlNamespace}\"><DrawingPanel.Resources><x:Include Source=\"part.mxaml\" /></DrawingPanel.Resources></DrawingPanel>";
        var resourceError = Compile(resourceSource, $"""
            <x:Fragment xmlns:x="{XamlNamespace}">
              <x:Double x:Key="size">bad</x:Double>
            </x:Fragment>
            """);
        StringAssert.Contains(resourceError.Message, part);
        StringAssert.Contains(resourceError.Message, "line 2, column");
        StringAssert.Contains(resourceError.Message, "<Double>");
        StringAssert.Contains(resourceError.Message, "Invalid Double CSS literal");
    }

    [TestMethod]
    public void TemplateStructuralErrorsUseOriginalLocations()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "template.mxaml"));
        var part = Path.GetFullPath(Path.Combine("fixtures", "part.mxaml"));
        var source = $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:x=\"{XamlNamespace}\" TargetType=\"DrawingContentControl\"><x:Include Source=\"part.mxaml\" /></ControlTemplate>";
        var document = DrawingXamlIncludeExpander.ExpandWithOrigins(source, root,
            path => path == part ? "<d:Unknown xmlns:d=\"urn:mxui:drawing\" />" :
                throw new InvalidOperationException(path), out _);
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl", DrawingXamlContentKind.Content, [])
        };
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(document,
            "Generated", "Factory", objects, new Dictionary<string, DrawingCssPropertySymbol>(),
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>()));
        StringAssert.Contains(error.Message, part);
        StringAssert.Contains(error.Message, "line 1, column");
        StringAssert.Contains(error.Message, "Unknown template element");

        const string invalidRoot = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" TargetType="DrawingContentControl">
            </ControlTemplate>
            """;
        document = DrawingXamlIncludeExpander.ExpandWithOrigins(invalidRoot, root,
            _ => throw new InvalidOperationException("No include should be read."), out _);
        error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(document,
            "Generated", "Factory", objects, new Dictionary<string, DrawingCssPropertySymbol>(),
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>()));
        StringAssert.Contains(error.Message, root);
        StringAssert.Contains(error.Message, "line 1, column");
        StringAssert.Contains(error.Message, "exactly one visual root");
    }

    [TestMethod]
    public void RejectsCyclesEscapesAbsolutePathsAndMalformedIncludes()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        var a = Path.GetFullPath(Path.Combine("fixtures", "a.mxaml"));
        var b = Path.GetFullPath(Path.Combine("fixtures", "b.mxaml"));
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [a] = $"<x:Fragment xmlns:x=\"{XamlNamespace}\"><x:Include Source=\"b.mxaml\" /></x:Fragment>",
            [b] = $"<x:Fragment xmlns:x=\"{XamlNamespace}\"><x:Include Source=\"a.mxaml\" /></x:Fragment>"
        };
        string Wrap(string include) => $"<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"{XamlNamespace}\">{include}</DrawingPanel>";
        void Fails(string include) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlIncludeExpander.Expand(Wrap(include), root, path => files[path]));

        Fails("<x:Include Source=\"a.mxaml\" />");
        Fails("<x:Include Source=\"../outside.mxaml\" />");
        Fails($"<x:Include Source=\"{Path.GetFullPath(Path.Combine("fixtures", "a.mxaml"))}\" />");
        Fails("<x:Include Source=\"a.txt\" />");
        Fails("<x:Include Source=\"a.mxaml\">text</x:Include>");
        Fails("<x:Include Source=\"a.mxaml\" Extra=\"bad\" />");
    }

    [TestMethod]
    public void IncludeFailuresPointToDirectiveOrMalformedIncludedFile()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "main.mxaml"));
        var part = Path.GetFullPath(Path.Combine("fixtures", "part.mxaml"));
        var source = $"""
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="{XamlNamespace}">
              <x:Include Source="../outside.mxaml" />
            </DrawingPanel>
            """;
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlIncludeExpander.ExpandWithOrigins(
            source, root, _ => throw new InvalidOperationException("No file should be read."), out _));
        StringAssert.Contains(error.Message, root);
        StringAssert.Contains(error.Message, "line 2, column");
        StringAssert.Contains(error.Message, "<x:Include>");

        source = source.Replace("../outside.mxaml", "part.mxaml", StringComparison.Ordinal);
        error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlIncludeExpander.ExpandWithOrigins(
            source, root, path => path == part ? "<DrawingButton>\n<broken>" :
                throw new InvalidOperationException(path), out _));
        StringAssert.Contains(error.Message, part);
        StringAssert.Contains(error.Message, "line 2, column");
        StringAssert.Contains(error.Message, "Invalid drawing XAML document");
    }

    [TestMethod]
    public void IncludedStyleSetterErrorPointsToIncludedFile()
    {
        var root = Path.GetFullPath(Path.Combine("fixtures", "style.mxaml"));
        var part = Path.GetFullPath(Path.Combine("fixtures", "Part", "button.mxaml"));
        var source = $"<StyleSheet xmlns=\"urn:mxui:drawing-style\" xmlns:x=\"{XamlNamespace}\"><x:Include Source=\"Part/button.mxaml\" /></StyleSheet>";
        const string included = """
            <Style xmlns="urn:mxui:drawing-style" Selector="DrawingButton">
              <Setter Property="width" Value="bad" />
            </Style>
            """;
        var document = DrawingXamlIncludeExpander.ExpandWithOrigins(source, root,
            path => path == part ? included : throw new InvalidOperationException(path), out _);
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(document,
            "Generated", "Factory",
            new Dictionary<string, string> { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" },
            new Dictionary<string, DrawingCssPropertySymbol>
            {
                ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double)
            }));
        StringAssert.Contains(error.Message, part);
        StringAssert.Contains(error.Message, "line 2, column");
        StringAssert.Contains(error.Message, "<Setter>");
    }
}
