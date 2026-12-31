using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlObjectCompilerContractTests
{
    [TestMethod]
    public void InlineAndKeyedTemplatesRenderIdenticalNonemptyPixels()
    {
        const string prefix = "global::MicroSugar.Mxui.DrawControls.";
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new(prefix + "DrawingScene", DrawingXamlContentKind.Content, []),
            ["DrawingButton"] = new(prefix + "DrawingButton", DrawingXamlContentKind.None, ["Template"]),
            ["DrawingBorder"] = new(prefix + "DrawingBorder", DrawingXamlContentKind.None, ["Background"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["Template"] = new(prefix + "DrawingTemplatedControl.TemplateProperty", DrawingCssValueKind.Object),
            ["Background"] = new(prefix + "DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush)
        };
        string Generate(string name, string content) => DrawingXamlObjectCompiler.Compile(
            """<DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">"""
            + content + "</DrawingScene>", "Example", name, objects, properties);
        const string template = """<ControlTemplate TargetType="{x:Type DrawingButton}"><DrawingBorder Background="Red"/></ControlTemplate>""";
        var inline = Generate("Inline", $"<DrawingButton><DrawingButton.Template>{template}</DrawingButton.Template></DrawingButton>");
        var keyed = Generate("Keyed", "<DrawingScene.Resources>" + template.Replace("<ControlTemplate ", "<ControlTemplate x:Key='chrome' ") +
            "</DrawingScene.Resources><DrawingButton Template='{StaticResource chrome}'/>");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(DrawingPanel).Assembly.Location).Append(typeof(BindableObject).Assembly.Location)
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("TemplatePixels" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(inline), CSharpSyntaxTree.ParseText(keyed)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        byte[] Render(string name)
        {
            using var scene = (DrawingScene)assembly.GetType("Example." + name)!.GetMethod("Create")!.Invoke(null, null)!;
            return scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(160, 80))).CopyRgba32Pixels();
        }
        var pixels = Render("Inline");
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels.Skip(4 * (40 * 160 + 80)).Take(4).ToArray());
        CollectionAssert.AreEqual(pixels, Render("Keyed"));
    }

    [TestMethod]
    public void InlineButtonTemplateInfersTargetAndRejectsWrongTypeOrKey()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Template"]),
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, [])
        };
        string Compile(string attributes) => DrawingXamlObjectCompiler.Compile($"""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton><DrawingButton.Template>
                <ControlTemplate {attributes}><DrawingPanel /></ControlTemplate>
              </DrawingButton.Template></DrawingButton>
            </DrawingScene>
            """, "Example", "Scene", objects, new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(Compile(""), "DrawingPanel");
        Assert.ThrowsExactly<FormatException>(() => Compile("TargetType='DrawingPanel'"));
        Assert.ThrowsExactly<FormatException>(() => Compile("x:Key='invalid'"));
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void FailedGeneratedConstructionRetiresPendingStylesAndPreservesBuildError(bool page)
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingUserControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingUserControl", DrawingXamlContentKind.Children, []),
            ["Probe"] = new("global::Generated.Probe", DrawingXamlContentKind.None, ["Fail"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Fail"] = new("global::Generated.Probe.FailProperty", DrawingCssValueKind.Boolean) };
        var generated = page
            ? DrawingXamlObjectCompiler.CompilePage("""
                <DrawingUserControl xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Generated.Page">
                  <Probe Fail="true" />
                </DrawingUserControl>
                """, "Generated", "Page", objects, properties)
            : DrawingXamlObjectCompiler.Compile("<Probe xmlns=\"urn:mxui:drawing\" Fail=\"true\" />", "Generated", "Factory", objects, properties);
        const string code = """
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.Data;
            using MicroSugar.Mxui.DrawControls;
            namespace Generated;
            public class Probe : DrawingButton
            {
                public static Probe Last;
                public static int Templates;
                public static readonly BindableProperty<Probe, bool> FailProperty =
                    BindableProperty<Probe, bool>.Create("Fail", false,
                        propertyChanged: static (_, _, value) => { if (value) throw new System.InvalidOperationException("build-error"); });
                public Probe()
                {
                    Last = this;
                    Theme = new DrawingControlTheme(typeof(Probe), template: new DrawingControlTemplate(_ =>
                    { Templates++; throw new System.InvalidOperationException("pending-template-must-not-run"); }));
                }
            }
            public partial class Page { public Page() { InitializeModule(); } }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(DrawingPanel).Assembly.Location, typeof(BindableObject).Assembly.Location }).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("FailedConstruction" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(page ? code : code.Replace("public partial class Page { public Page() { InitializeModule(); } }", "")),
             CSharpSyntaxTree.ParseText(generated)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes); Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        var error = Assert.ThrowsExactly<System.Reflection.TargetInvocationException>(() =>
        {
            if (page) Activator.CreateInstance(assembly.GetType("Generated.Page")!);
            else assembly.GetType("Generated.Factory")!.GetMethod("Create")!.Invoke(null, null);
        });
        Assert.IsInstanceOfType<InvalidOperationException>(error.InnerException);
        Assert.AreEqual("build-error", error.InnerException.Message);
        var probe = assembly.GetType("Generated.Probe")!;
        Assert.IsTrue(((DrawingButton)probe.GetField("Last")!.GetValue(null)!).IsDisposed);
        Assert.AreEqual(0, probe.GetField("Templates")!.GetValue(null));
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GeneratedPageRetiresOwnedControlsBeforeScopeWithdrawalAndKeepsBorrowedNodesAlive(bool failChild)
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingUserControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingUserControl", DrawingXamlContentKind.Children, []),
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["Probe"] = new("global::Generated.Probe", DrawingXamlContentKind.None, [])
        };
        var generated = DrawingXamlObjectCompiler.CompilePage("""
            <DrawingUserControl xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Generated.Page">
              <DrawingPanel><Probe x:Name="First"/><Probe x:Name="Second"/></DrawingPanel>
            </DrawingUserControl>
            """, "Generated", "Page", objects, new Dictionary<string, DrawingCssPropertySymbol>(), pageCssClassName: "PageStyles");
        const string code = """
            using MicroSugar.Mxui.DrawControls;
            namespace Generated;
            public class Probe : DrawingButton
            {
                public bool Fail;
                public int LiveRemovals, DeadRemovals;
                protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
                { if (IsDisposed) DeadRemovals++; else LiveRemovals++; base.OnTemplateRemoving(e); }
                protected override void OnDispose()
                { base.OnDispose(); if (Fail) throw new System.InvalidOperationException("child failed"); }
            }
            public static class PageStyles
            {
                public static DrawingStyleSheet Create() => new DrawingStyleSheet(new[] {
                    new DrawingStyleRule(DrawingStyleSelector.ForType<Probe>(), new[] {
                        new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty,
                            new DrawingControlTemplate(_ => new DrawingTextBlock { Theme = null })) }) });
            }
            public partial class Page
            {
                public Page() { InitializeModule(); }
                partial void OnGeneratedContentReady()
                {
                    if (First.TemplateRoot is null || Second.TemplateRoot is null)
                        throw new System.InvalidOperationException("Generated styles must settle before the ready callback.");
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(DrawingPanel).Assembly.Location, typeof(BindableObject).Assembly.Location }).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("PageRetirement" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(code), CSharpSyntaxTree.ParseText(generated)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes); Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        // Reflection executes the generated assembly only in this test harness.
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        var pageType = assembly.GetType("Generated.Page")!; var probeType = assembly.GetType("Generated.Probe")!;
        using var page = (DrawingUserControl)Activator.CreateInstance(pageType)!;
        var first = (DrawingButton)pageType.GetProperty("First")!.GetValue(page)!;
        var second = (DrawingButton)pageType.GetProperty("Second")!.GetValue(page)!;
        using var borrowed = (DrawingButton)Activator.CreateInstance(probeType)!;
        page.Children.Add(borrowed);
        Assert.IsNotNull(first.TemplateRoot); Assert.IsNotNull(second.TemplateRoot); Assert.IsNotNull(borrowed.TemplateRoot);
        foreach (var owned in new[] { first, second })
            owned.VisualParentChanged += (_, args) =>
            { if (args.NewParent is null) Assert.IsTrue(owned.IsDisposed, "Declared panels must not first detach live declarations to fallback ancestry."); };
        probeType.GetField("Fail")!.SetValue(first, failChild);
        if (failChild) Assert.ThrowsExactly<InvalidOperationException>(page.Dispose); else page.Dispose();
        Assert.IsTrue(first.IsDisposed); Assert.IsTrue(second.IsDisposed);
        foreach (var owned in new[] { first, second })
        {
            Assert.AreEqual(0, probeType.GetField("LiveRemovals")!.GetValue(owned));
            Assert.AreEqual(1, probeType.GetField("DeadRemovals")!.GetValue(owned));
        }
        Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.VisualParent); Assert.IsNull(borrowed.TemplateRoot);
        Assert.AreEqual(1, probeType.GetField("LiveRemovals")!.GetValue(borrowed));
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive, "Even failed retirement must release the style transaction.");
    }

    [TestMethod]
    public void SceneResourceDictionarySupportsSharedTemplateBasedOnAndPrivateThemeResources()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Background"]),
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, ["Background"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) };
        const string xaml = """
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources><ResourceDictionary>
                <ControlTemplate x:Key="chrome" TargetType="DrawingButton"><DrawingPanel /></ControlTemplate>
                <ControlTheme x:Key="base" TargetType="DrawingButton"><Setter Property="Template" Value="{StaticResource chrome}" /></ControlTheme>
                <ControlTheme x:Key="{x:Type DrawingButton}" TargetType="DrawingButton" BasedOn="{StaticResource base}">
                  <ControlTheme.Resources><Brush x:Key="accent">Red</Brush></ControlTheme.Resources>
                  <Setter Property="Background" Value="{DynamicResource accent}" />
                </ControlTheme>
              </ResourceDictionary></DrawingScene.Resources>
              <DrawingButton />
            </DrawingScene>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Example", "Scene", objects, properties);
        StringAssert.Contains(generated, "Scene_InlineResource1.Create(node0.Resources)");
        StringAssert.Contains(generated, "BasedOn resource was not found");
        StringAssert.Contains(generated, "resources: global::Example.Scene_InlineResource2_Resources.Create()");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("<ControlTheme.Resources>", "<ControlTheme.Resources Unexpected=\"true\">"),
            "Example", "Invalid", objects, properties));
    }

    [TestMethod]
    public void DrawingUserControlGeneratesInPlaceInitializerWithoutRequiringCss()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingUserControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingUserControl",
                DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["Foreground"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ForegroundProperty", DrawingCssValueKind.Brush) };
        const string xaml = """
            <DrawingUserControl xmlns="urn:mxui:drawing"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                x:Class="Generated.SamplePage">
              <DrawingButton x:Name="Action" Foreground="White" />
            </DrawingUserControl>
            """;
        var generated = DrawingXamlObjectCompiler.CompilePage(xaml, "Generated", "SamplePage", objects, properties);
        StringAssert.Contains(generated, "public partial class SamplePage : global::MicroSugar.Mxui.DrawControls.DrawingUserControl");
        StringAssert.Contains(generated, "private void InitializeModule()");
        StringAssert.Contains(generated, "public global::MicroSugar.Mxui.DrawControls.DrawingButton Action");
        StringAssert.Contains(generated, "this.Children.Add(node0)");
        Assert.IsFalse(generated.Contains("_PageStyle.Create()", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.CompilePage(
            xaml.Replace("Generated.SamplePage", "Generated.OtherPage", StringComparison.Ordinal),
            "Generated", "SamplePage", objects, properties));
    }

    [TestMethod]
    public void BrushAttributesResourcesAndGradientPropertyCompileWithoutCss()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene",
                DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["Background", "Foreground"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush),
            ["Foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ForegroundProperty", DrawingCssValueKind.Brush)
        };
        const string xaml = """
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:m="using:MicroSugar.Mxui.Media"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources>
                <Brush x:Key="text">White</Brush>
                <m:SolidColorBrush x:Key="accent" Color="DodgerBlue" />
              </DrawingScene.Resources>
              <DrawingButton Background="{StaticResource accent}" Foreground="{StaticResource text}" />
              <DrawingButton Foreground="Gold">
                <DrawingButton.Background>
                  <m:LinearGradientBrush StartPoint="0,0" EndPoint="1,1" SpreadMethod="Reflect">
                    <m:GradientStop Offset="0" Color="#1677ff" />
                    <m:GradientStop Offset="1" Color="Navy" />
                  </m:LinearGradientBrush>
                </DrawingButton.Background>
              </DrawingButton>
            </DrawingScene>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "NoCss", objects, properties);
        StringAssert.Contains(generated, "Colors.White");
        StringAssert.Contains(generated, "Colors.DodgerBlue");
        StringAssert.Contains(generated, "Colors.Gold");
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Media.LinearGradientBrush(");
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Point(0d, 0d)");
        StringAssert.Contains(generated, "{ SpreadMethod = global::MicroSugar.Mxui.Media.GradientSpreadMethod.Reflect }", "Standard SpreadMethod compiles to the init property.");
    }

    [TestMethod]
    public void InvalidBrushObjectIsRejectedAtBuildTime()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        { ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Background"]) };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush) };
        const string xaml = """
            <DrawingButton xmlns="urn:mxui:drawing"><DrawingButton.Background>
              <LinearGradientBrush><GradientStop Offset="0" Color="Red" /></LinearGradientBrush>
            </DrawingButton.Background></DrawingButton>
            """;
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml, "Generated", "InvalidBrush", objects, properties));
        StringAssert.Contains(error.Message, "at least two GradientStop");
    }

    [TestMethod]
    public void ImageSourceAndBorrowedLoaderCompileWithoutRuntimeDiscovery()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene",
                DrawingXamlContentKind.Children, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol>
                { ["ImageSourceLoader"] = new("ImageSourceLoader") }),
            ["DrawingImageView"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView",
                DrawingXamlContentKind.None, ["source", "alternative-text", "is-decorative"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["source"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView.SourceProperty",
                DrawingCssValueKind.ImageSource),
            ["alternative-text"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView.AlternativeTextProperty",
                DrawingCssValueKind.String),
            ["is-decorative"] = new("global::MicroSugar.Mxui.DrawControls.DrawingImageView.IsDecorativeProperty",
                DrawingCssValueKind.Boolean)
        };
        var borrowed = new Dictionary<string, DrawingXamlBorrowedObjectSymbol>
        { ["images"] = new("global::MicroSugar.Mxui.Rendering.IDrawingImageSourceLoader") };
        const string xaml = """
            <DrawingScene xmlns="urn:mxui:drawing">
              <DrawingScene.ImageSourceLoader>{BorrowedObject images}</DrawingScene.ImageSourceLoader>
              <DrawingImageView source="asset:assets/photo.png" alternative-text="Route map" is-decorative="false" />
            </DrawingScene>
            """;
        var code = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Images", objects,
            properties, borrowedObjects: borrowed);
        StringAssert.Contains(code, "IDrawingImageSourceLoader borrowed_images");
        StringAssert.Contains(code, "ImageSource.FromAsset(\"assets/photo.png\")");
        StringAssert.Contains(code, "DrawingImageView.AlternativeTextProperty");
        StringAssert.Contains(code, "DrawingImageView.IsDecorativeProperty");
        StringAssert.Contains(code, "ImageSourceLoader = borrowed_images");
    }
    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double),
            ["opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity),
            ["effects"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.EffectsProperty", DrawingCssValueKind.Effects),
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String, true)
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel",
                DrawingXamlContentKind.Children, ["width"]),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.Content, [],
                "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty", ContentNullable: true),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, ["width", "content", "opacity", "effects"])
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> Attached =
        new Dictionary<string, DrawingXamlAttachedPropertySymbol>
        {
            ["Smoke.Tag"] = new(new DrawingCssPropertySymbol(
                "global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty",
                DrawingCssValueKind.Double), ["DrawingButton"])
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol> StaticMembers =
        new Dictionary<string, DrawingXamlStaticMemberSymbol>
        {
            ["Labels.Caption"] = new("global::Smoke.Labels", "Caption", DrawingCssValueKind.String),
            ["Metrics.Width"] = new("global::Smoke.Metrics", "Width", DrawingCssValueKind.Double)
        };

    [TestMethod]
    public void NamedBindingPathSharesTypedFrontendAndReportsInvalidForms()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton content="{Binding FallbackValue='Missing, item', Path=Caption}" />
              <DrawingButton content="{Binding ElementName=source, Path=content}" />
              <DrawingButton x:Name="source" content="Hello" />
            </DrawingPanel>
            """;
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, \"Missing, item\"");
        StringAssert.Contains(generated, "DrawingSourceReference.ElementName(\"source\")");
        StringAssert.Contains(generated, "SetDataContextBinding(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty");

        void Fails(string expression, string detail)
        {
            var invalid = xaml.Replace("{Binding FallbackValue='Missing, item', Path=Caption}", expression,
                StringComparison.Ordinal);
            var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
                invalid, "Generated", "Factory", Objects, Properties, bindingSources: sources));
            StringAssert.Contains(error.Message, detail);
            StringAssert.Contains(error.Message, "<DrawingButton>.content");
        }
        Fails("{Binding Caption, Path=Caption}", "cannot combine");
        Fails("{Binding Path=Caption, Path=Caption}", "Duplicate Binding Path");
        Fails("{Binding Path=}", "Invalid Binding Path");
        Fails("{Binding FallbackValue=Missing}", "Unknown or incompatible Binding path");
        Fails("{Binding Path=Profile..Caption}", "Invalid Binding Path");
        Fails("{Binding , Path=Caption}", "requires a Path");
    }

    [TestMethod]
    public void BindingModeAndStringFormatUseTypedOptionsAndRejectUnsupportedForms()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String),
            ["Size"] = new("global::Smoke.Model", "Size", DrawingCssValueKind.Double)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Mode=OneWay, Path=Caption, StringFormat='Item, {0}'}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "stringFormat: \"Item, {0}\"");
        var numeric = DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Size, StringFormat='Size: {0:F2}'}\" />",
            "Generated", "NumericFactory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(numeric, "stringFormat: \"Size: {0:F2}\"");
        // the WPF {} escape, unquoted and quoted, and in TemplateBinding (which reuses the Binding options).
        foreach (var expression in new[] { "{Binding Size, StringFormat={}{0:0.0} °C}", "{Binding Size, StringFormat='{}{0:0.0} °C'}" })
        {
            var escaped = DrawingXamlObjectCompiler.Compile($"<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{expression}\" />",
                "Generated", "EscapedFactory", Objects, Properties, bindingSources: sources);
            StringAssert.Contains(escaped, "stringFormat: \"{0:0.0} °C\"", expression);
        }
        Assert.AreEqual("{0:N1} %", DrawingXamlTemplateCompiler.ParseTemplateBindingExpression("{TemplateBinding Value, StringFormat={}{0:N1} %}").StringFormat);

        void Reject(string expression, string detail, string property = "content")
        {
            var invalid = $"<DrawingButton xmlns=\"urn:mxui:drawing\" {property}=\"{expression}\" />";
            var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
                invalid, "Generated", "Factory", Objects, Properties, bindingSources: sources));
            StringAssert.Contains(error.Message, detail);
            StringAssert.Contains(error.Message, $"<DrawingButton>.{property}");
        }
        Reject("{Binding Caption, Mode=Unknown}", "Unsupported Binding Mode");
        Reject("{Binding Caption, Mode=TwoWay, StringFormat='{0}'}", "does not support StringFormat");
        Reject("{Binding Caption, Mode=OneWay, Mode=OneWay}", "Duplicate Binding Mode option");
        Reject("{Binding Caption, StringFormat='{1}'}", "Invalid Binding StringFormat");
        Reject("{Binding Caption, StringFormat='{0'}", "Invalid Binding StringFormat");
        Reject("{Binding Caption, StringFormat=x, StringFormat=y}", "duplicate Binding option");
        Reject("{Binding Size, StringFormat='{0}'}", "String target property", "width");
    }

    [TestMethod]
    public void TwoWayAndOneTimeGenerateTypedAccessorsForDataContextAndTreeSources()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String),
            ["Profile.Caption"] = new("global::Smoke.Model", "Profile", DrawingCssValueKind.String,
                [new("global::Smoke.Model", "Profile"), new("global::Smoke.Profile", "Caption")])
        };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton content="{Binding Profile.Caption, Mode=TwoWay}" />
              <DrawingButton content="{Binding Caption, Mode=OneTime}" />
              <DrawingButton x:Name="source" content="Start" />
              <DrawingButton content="{Binding content, ElementName=source, Mode=TwoWay}" />
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "mode: global::MicroSugar.Mxui.Data.BindingMode.TwoWay");
        StringAssert.Contains(generated, "mode: global::MicroSugar.Mxui.Data.BindingMode.OneTime");
        StringAssert.Contains(generated, "((global::Smoke.Profile)source).Caption = (string)value!");
        StringAssert.Contains(generated, ".SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, value)");
    }

    [TestMethod]
    public void SourceOnlyAndReverseConverterRequireExplicitTypedWriteContracts()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["RoundTrip"] = new("global::Smoke.Converter", "Forward", DrawingCssValueKind.String,
                DrawingCssValueKind.String, DrawingCssValueKind.String, ConvertBackMethodName: "Backward")
        };
        const string sourceOnly = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, Mode=OneWayToSource}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(sourceOnly, "Generated", "Factory", Objects,
            Properties, bindingSources: sources);
        StringAssert.Contains(generated, "BindingMode.OneWayToSource");
        StringAssert.Contains(generated, "static source => null");
        StringAssert.Contains(generated, ".Caption = (string)value!");

        var roundTrip = DrawingXamlObjectCompiler.Compile(sourceOnly.Replace(
                "Mode=OneWayToSource", "Mode=TwoWay, Converter=RoundTrip, ConverterParameter=Pre",
                StringComparison.Ordinal), "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(roundTrip, "global::Smoke.Converter.Forward");
        StringAssert.Contains(roundTrip, "global::Smoke.Converter.Backward");
        var incompatible = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            sourceOnly.Replace("Mode=OneWayToSource", "Mode=TwoWay, Converter=ForwardOnly", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources,
            bindingConverters: new Dictionary<string, DrawingXamlBindingConverterSymbol>
            { ["ForwardOnly"] = new("global::Smoke.Converter", "Forward", DrawingCssValueKind.String, DrawingCssValueKind.String) }));
        StringAssert.Contains(incompatible.Message, "requires a registered convertBack method");
    }

    [TestMethod]
    public void ExplicitResourceSourceGeneratesTypedBindingAndRejectsConflictingSources()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton content="{Binding Caption, Source={StaticResource vm}}" />
              <DrawingButton content="{Binding Caption, Source={DynamicResource vm}, Mode=TwoWay}" />
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "SetResourceSourceBinding");
        StringAssert.Contains(generated, "DrawingBindingResourceSource(\"vm\", typeof(global::Smoke.Model), false)");
        StringAssert.Contains(generated, "DrawingBindingResourceSource(\"vm\", typeof(global::Smoke.Model), true)");
        StringAssert.Contains(generated, ".Caption = (string)value!");

        void Reject(string expression, string detail)
        {
            var invalid = $"<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{expression}\" />";
            var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
                invalid, "Generated", "Factory", Objects, Properties, bindingSources: sources));
            StringAssert.Contains(error.Message, detail);
            StringAssert.Contains(error.Message, "<DrawingButton>.content");
        }
        Reject("{Binding Caption, Source=vm}", "requires StaticResource or DynamicResource");
        Reject("{Binding Caption, Source={StaticResource vm}}}", "Unbalanced Binding option braces");
        Reject("{Binding Caption, Source={StaticResource vm}, ElementName=other}", "cannot combine");
        Reject("{Binding Caption, Source={DynamicResource vm}, Source={StaticResource vm}}", "duplicate");
    }

    [TestMethod]
    public void StaticMemberCompilesAcrossObjectScalarPathsAndRejectsUnregisteredSymbols()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><x:Double x:Key="size">{x:Static Metrics.Width}</x:Double></DrawingPanel.Resources>
              <DrawingButton content="{x:Static Labels.Caption}" width="{x:Static Metrics.Width}">
                <DrawingButton.StyleClasses><x:String>{x:Static Labels.Caption}</x:String></DrawingButton.StyleClasses>
              </DrawingButton>
              <DrawingButton content="{Binding Caption, FallbackValue={x:Static Labels.Caption}, TargetNullValue={x:Static Labels.Caption}}" />
            </DrawingPanel>
            """;
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingButton"] = Objects["DrawingButton"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                { ["StyleClasses"] = new("StyleClasses", DrawingCssValueKind.String) }
            }
        };
        var paths = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties,
            bindingSources: paths, staticMembers: StaticMembers);
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::Smoke.Labels.Caption)");
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, global::Smoke.Metrics.Width)");
        StringAssert.Contains(generated, "StyleClasses.Add(global::Smoke.Labels.Caption)");
        StringAssert.Contains(generated, "Resources.Add(\"size\", global::Smoke.Metrics.Width)");
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, global::Smoke.Labels.Caption, true, global::Smoke.Labels.Caption)");
        var unknown = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("Labels.Caption", "Labels.Unknown", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, bindingSources: paths, staticMembers: StaticMembers));
        StringAssert.Contains(unknown.Message, "x:Static");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("Metrics.Width", "Labels.Caption", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, bindingSources: paths, staticMembers: StaticMembers));
    }

    [TestMethod]
    public void GeneratesStaticTypedObjectFactoryAndLocalValues()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" width="200" x:Name="root">
              <DrawingButton Smoke.Tag="7" x:Name="first">
                <DrawingButton.content>Go &amp; Save</DrawingButton.content>
              </DrawingButton>
              <DrawingContentControl><DrawingButton width="31" /></DrawingContentControl>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, Attached);
        StringAssert.Contains(generated, "public static global::MicroSugar.Mxui.DrawControls.DrawingPanel Create()");
        StringAssert.Contains(generated, "node0.Children.Add(node1);");
        StringAssert.Contains(generated, "node2.Content = node3;");
        StringAssert.Contains(generated, "node1.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"Go & Save\");");
        StringAssert.Contains(generated, "node1.SetValue(global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty, 7d);");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedObjectNameScope(node0, (\"root\", node0), (\"first\", node1));");
        StringAssert.Contains(generated, "created.Add(node0);");
        StringAssert.Contains(generated, "created.Add(node3);");
        StringAssert.Contains(generated, "if (!created[i].IsDisposed)");
        StringAssert.Contains(generated, "if (errors.Count > 1) throw new global::System.AggregateException(errors);");
        Assert.IsTrue(generated.IndexOf("created.Add(node3);", StringComparison.Ordinal) <
            generated.IndexOf("node2.Content = node3;", StringComparison.Ordinal));
        Assert.IsFalse(generated.Contains("XmlReader", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ExplicitChildrenPropertyUsesTheBorrowedChildCollection()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing">
              <DrawingPanel.Children><DrawingButton content="One" /><DrawingButton content="Two" /></DrawingPanel.Children>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "node0.Children.Add(node1);");
        StringAssert.Contains(generated, "node0.Children.Add(node2);");
        Assert.IsTrue(generated.IndexOf("node0.Children.Add(node1);", StringComparison.Ordinal) <
            generated.IndexOf("node0.Children.Add(node2);", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingPanel.Children>", "</DrawingPanel.Children><DrawingButton />", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
    }

    [TestMethod]
    public void ElementNameBindingUsesForwardTypedSourceAndSharedOptions()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><x:Double x:Key="fallback">4</x:Double></DrawingPanel.Resources>
              <DrawingButton x:Name="target" width="{Binding content, ElementName=source, Converter=LengthPlus, ConverterParameter={DynamicResource offset}, FallbackValue={StaticResource fallback}, TargetNullValue={DynamicResource null}}" />
              <DrawingButton x:Name="source" content="Hello" />
            </DrawingPanel>
            """;
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["LengthPlus"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "LengthPlus",
                DrawingCssValueKind.String, DrawingCssValueKind.Double, DrawingCssValueKind.Double)
        };

        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingConverters: converters);
        StringAssert.Contains(generated, "SetSourceBinding(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty");
        StringAssert.Contains(generated, "DrawingSourceReference.ElementName(\"source\")");
        StringAssert.Contains(generated, "BindingConverters.LengthPlus(input, argument)");
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic(node1, \"fallback\", typeof(double)), true, new global::MicroSugar.Mxui.DrawControls.DrawingBindingDynamicResource(\"null\", typeof(double))");
        StringAssert.Contains(generated, "DrawingBindingDynamicResource(\"offset\", typeof(double))");

        var missing = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("ElementName=source", "ElementName=outside", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingConverters: converters));
        StringAssert.Contains(missing.Message, "ElementName");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("Converter=LengthPlus, ", "", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingConverters: converters));
    }

    [TestMethod]
    public void NullAndMarkupEscapeCompileForScalarAndSingleObjectSlots()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingScrollViewer"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScrollViewer",
                DrawingXamlContentKind.None, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Items"] = new("Items", true) })
        };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><DrawingButton x:Key="stored" content="{x:Null}" /></DrawingPanel.Resources>
              <DrawingButton content="{}{Binding Caption}" />
              <DrawingButton><DrawingButton.content>{x:Null}</DrawingButton.content></DrawingButton>
              <DrawingContentControl><DrawingContentControl.Content>{x:Null}</DrawingContentControl.Content></DrawingContentControl>
              <DrawingScrollViewer><DrawingScrollViewer.Items>{x:Null}</DrawingScrollViewer.Items></DrawingScrollViewer>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"{Binding Caption}\")");
        Assert.AreEqual(2, generated.Split("SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, null)", StringSplitOptions.None).Length - 1);
        StringAssert.Contains(generated, ".Content = null;");
        StringAssert.Contains(generated, ".Items = null;");
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        var options = DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, FallbackValue={x:Null}, TargetNullValue={}{x:Null}}\" />",
            "Generated", "Factory", objects, Properties, bindingSources: sources);
        StringAssert.Contains(options, "DrawingBindingValueOptions(true, null, true, \"{x:Null}\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("content=\"{}{Binding Caption}\"", "width=\"{}{Binding Caption}\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("content=\"{}{Binding Caption}\"", "width=\"{x:Null}\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        var nonNullableProperties = new Dictionary<string, DrawingCssPropertySymbol>(Properties)
        { ["content"] = Properties["content"] with { IsNullable = false } };
        var scalarError = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{x:Null}\" />",
            "Generated", "Factory", objects, nonNullableProperties));
        StringAssert.Contains(scalarError.Message, "nullable String");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, FallbackValue={x:Null}}\" />",
            "Generated", "Factory", objects, nonNullableProperties, bindingSources: sources));
        var nonNullableContent = new Dictionary<string, DrawingXamlObjectSymbol>(objects)
        { ["DrawingContentControl"] = objects["DrawingContentControl"] with { ContentNullable = false } };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingContentControl xmlns=\"urn:mxui:drawing\"><DrawingContentControl.Content>{x:Null}</DrawingContentControl.Content></DrawingContentControl>",
            "Generated", "Factory", nonNullableContent, Properties));
        var nonNullableObject = new Dictionary<string, DrawingXamlObjectSymbol>(objects)
        {
            ["DrawingScrollViewer"] = objects["DrawingScrollViewer"] with
            {
                ObjectProperties = new Dictionary<string, DrawingXamlObjectPropertySymbol>
                { ["Items"] = new("Items") }
            }
        };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            "<DrawingScrollViewer xmlns=\"urn:mxui:drawing\"><DrawingScrollViewer.Items>{x:Null}</DrawingScrollViewer.Items></DrawingScrollViewer>",
            "Generated", "Factory", nonNullableObject, Properties));
    }

    [TestMethod]
    public void BindingNullConverterParameterRequiresExplicitNullableSymbol()
    {
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, Converter=Append, ConverterParameter={x:Null}}\" />";
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        { ["Append"] = new("global::Smoke.Converters", "Append", DrawingCssValueKind.String,
            DrawingCssValueKind.String, DrawingCssValueKind.String, true) };
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(generated, "Append(input, argument)");
        StringAssert.Contains(generated, ", true, null)");
        converters["Append"] = converters["Append"] with { ParameterNullable = false };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory",
            Objects, Properties, bindingSources: sources, bindingConverters: converters));
        converters["Append"] = converters["Append"] with
        { ParameterKind = DrawingCssValueKind.Double, ParameterNullable = true };
        var nullableNumber = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory",
            Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(nullableNumber, "double? argument = (double?)parameter");
    }

    [TestMethod]
    public void SourceBindingCompilesRegisteredNestedPathAndRelativeSources()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" width="40">
              <DrawingButton x:Name="target" width="{Binding Content.Width, ElementName=source, FallbackValue=5}" />
              <DrawingContentControl x:Name="source"><DrawingButton width="12" /></DrawingContentControl>
              <DrawingButton width="{Binding width, RelativeSource=Ancestor, AncestorType=DrawingPanel}" />
              <DrawingButton content="Hello" width="{Binding content, RelativeSource=Self, Converter=TextLength}" />
            </DrawingPanel>
            """;
        var paths = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Content.Width"] = new("", "", DrawingCssValueKind.Double,
            [
                new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl", "Content"),
                new("global::MicroSugar.Mxui.DrawControls.DrawingButton", "Width")
            ])
        };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["TextLength"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "Length",
                DrawingCssValueKind.String, DrawingCssValueKind.Double)
        };
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: paths, bindingConverters: converters);
        StringAssert.Contains(generated, "DrawingSourceReference.ElementName(\"source\"), new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(true, 5d");
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.DrawControls.DrawingContentControl)");
        StringAssert.Contains(generated, "DrawingSourceReference.Ancestor(typeof(global::MicroSugar.Mxui.DrawControls.DrawingPanel), 1, global::MicroSugar.Mxui.DrawControls.DrawingAncestorTree.Logical)");
        StringAssert.Contains(generated, "DrawingSourceReference.Self");
        var secondAncestor = DrawingXamlObjectCompiler.Compile(
            xaml.Replace("AncestorType=DrawingPanel", "AncestorType=DrawingPanel, AncestorLevel=2", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, bindingConverters: converters);
        StringAssert.Contains(secondAncestor, "DrawingSourceReference.Ancestor(typeof(global::MicroSugar.Mxui.DrawControls.DrawingPanel), 2, global::MicroSugar.Mxui.DrawControls.DrawingAncestorTree.Logical)");

        var wrongRoot = new Dictionary<string, DrawingXamlBindingSourceSymbol>(paths)
        {
            ["Content.Width"] = paths["Content.Width"] with { Segments =
            [
                new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", "Content"),
                new("global::MicroSugar.Mxui.DrawControls.DrawingButton", "Width")
            ] }
        };
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: wrongRoot, bindingConverters: converters));
        StringAssert.Contains(error.Message, "source Binding path");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("AncestorType=DrawingPanel", "AncestorType=Missing", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, bindingConverters: converters));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("RelativeSource=Self", "RelativeSource=Self, AncestorLevel=2", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, bindingConverters: converters));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("AncestorType=DrawingPanel", "AncestorType=DrawingPanel, AncestorLevel=0", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, bindingConverters: converters));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("ElementName=source", "ElementName=source, RelativeSource=Self", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, bindingConverters: converters));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("RelativeSource=Self", "RelativeSource=TemplatedParent", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, bindingConverters: converters));
    }

    [TestMethod]
    public void RegisteredScalarCollectionCompilesTypedAddsAndRejectsWrongEntries()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingButton"] = Objects["DrawingButton"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                {
                    ["StyleClasses"] = new("StyleClasses", DrawingCssValueKind.String)
                }
            }
        };
        const string xaml = """
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton.StyleClasses><x:String>primary</x:String><x:String>wide</x:String></DrawingButton.StyleClasses>
            </DrawingButton>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node0.StyleClasses.Add(\"primary\");");
        StringAssert.Contains(generated, "node0.StyleClasses.Add(\"wide\");");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("<x:String>wide</x:String>", "<x:Double>2</x:Double>", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingButton.StyleClasses>", "</DrawingButton.StyleClasses><DrawingButton.StyleClasses />", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        objects["DrawingButton"] = objects["DrawingButton"] with
        {
            Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
            {
                ["Resources"] = new("StyleClasses", DrawingCssValueKind.String)
            }
        };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml, "Generated", "Factory", objects, Properties));
    }

    [TestMethod]
    public void ObjectCollectionItemsAreRegisteredForRootOwnership()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingContentControl"] = Objects["DrawingContentControl"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                {
                    ["Decorations"] = new("Children", null)
                }
            }
        };
        const string xaml = """
            <DrawingContentControl xmlns="urn:mxui:drawing">
              <DrawingContentControl.Decorations>
                <DrawingPanel><DrawingButton content="Nested" /></DrawingPanel>
              </DrawingContentControl.Decorations>
            </DrawingContentControl>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node0.Children.Add(node1);");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedElementOwnership(node0, node1);");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("<DrawingPanel><DrawingButton content=\"Nested\" /></DrawingPanel>",
                "<DrawingButton x:Key=\"wrong\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" />",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties));
    }

    [TestMethod]
    public void RootOwnedCollectionItemSurvivesMovesUntilRootDisposalWithoutTakingBorrowedItems()
    {
        using var root = new DrawingPanel();
        using var destination = new DrawingPanel();
        using var borrowed = new DrawingButton();
        var generated = new DrawingPanel();
        var descendant = new DrawingButton();
        generated.Children.Add(descendant);
        root.Children.Add(generated);
        DrawingTree.AttachGeneratedElementOwnership(root, generated);
        root.Children.Remove(generated);
        destination.Children.Add(generated);
        root.Children.Add(borrowed);
        root.Dispose();
        Assert.IsTrue(generated.IsDisposed);
        Assert.IsTrue(descendant.IsDisposed);
        Assert.AreEqual(0, destination.Children.Count);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsNull(borrowed.VisualParent);
    }

    [TestMethod]
    public void ObjectPropertyUsesTypedAssignmentAndRootOwnership()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingScrollViewer"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScrollViewer",
                DrawingXamlContentKind.None, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Items"] = new("Items") }),
            ["DrawingVirtualizingItemsControl"] = new(
                "global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl",
                DrawingXamlContentKind.None, [])
        };
        const string xaml = """
            <DrawingScrollViewer xmlns="urn:mxui:drawing">
              <DrawingScrollViewer.Items><DrawingVirtualizingItemsControl /></DrawingScrollViewer.Items>
            </DrawingScrollViewer>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node0.Items = node1;");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedElementOwnership(node0, node1);");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingScrollViewer.Items>",
                "<DrawingVirtualizingItemsControl /></DrawingScrollViewer.Items>", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingScrollViewer.Items>",
                "</DrawingScrollViewer.Items><DrawingScrollViewer.Items />", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingScrollViewer>",
                "<DrawingVirtualizingItemsControl /></DrawingScrollViewer>", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));

        using var root = new DrawingScrollViewer();
        var items = new DrawingVirtualizingItemsControl();
        root.Items = items;
        DrawingTree.AttachGeneratedElementOwnership(root, items);
        root.Dispose();
        Assert.IsTrue(items.IsDisposed);
        using var borrowed = new DrawingVirtualizingItemsControl();
        using var borrowedHost = new DrawingScrollViewer { Items = borrowed };
        borrowedHost.Dispose();
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void ObjectPropertyStaticResourceIsSingleUse()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingScrollViewer"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScrollViewer",
                DrawingXamlContentKind.None, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Items"] = new("Items") }),
            ["DrawingVirtualizingItemsControl"] = new(
                "global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl",
                DrawingXamlContentKind.None, [])
        };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><DrawingVirtualizingItemsControl x:Key="items" /></DrawingPanel.Resources>
              <DrawingScrollViewer><DrawingScrollViewer.Items>{StaticResource items}</DrawingScrollViewer.Items></DrawingScrollViewer>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node2.Items = node1;");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedResourceOwnership(node0, (node0, \"items\", node1));");
        var repeated = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingPanel>",
                "<DrawingScrollViewer><DrawingScrollViewer.Items>{StaticResource items}</DrawingScrollViewer.Items></DrawingScrollViewer></DrawingPanel>",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties));
        StringAssert.Contains(repeated.Message, "<DrawingScrollViewer.Items>");
        StringAssert.Contains(repeated.Message, "attached only once");
    }

    [TestMethod]
    public void BorrowedObjectParametersStayOutsideGeneratedOwnership()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingScrollViewer"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScrollViewer",
                DrawingXamlContentKind.None, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Items"] = new("Items") }),
            ["DrawingVirtualizingItemsControl"] = new(
                "global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl",
                DrawingXamlContentKind.None, []),
            ["DrawingContentControl"] = Objects["DrawingContentControl"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                {
                    ["Decorations"] = new("Children", null)
                }
            }
        };
        var borrowed = new Dictionary<string, DrawingXamlBorrowedObjectSymbol>
        {
            ["externalItems"] = new("global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl"),
            ["decoration"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton")
        };
        const string propertyXaml = """
            <DrawingScrollViewer xmlns="urn:mxui:drawing">
              <DrawingScrollViewer.Items>{BorrowedObject externalItems}</DrawingScrollViewer.Items>
            </DrawingScrollViewer>
            """;
        var property = DrawingXamlObjectCompiler.Compile(propertyXaml, "Generated", "Factory",
            objects, Properties, borrowedObjects: borrowed);
        StringAssert.Contains(property, "Create(global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl borrowed_externalItems)");
        StringAssert.Contains(property, "node0.Items = borrowed_externalItems;");
        Assert.IsFalse(property.Contains("AttachGeneratedElementOwnership", StringComparison.Ordinal));
        Assert.IsFalse(property.Contains("borrowed_decoration", StringComparison.Ordinal));

        const string collectionXaml = """
            <DrawingContentControl xmlns="urn:mxui:drawing">
              <DrawingContentControl.Decorations>
                <DrawingContentControl>
                  <DrawingContentControl.Decorations>{BorrowedObject decoration}</DrawingContentControl.Decorations>
                </DrawingContentControl>
              </DrawingContentControl.Decorations>
            </DrawingContentControl>
            """;
        var collection = DrawingXamlObjectCompiler.Compile(collectionXaml, "Generated", "Factory",
            objects, Properties, borrowedObjects: borrowed);
        StringAssert.Contains(collection, "Create(global::MicroSugar.Mxui.DrawControls.DrawingButton borrowed_decoration)");
        StringAssert.Contains(collection, "node1.Children.Add(borrowed_decoration);");
        Assert.IsTrue(collection.IndexOf("DrawingTree.AttachGeneratedElementOwnership", StringComparison.Ordinal) <
            collection.IndexOf("node1.Children.Add(borrowed_decoration);", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            propertyXaml.Replace("externalItems", "missing", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        var invalidKey = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            propertyXaml.Replace("externalItems", "not a key", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        StringAssert.Contains(invalidKey.Message, "line 2, column");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            propertyXaml.Replace("</DrawingScrollViewer>",
                "<DrawingScrollViewer.Items>{BorrowedObject externalItems}</DrawingScrollViewer.Items></DrawingScrollViewer>",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
    }

    [TestMethod]
    public void ObjectCollectionStaticResourceUsesExistingSingleOwner()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingContentControl"] = Objects["DrawingContentControl"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                {
                    ["Decorations"] = new("Children", null)
                }
            }
        };
        const string xaml = """
            <DrawingContentControl xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingContentControl.Resources><DrawingButton x:Key="action" content="Resource" /></DrawingContentControl.Resources>
              <DrawingContentControl.Decorations>{StaticResource action}</DrawingContentControl.Decorations>
            </DrawingContentControl>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node0.Children.Add(node1);");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedResourceOwnership(node0, (node0, \"action\", node1));");
        Assert.IsFalse(generated.Contains("AttachGeneratedElementOwnership", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("</DrawingContentControl>",
                "<DrawingContentControl.Content>{StaticResource action}</DrawingContentControl.Content></DrawingContentControl>",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("StaticResource action", "StaticResource missing", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
    }

    [TestMethod]
    public void ObjectCollectionMixedItemsKeepDeclarationOrderAndOwnership()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingContentControl"] = Objects["DrawingContentControl"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                {
                    ["Decorations"] = new("Children", null)
                }
            }
        };
        var borrowed = new Dictionary<string, DrawingXamlBorrowedObjectSymbol>
        {
            ["external"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton")
        };
        const string xaml = """
            <DrawingContentControl xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingContentControl.Resources><DrawingButton x:Key="shared" content="Resource" /></DrawingContentControl.Resources>
              <DrawingContentControl.Decorations>
                <DrawingButton content="First" />
                {StaticResource shared} {BorrowedObject external}
                <DrawingButton content="Last" />
              </DrawingContentControl.Decorations>
            </DrawingContentControl>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", objects, Properties,
            borrowedObjects: borrowed);
        StringAssert.Contains(generated, "Create(global::MicroSugar.Mxui.DrawControls.DrawingButton borrowed_external)");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedResourceOwnership(node0, (node0, \"shared\", node1));");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedElementOwnership(node0, node2, node3);");
        var first = generated.IndexOf("node0.Children.Add(node2);", StringComparison.Ordinal);
        var resource = generated.IndexOf("node0.Children.Add(node1);", StringComparison.Ordinal);
        var external = generated.IndexOf("node0.Children.Add(borrowed_external);", StringComparison.Ordinal);
        var last = generated.IndexOf("node0.Children.Add(node3);", StringComparison.Ordinal);
        Assert.IsTrue(first < resource && resource < external && external < last);
        Assert.IsTrue(generated.IndexOf("AttachGeneratedElementOwnership", StringComparison.Ordinal) < first);
        var missingResource = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("{StaticResource shared}", "{StaticResource missing}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        StringAssert.Contains(missingResource.Message, "line 3, column");
        StringAssert.Contains(missingResource.Message, "<DrawingContentControl.Decorations>");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("{BorrowedObject external}", "{BorrowedObject missing}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("{BorrowedObject external}", "{BorrowedObject external} {BorrowedObject external}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("{StaticResource shared}", "{StaticResource shared} {StaticResource shared}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        var invalidText = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("{StaticResource shared} {BorrowedObject external}", "unparsed", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        StringAssert.Contains(invalidText.Message, "<DrawingContentControl.Decorations>");
        const string nestedInvalid = """
            <DrawingContentControl xmlns="urn:mxui:drawing">
              <DrawingContentControl.Decorations>
                <DrawingContentControl>
                  <DrawingContentControl.Decorations>{StaticResource missing}</DrawingContentControl.Decorations>
                </DrawingContentControl>
              </DrawingContentControl.Decorations>
            </DrawingContentControl>
            """;
        var nestedError = Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlObjectCompiler.Compile(nestedInvalid, "Generated", "Factory", objects, Properties));
        StringAssert.Contains(nestedError.Message, "line 4, column");
        StringAssert.Contains(nestedError.Message, "<DrawingContentControl.Decorations>");
    }

    [TestMethod]
    public void KeyedPrimitiveResourcesGenerateDeferredStaticLookups()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources>
                <x:Double x:Key="size">31</x:Double>
                <x:String x:Key="label">Save</x:String>
              </DrawingPanel.Resources>
              <DrawingButton width="{StaticResource size}" content="{StaticResource label}" />
              <DrawingContentControl>
                <DrawingContentControl.Resources><x:Double x:Key="size">47</x:Double></DrawingContentControl.Resources>
                <DrawingButton width="{StaticResource size}" />
              </DrawingContentControl>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "node0.Resources.Add(\"size\", 31d);");
        StringAssert.Contains(generated, "node0.Resources.Add(\"label\", \"Save\");");
        StringAssert.Contains(generated, "node2.Resources.Add(\"size\", 47d);");
        StringAssert.Contains(generated, "node1.SetStaticResource(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, \"size\");");
        StringAssert.Contains(generated, "node3.SetStaticResource(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, \"size\");");
        Assert.IsTrue(generated.IndexOf("node2.Content = node3;", StringComparison.Ordinal) <
            generated.IndexOf("node3.SetStaticResource", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ObjectResourceAndExplicitContentGenerateSingleUseOwnership()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><DrawingButton x:Key="action" content="Resource" /></DrawingPanel.Resources>
              <DrawingContentControl>
                <DrawingContentControl.Content>{StaticResource action}</DrawingContentControl.Content>
              </DrawingContentControl>
              <DrawingContentControl>
                <DrawingContentControl.Content><DrawingButton content="Inline" /></DrawingContentControl.Content>
              </DrawingContentControl>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "node0.Resources.Add(\"action\", node1);");
        StringAssert.Contains(generated, "node2.SetStaticResource(global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, \"action\");");
        StringAssert.Contains(generated, "node3.Content = node4;");
        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedResourceOwnership(node0, (node0, \"action\", node1));");
        Assert.IsTrue(generated.IndexOf("node0.Children.Add(node2);", StringComparison.Ordinal) <
            generated.IndexOf("node2.SetStaticResource", StringComparison.Ordinal));
    }

    [TestMethod]
    public void OpacityAcceptsDoubleResourcesButRejectsOutOfRangeLiterals()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><x:Double x:Key="fade">0.5</x:Double></DrawingPanel.Resources>
              <DrawingButton opacity="{StaticResource fade}" />
              <DrawingButton opacity="{DynamicResource fade}" />
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "SetStaticResource(global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty, \"fade\")");
        StringAssert.Contains(generated, "SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty, \"fade\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("{StaticResource fade}", "1.5", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
    }

    [TestMethod]
    public void ObjectEffectsLiteralCompilesWithoutRuntimeParser()
    {
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" effects=\"opacity(0.5) clip(0, 0, 20, 20)\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "DrawingElement.EffectsProperty, new global::MicroSugar.Mxui.Rendering.DrawingEffectChain(");
    }

    [TestMethod]
    public void DynamicResourcesGenerateDeferredBindingsAndAllowRuntimeAncestorKeys()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><x:Double x:Key="size">31</x:Double></DrawingPanel.Resources>
              <DrawingButton width="{DynamicResource size}" content="{DynamicResource caption}" Smoke.Tag="{DynamicResource tag}" />
              <DrawingButton><DrawingButton.content>{DynamicResource caption}</DrawingButton.content></DrawingButton>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, Attached);
        StringAssert.Contains(generated, "node1.SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, \"size\");");
        StringAssert.Contains(generated, "node1.SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"caption\");");
        StringAssert.Contains(generated, "node1.SetDynamicResource(global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty, \"tag\");");
        StringAssert.Contains(generated, "node2.SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"caption\");");
        Assert.IsTrue(generated.IndexOf("node0.Children.Add(node2);", StringComparison.Ordinal) <
            generated.IndexOf("node1.SetDynamicResource", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BindingDiagnosticsIncludeAttributeAndPropertyElementLocation()
    {
        const string attributeXaml = """
            <DrawingPanel xmlns="urn:mxui:drawing">
              <DrawingButton content="{Binding Unknown}" />
            </DrawingPanel>
            """;
        var attributeError = Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlObjectCompiler.Compile(attributeXaml, "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(attributeError.Message, "line 2, column");
        StringAssert.Contains(attributeError.Message, "<DrawingButton>.content ({Binding Unknown})");
        StringAssert.Contains(attributeError.Message, "Unknown or incompatible Binding path");

        const string elementXaml = """
            <DrawingButton xmlns="urn:mxui:drawing">
              <DrawingButton.content>{Binding Unknown}</DrawingButton.content>
            </DrawingButton>
            """;
        var elementError = Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlObjectCompiler.Compile(elementXaml, "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(elementError.Message, "line 2, column");
        StringAssert.Contains(elementError.Message, "<DrawingButton>.DrawingButton.content ({Binding Unknown})");
    }

    [TestMethod]
    public void BindingDiagnosticsIdentifyConverterParameterAndResourceFailures()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["LengthPlus"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "LengthPlus",
                DrawingCssValueKind.String, DrawingCssValueKind.Double, DrawingCssValueKind.Double)
        };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing">
              <DrawingButton width="{Binding Caption, Converter=LengthPlus, ConverterParameter=2}" />
            </DrawingPanel>
            """;
        void Fails(string changed, string expected)
        {
            var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
                changed, "Generated", "Factory", Objects, Properties,
                bindingSources: sources, bindingConverters: converters));
            StringAssert.Contains(error.Message, "line 2, column");
            StringAssert.Contains(error.Message, "<DrawingButton>.width");
            StringAssert.Contains(error.Message, expected);
        }
        Fails(xaml.Replace("LengthPlus", "Missing", StringComparison.Ordinal), "Binding converter: 'Missing'");
        Fails(xaml.Replace("ConverterParameter=2", "ConverterParameter=bad", StringComparison.Ordinal), "Invalid Double CSS literal");
        var external = DrawingXamlObjectCompiler.Compile(xaml.Replace("ConverterParameter=2", "ConverterParameter={StaticResource absent}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(external, "DrawingBindingResource.ResolveStatic");
    }

    [TestMethod]
    public void SingleSegmentBindingGeneratesTypedAccessor()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "node0.SetDataContextBinding(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(false, null, false, null), new global::MicroSugar.Mxui.DrawControls.DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.ContractTests.BindingModel), static source => { string? result = ((global::MicroSugar.Mxui.ContractTests.BindingModel)source).Caption; return result; }, \"Caption\"));");
        Assert.IsFalse(generated.Contains("System.Reflection", StringComparison.Ordinal));
        sources["Caption"] = sources["Caption"] with { ValueKind = DrawingCssValueKind.Double };
        // A number for a string target converts implicitly (standard XAML text conversion).
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, bindingSources: sources), "BindingText.Format(value)");
        sources["Caption"] = sources["Caption"] with { ValueKind = DrawingCssValueKind.String };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("Binding Caption", "Binding Caption.Value", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
    }

    [TestMethod]
    public void MultiSegmentBindingGeneratesTypedIntermediateAndRejectsIncompleteSymbols()
    {
        var segments = new[]
        {
            new DrawingXamlBindingPathSegmentSymbol("global::MicroSugar.Mxui.ContractTests.BindingModel", "Profile"),
            new DrawingXamlBindingPathSegmentSymbol("global::MicroSugar.Mxui.ContractTests.BindingProfile", "Caption")
        };
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Profile.Caption"] = new(segments[0].TypeName, "Caption", DrawingCssValueKind.String, segments)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Profile.Caption}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.ContractTests.BindingModel), static source => { var next = ((global::MicroSugar.Mxui.ContractTests.BindingModel)source).Profile; return next; }, \"Profile\")");
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.ContractTests.BindingProfile), static source => { string? result = ((global::MicroSugar.Mxui.ContractTests.BindingProfile)source).Caption; return result; }, \"Caption\")");
        sources["Profile.Caption"] = sources["Profile.Caption"] with { Segments = segments.Take(1).ToArray() };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(xaml,
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
    }

    [TestMethod]
    public void BindingFallbackAndTargetNullCompileAsTypedOptions()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, FallbackValue=Missing, TargetNullValue=Empty}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(true, \"Missing\", true, \"Empty\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("TargetNullValue=Empty", "FallbackValue=Again", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("TargetNullValue=Empty", "Unknown=Empty", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        sources["Size"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Size", DrawingCssValueKind.Double);
        const string numeric = "<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{Binding Size, FallbackValue=12, TargetNullValue=8}\" />";
        var numericGenerated = DrawingXamlObjectCompiler.Compile(numeric, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(numericGenerated, "DrawingBindingValueOptions(true, 12d, true, 8d)");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            numeric.Replace("FallbackValue=12", "FallbackValue=invalid", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
    }

    [TestMethod]
    public void BindingQuotedOptionValuesPreserveCommasAndRejectMalformedQuotes()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, FallbackValue='Missing, item=1', TargetNullValue='Empty, item'}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, \"Missing, item=1\", true, \"Empty, item\")");
        var escaped = DrawingXamlObjectCompiler.Compile(
            xaml.Replace("'Missing, item=1'", "'It\\'s, missing'", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(escaped, "DrawingBindingValueOptions(true, \"It's, missing\", true, \"Empty, item\")");
        var doubleQuoted = DrawingXamlObjectCompiler.Compile(
            xaml.Replace("'Missing, item=1'", "&quot;Missing, item=1&quot;", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(doubleQuoted, "DrawingBindingValueOptions(true, \"Missing, item=1\", true, \"Empty, item\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("'Missing, item=1'", "'Missing, item=1", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("'Missing, item=1'", "Missing'", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("'Missing, item=1'", "'Missing\\q'", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
    }

    [TestMethod]
    public void BindingConverterRequiresRegisteredCompatibleTypes()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["TextLength"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "Length",
                DrawingCssValueKind.String, DrawingCssValueKind.Double)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{Binding Caption, Converter=TextLength, FallbackValue=5, TargetNullValue=0}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(generated, "DrawingBindingValueConverter(static value => { string? input = (string?)value!; double? result = global::MicroSugar.Mxui.ContractTests.BindingConverters.Length(input); return result; })");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("Converter=TextLength", "Converter=Missing", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters));
        converters["TextLength"] = converters["TextLength"] with { TargetKind = DrawingCssValueKind.Boolean };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(xaml,
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters));
    }

    [TestMethod]
    public void BindingConverterParameterRequiresDeclaredKindAndTypedLiteral()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["LengthPlus"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "LengthPlus",
                DrawingCssValueKind.String, DrawingCssValueKind.Double, DrawingCssValueKind.Double)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{Binding Caption, Converter=LengthPlus, ConverterParameter=2}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(generated, "double argument = (double)parameter!;");
        StringAssert.Contains(generated, "BindingConverters.LengthPlus(input, argument)");
        StringAssert.Contains(generated, "true, 2d)");
        converters["LengthPlus"] = converters["LengthPlus"] with { ParameterKind = DrawingCssValueKind.String };
        var quoted = DrawingXamlObjectCompiler.Compile(
            xaml.Replace("ConverterParameter=2", "ConverterParameter='a,b'", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(quoted, "string argument = (string)parameter!;");
        StringAssert.Contains(quoted, "true, \"a,b\")");
        converters["LengthPlus"] = converters["LengthPlus"] with { ParameterKind = DrawingCssValueKind.Double };
        const string resourceXaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><x:Double x:Key="offset">2</x:Double></DrawingPanel.Resources>
              <DrawingButton width="{Binding Caption, Converter=LengthPlus, ConverterParameter={StaticResource offset}}" />
            </DrawingPanel>
            """;
        var staticResource = DrawingXamlObjectCompiler.Compile(resourceXaml, "Generated", "Factory",
            Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(staticResource, "true, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic(node1, \"offset\", typeof(double))");
        var dynamicResource = DrawingXamlObjectCompiler.Compile(
            resourceXaml.Replace("StaticResource offset", "DynamicResource offset", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(dynamicResource, "true, new global::MicroSugar.Mxui.DrawControls.DrawingBindingDynamicResource(\"offset\", typeof(double))");
        void Fails(string expression) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlObjectCompiler.Compile(expression, "Generated", "Factory", Objects, Properties,
                bindingSources: sources, bindingConverters: converters));
        Fails(xaml.Replace(", ConverterParameter=2", "", StringComparison.Ordinal));
        Fails(xaml.Replace("ConverterParameter=2", "ConverterParameter=bad", StringComparison.Ordinal));
        Fails(xaml.Replace("ConverterParameter=2", "ConverterParameter=2, ConverterParameter=3", StringComparison.Ordinal));
        Fails(xaml.Replace("Converter=LengthPlus", "Converter=LengthPlus, ConverterParameter=2", StringComparison.Ordinal));
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile(resourceXaml.Replace("StaticResource offset", "StaticResource absent", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters), "DrawingBindingResource.ResolveStatic");
        Fails(resourceXaml.Replace("<x:Double x:Key=\"offset\">2</x:Double>", "<x:String x:Key=\"offset\">bad</x:String>", StringComparison.Ordinal));
        converters["LengthPlus"] = converters["LengthPlus"] with { ParameterKind = null };
        Fails(xaml);
    }

    [TestMethod]
    public void BindingStaticResourceOptionsRequireRegisteredMatchingScalars()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources><x:String x:Key="missing">Missing</x:String><x:String x:Key="empty">Empty</x:String></DrawingPanel.Resources>
              <DrawingButton content="{Binding Caption, FallbackValue={StaticResource missing}, TargetNullValue={StaticResource empty}}" />
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingResource.ResolveStatic(node1, \"missing\", typeof(string))");
        StringAssert.Contains(generated, "DrawingBindingResource.ResolveStatic(node1, \"empty\", typeof(string))");
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile(
            xaml.Replace("StaticResource missing", "StaticResource absent", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources), "\"absent\", typeof(string)");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("<x:String x:Key=\"missing\">Missing</x:String>", "<x:Double x:Key=\"missing\">5</x:Double>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
    }

    [TestMethod]
    public void BindingDynamicResourceOptionsCompileWithTypedKeys()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = "<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Caption, FallbackValue={DynamicResource missing}, TargetNullValue={DynamicResource empty}}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingDynamicResource(\"missing\", typeof(string))");
        StringAssert.Contains(generated, "DrawingBindingDynamicResource(\"empty\", typeof(string))");
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile(
            xaml.Replace("DynamicResource missing", "DynamicResource bad key", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources), "DrawingBindingDynamicResource(\"bad key\", typeof(string))");
    }

    // XAML keywords (NaN, Auto, Infinity) follow the property's [XamlKeywords] declaration; an undeclared property rejects them.
    [TestMethod]
    [DataRow("NaN")] [DataRow("Auto")] [DataRow("Infinity")]
    public void XamlKeywordsFollowThePropertyDeclaration(string literal)
    {
        var xaml = $"<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{literal}\" />";
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, Attached));
        StringAssert.Contains(error.Message, "has no meaning");
        var declared = Properties.ToDictionary(pair => pair.Key, pair => pair.Key == "width" ? pair.Value with { Keywords = "Zero,Zero" } : pair.Value);
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, declared, Attached), "WidthProperty, 0d)");
    }

    [TestMethod]
    public void RejectsUnknownAndUnsupportedObjectSyntax()
    {
        void Fails(string xaml) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlObjectCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, Attached));

        Fails("<DrawingPanel><DrawingButton /></DrawingPanel>");
        Fails("<Unknown xmlns=\"urn:mxui:drawing\" />");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\"><DrawingButton /></DrawingButton>");
        Fails("<DrawingContentControl xmlns=\"urn:mxui:drawing\"><DrawingButton/><DrawingButton/></DrawingContentControl>");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"abc\" />");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" missing=\"1\" />");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\">text</DrawingPanel>");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"A\"><DrawingButton.content>B</DrawingButton.content></DrawingButton>");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" Smoke.Tag=\"1\" />");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" Unknown.Tag=\"1\" />");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\"><Smoke.Tag><DrawingButton /></Smoke.Tag></DrawingButton>");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\"><Other.content>Hi</Other.content></DrawingButton>");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingButton x:Name=\"same\"/><DrawingButton x:Name=\"same\"/></DrawingPanel>");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:Name=\"bad-name\" />");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:Key=\"bad\" />");
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile("<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{StaticResource missing}\" />",
            "Generated", "Factory", Objects, Properties, Attached), "SetStaticResource");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{DynamicResource }\" />");
        StringAssert.Contains(DrawingXamlObjectCompiler.Compile("<DrawingButton xmlns=\"urn:mxui:drawing\" width=\"{DynamicResource two keys}\" />",
            "Generated", "Factory", Objects, Properties, Attached), "\"two keys\"");
        Fails("<DrawingButton xmlns=\"urn:mxui:drawing\" content=\"{Binding Text}\" />");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingPanel.Resources><x:String x:Key=\"size\">wrong</x:String></DrawingPanel.Resources><DrawingButton width=\"{StaticResource size}\"/></DrawingPanel>");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingPanel.Resources><x:String x:Key=\"size\">wrong</x:String></DrawingPanel.Resources><DrawingButton width=\"{DynamicResource size}\"/></DrawingPanel>");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingPanel.Resources><x:Double x:Key=\"size\">1</x:Double><x:Double x:Key=\"size\">2</x:Double></DrawingPanel.Resources></DrawingPanel>");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingPanel.Resources><DrawingPanel x:Key=\"bad\"/></DrawingPanel.Resources></DrawingPanel>");
        Fails("<DrawingPanel xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><DrawingPanel.Resources><DrawingButton x:Key=\"action\"/></DrawingPanel.Resources><DrawingContentControl><DrawingContentControl.Content>{StaticResource action}</DrawingContentControl.Content></DrawingContentControl><DrawingContentControl><DrawingContentControl.Content>{StaticResource action}</DrawingContentControl.Content></DrawingContentControl></DrawingPanel>");
        Fails("<DrawingContentControl xmlns=\"urn:mxui:drawing\"><DrawingContentControl.Content><DrawingButton/><DrawingButton/></DrawingContentControl.Content></DrawingContentControl>");
        Fails("<DrawingContentControl xmlns=\"urn:mxui:drawing\"><DrawingContentControl.Content><DrawingButton/></DrawingContentControl.Content><DrawingButton/></DrawingContentControl>");
        Fails("<!DOCTYPE DrawingButton [<!ENTITY x SYSTEM 'file:///secret'>]><DrawingButton xmlns=\"urn:mxui:drawing\" />");
    }
}
