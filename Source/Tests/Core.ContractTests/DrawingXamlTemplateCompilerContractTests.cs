using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlTemplateCompilerContractTests
{
    [TestMethod]
    public void NamedInlineObjectSlotsJoinTheTemplateScopeAndRejectDuplicateNamesStatically()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingPanel"] = Objects["DrawingPanel"] with { ObjectProperties = new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Slot"] = new("Slot", false) } }
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel x:Name="root">
                <d:DrawingPanel.Slot>
                  <d:DrawingContentControl x:Name="popup"><d:DrawingButton x:Name="command" width="40" /></d:DrawingContentControl>
                </d:DrawingPanel.Slot>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "NamedParts", objects, Properties);
        StringAssert.Contains(generated, "context.RegisterName(\"popup\", owned0)");
        StringAssert.Contains(generated, "context.RegisterName(\"command\", owned1)");
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(xaml.Replace("x:Name=\"command\"", "x:Name=\"root\""), "Generated", "NamedParts", objects, Properties));
        StringAssert.Contains(error.Message, "Duplicate template x:Name");
    }

    [TestMethod]
    public void BrushResourcesAndInlineGradientWorkInTemplateWithoutCss()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl", DrawingXamlContentKind.Content, []),
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, ["Background", "Foreground"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush),
            ["Foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ForegroundProperty", DrawingCssValueKind.Brush)
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:Brush x:Key="text">White</d:Brush>
                  <d:RadialGradientBrush x:Key="accent">
                    <d:GradientStop Offset="0" Color="Gold" />
                    <d:GradientStop Offset="1" Color="Red" />
                  </d:RadialGradientBrush>
                </d:DrawingPanel.Resources>
                <d:DrawingButton Foreground="{StaticResource text}" Background="{StaticResource accent}" />
                <d:DrawingButton Foreground="Black">
                  <d:DrawingButton.Background>
                    <d:SolidColorBrush Color="#1677ff" />
                  </d:DrawingButton.Background>
                </d:DrawingButton>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "NoCssTemplate", objects, properties);
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Media.RadialGradientBrush(");
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Media.SolidColorBrush(");
        StringAssert.Contains(generated, "context.SetResource(");
        StringAssert.Contains(generated, "Colors.Black");
    }

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double),
            ["effects"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.EffectsProperty", DrawingCssValueKind.Effects),
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", DrawingCssValueKind.String, true)
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None,
                ["width", "content", "effects"]),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.Content, ["width"],
                "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty", ContentNullable: true),
            ["DrawingContentPresenter"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentPresenter",
                DrawingXamlContentKind.None, [])
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> Attached =
        new Dictionary<string, DrawingXamlAttachedPropertySymbol>
        {
            ["Smoke.Tag"] = new(new DrawingCssPropertySymbol(
                "global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty",
                DrawingCssValueKind.Double), ["DrawingButton"])
        };

    [TestMethod]
    public void TemplateEffectsLiteralCompilesIntoStaticBlueprint()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingButton effects="opacity(0.5) clip(0, 0, 20, 20)" />
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "DrawingElement.EffectsProperty, new global::MicroSugar.Mxui.Rendering.DrawingEffectChain(");
    }

    [TestMethod]
    public void SourceWritingModesCompileForTemplateVisualAndBlueprint()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="clone" x:Shared="False" content="{Binding Caption, Mode=OneWayToSource}" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton content="{Binding Caption, Mode=TwoWay, Converter=RoundTrip, ConverterParameter=Pre}" />
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["RoundTrip"] = new("global::Smoke.Converter", "Forward", DrawingCssValueKind.String,
                DrawingCssValueKind.String, DrawingCssValueKind.String, ConvertBackMethodName: "Backward")
        };
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(generated, "BindingMode.OneWayToSource");
        StringAssert.Contains(generated, "BindingMode.TwoWay");
        StringAssert.Contains(generated, "global::Smoke.Converter.Backward");
    }

    [TestMethod]
    public void ExplicitResourceSourceCompilesForTemplateVisualAndBlueprint()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="clone" x:Shared="False"
                                   content="{Binding Caption, Source={DynamicResource vm}, Mode=OneTime, FallbackValue=Wait}" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton content="{Binding Caption, Source={StaticResource vm}, Mode=TwoWay}" />
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "context.BindResourceSource");
        StringAssert.Contains(generated, "SetResourceSourceBinding");
        StringAssert.Contains(generated, "DrawingBindingResourceSource(\"vm\", typeof(global::Smoke.Model), false)");
        StringAssert.Contains(generated, "DrawingBindingResourceSource(\"vm\", typeof(global::Smoke.Model), true)");
    }

    [TestMethod]
    public void NamedBindingPathCompilesForTemplateVisualAndBlueprint()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="clone" x:Shared="False"
                                   content="{Binding FallbackValue=Missing, Path=Caption}" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton content="{Binding Path=Caption, TargetNullValue=Empty}" />
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "context.BindDataContext(node1, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty");
        StringAssert.Contains(generated, "SetDataContextBinding(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty");
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, \"Missing\"");
        StringAssert.Contains(generated, "DrawingBindingValueOptions(false, null, true, \"Empty\")");
        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("Path=Caption", "Path=Caption, Path=Caption", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        StringAssert.Contains(invalid.Message, "Duplicate Binding Path");
    }

    [TestMethod]
    public void BindingModeAndStringFormatCompileForTemplateVisualAndBlueprint()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="clone" x:Shared="False"
                                   content="{Binding Path=Caption, Mode=OneWay, StringFormat='Clone, {0}'}" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton content="{Binding StringFormat='Visual: {0}', Path=Caption, Mode=OneWay}" />
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "stringFormat: \"Clone, {0}\"");
        StringAssert.Contains(generated, "stringFormat: \"Visual: {0}\"");
        var oneTime = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("Mode=OneWay", "Mode=OneTime", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(oneTime, "BindingMode.OneTime");
        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("Mode=OneWay", "Mode=TwoWay", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        StringAssert.Contains(invalid.Message, "does not support StringFormat");
        StringAssert.Contains(invalid.Message, "<DrawingButton>.content");
    }

    [TestMethod]
    public void StaticMemberCompilesForTemplateVisualResourcesAndBlueprints()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <x:Double x:Key="size">{x:Static Metrics.Width}</x:Double>
                  <d:DrawingButton x:Key="clone" x:Shared="False" content="{x:Static Labels.Caption}" width="{StaticResource size}" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton content="{x:Static Labels.Caption}" width="{x:Static Metrics.Width}" />
                <d:DrawingButton content="{Binding Caption, FallbackValue={x:Static Labels.Caption}}" />
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var members = new Dictionary<string, DrawingXamlStaticMemberSymbol>
        {
            ["Labels.Caption"] = new("global::Smoke.Labels", "Caption", DrawingCssValueKind.String),
            ["Metrics.Width"] = new("global::Smoke.Metrics", "Width", DrawingCssValueKind.Double)
        };
        var paths = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Caption"] = new("global::Smoke.Model", "Caption", DrawingCssValueKind.String) };
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: paths, staticMembers: members);
        StringAssert.Contains(generated, "var scalarResource0_1 = global::Smoke.Metrics.Width;");
        StringAssert.Contains(generated, "context.AddResource(node0, \"size\", scalarResource0_1)");
        StringAssert.Contains(generated, "context.Set(node1, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::Smoke.Labels.Caption)");
        StringAssert.Contains(generated, "context.Set(node1, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, global::Smoke.Metrics.Width)");
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::Smoke.Labels.Caption)");
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"size\", global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty.PropertyType))");
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, global::Smoke.Labels.Caption");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("Labels.Caption", "Labels.Unknown", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: paths, staticMembers: members));
    }

    [TestMethod]
    public void TemplateVisualElementNameBindingUsesTemplatePriorityAndTypedOptions()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><x:Double x:Key="fallback">4</x:Double></d:DrawingPanel.Resources>
                <d:DrawingButton x:Name="target" width="{Binding content, ElementName=source, Converter=LengthPlus, ConverterParameter={DynamicResource offset}, FallbackValue={StaticResource fallback}, TargetNullValue={DynamicResource null}}" />
                <d:DrawingButton x:Name="source" content="Hello" />
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["LengthPlus"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "LengthPlus",
                DrawingCssValueKind.String, DrawingCssValueKind.Double, DrawingCssValueKind.Double)
        };
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingConverters: converters);
        StringAssert.Contains(generated, "context.BindSource(node1, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty");
        StringAssert.Contains(generated, "DrawingSourceReference.ElementName(\"source\")");
        StringAssert.Contains(generated, "BindingConverters.LengthPlus(input, argument)");
        StringAssert.Contains(generated, "DrawingBindingDynamicResource(\"offset\", typeof(double))");
        var missing = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("ElementName=source", "ElementName=outside", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingConverters: converters));
        StringAssert.Contains(missing.Message, "ElementName");
    }

    [TestMethod]
    public void TemplateVisualSourceBindingCompilesNestedPathAndRelativeModes()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel width="20">
                <d:DrawingButton width="{Binding Content.Width, ElementName=source, FallbackValue=5}" />
                <d:DrawingContentControl x:Name="source"><d:DrawingButton width="12" /></d:DrawingContentControl>
                <d:DrawingButton width="{Binding width, RelativeSource=Ancestor, AncestorType=DrawingPanel}" />
                <d:DrawingButton content="Hello" width="{Binding content, RelativeSource=Self, Converter=TextLength}" />
                <d:DrawingButton width="{Binding width, RelativeSource=TemplatedParent}" />
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingPanel"] = Objects["DrawingPanel"] with { Properties = ["width"] }
        };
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
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties,
            bindingSources: paths, bindingConverters: converters);
        StringAssert.Contains(generated, "context.BindSource(node1, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty");
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.DrawControls.DrawingContentControl)");
        StringAssert.Contains(generated, "DrawingSourceReference.Ancestor(typeof(global::MicroSugar.Mxui.DrawControls.DrawingPanel), 1, global::MicroSugar.Mxui.DrawControls.DrawingAncestorTree.Logical)");
        StringAssert.Contains(generated, "DrawingSourceReference.Self");
        StringAssert.Contains(generated, "DrawingSourceReference.TemplatedParent");
    }

    [TestMethod]
    public void TemplateAndBlueprintCompileNullAndMarkupEscapeAcrossSupportedSlots()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingScrollViewer"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScrollViewer",
                DrawingXamlContentKind.None, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Items"] = new("Items", true) })
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="stored" content="{x:Null}" />
                  <d:DrawingButton x:Key="clone" x:Shared="False" content="{}{Binding Caption}" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton content="{}{x:Null}" />
                <d:DrawingButton><d:DrawingButton.content>{x:Null}</d:DrawingButton.content></d:DrawingButton>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{x:Null}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{x:Null}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource clone}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource stored}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "context.Set(node1, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"{x:Null}\")");
        StringAssert.Contains(generated, "context.Set(node2, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, null)");
        StringAssert.Contains(generated, "context.Set(node3, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, null)");
        StringAssert.Contains(generated, ".Items = null;");
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"{Binding Caption}\")");
        StringAssert.Contains(generated, "SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, null)");
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        var options = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("content=\"{}{Binding Caption}\"",
                "content=\"{Binding Caption, FallbackValue={x:Null}, TargetNullValue={}{x:Null}}\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, bindingSources: sources);
        StringAssert.Contains(options, "DrawingBindingValueOptions(true, null, true, \"{x:Null}\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("content=\"{}{x:Null}\"", "width=\"{x:Null}\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        var nonNullableProperties = new Dictionary<string, DrawingCssPropertySymbol>(Properties)
        { ["content"] = Properties["content"] with { IsNullable = false } };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml, "Generated", "Factory", objects, nonNullableProperties));
        const string boundNull = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingButton content="{Binding Caption, FallbackValue={x:Null}}" />
            </ControlTemplate>
            """;
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            boundNull, "Generated", "Factory", objects, nonNullableProperties, bindingSources: sources));
        var nonNullableContent = new Dictionary<string, DrawingXamlObjectSymbol>(objects)
        { ["DrawingContentControl"] = objects["DrawingContentControl"] with { ContentNullable = false } };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml, "Generated", "Factory", nonNullableContent, Properties));
        var nonNullableObject = new Dictionary<string, DrawingXamlObjectSymbol>(objects)
        {
            ["DrawingScrollViewer"] = objects["DrawingScrollViewer"] with
            {
                ObjectProperties = new Dictionary<string, DrawingXamlObjectPropertySymbol>
                { ["Items"] = new("Items") }
            }
        };
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml, "Generated", "Factory", nonNullableObject, Properties));
    }

    [TestMethod]
    public void TemplateBindingDiagnosticsIncludeLineAndProperty()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingButton>
                <d:DrawingButton.content>{Binding Missing}</d:DrawingButton.content>
              </d:DrawingButton>
            </ControlTemplate>
            """;
        var error = Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(error.Message, "line 3, column");
        StringAssert.Contains(error.Message, "<DrawingButton>.DrawingButton.content ({Binding Missing})");
        StringAssert.Contains(error.Message, "Unknown or incompatible Binding path");
    }

    [TestMethod]
    public void GeneratesFreshTemplateFactoryAndContextOwnedContributions()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel x:Name="root">
                <d:DrawingButton x:Name="part" width="{TemplateBinding width}" Smoke.Tag="7">
                  <d:DrawingButton.content>Save</d:DrawingButton.content>
                </d:DrawingButton>
                <d:DrawingContentPresenter x:Name="presenter" />
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "TemplateFactory", Objects, Properties, Attached);
        StringAssert.Contains(generated, "DrawingControlTemplate Create()");
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.DrawControls.DrawingControlTemplate(owner =>");
        StringAssert.Contains(generated, "if (owner is not global::MicroSugar.Mxui.DrawControls.DrawingContentControl)");
        StringAssert.Contains(generated, "node0.Children.Add(node1);");
        StringAssert.Contains(generated, "var node1 = (global::MicroSugar.Mxui.DrawControls.DrawingButton)node0.Children[0];");
        StringAssert.Contains(generated, "context.RegisterName(\"part\", node1);");
        StringAssert.Contains(generated, "context.Bind(node1, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(false, null, false, null));");
        StringAssert.Contains(generated, "context.Set(node1, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"Save\");");
        StringAssert.Contains(generated, "context.Set(node1, global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty, 7d);");
        StringAssert.Contains(generated, "context.PresentContent(node2);");
        StringAssert.Contains(generated, "created[i].Dispose();");
        Assert.IsFalse(generated.Contains(".SetValue(", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AttachedPropertyElementUsesTemplatePriority()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:DrawingButton>
                <d:Smoke.Tag>9</d:Smoke.Tag>
              </d:DrawingButton>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, Attached);
        StringAssert.Contains(generated,
            "context.Set(node0, global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty, 9d);");
    }

    [TestMethod]
    public void ScalarResourcesUseTemplatePriorityAndNestedScope()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><x:String x:Key="caption">Outer</x:String></d:DrawingPanel.Resources>
                <d:DrawingButton content="{StaticResource caption}" />
                <d:DrawingPanel>
                  <d:DrawingPanel.Resources><x:String x:Key="caption">Inner</x:String></d:DrawingPanel.Resources>
                  <d:DrawingButton><d:DrawingButton.content>{StaticResource caption}</d:DrawingButton.content></d:DrawingButton>
                </d:DrawingPanel>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "var scalarResource0_1 = \"Outer\";");
        StringAssert.Contains(generated, "var scalarResource2_1 = \"Inner\";");
        StringAssert.Contains(generated, "context.AddResource(node0, \"caption\", scalarResource0_1);");
        StringAssert.Contains(generated, "context.AddResource(node2, \"caption\", scalarResource2_1);");
        StringAssert.Contains(generated, "context.SetResource(node1, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"caption\");");
        StringAssert.Contains(generated, "context.SetResource(node3, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"caption\");");
        Assert.IsFalse(generated.Contains("SetStaticResource", StringComparison.Ordinal));
    }

    [TestMethod]
    public void DynamicResourcesGenerateTemplatePriorityBindings()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><x:Double x:Key="size">31</x:Double></d:DrawingPanel.Resources>
                <d:DrawingButton width="{DynamicResource size}" content="{DynamicResource caption}" />
                <d:DrawingButton><d:Smoke.Tag>{DynamicResource marker}</d:Smoke.Tag></d:DrawingButton>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties, Attached);
        StringAssert.Contains(generated, "context.BindResource(node1, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, \"size\");");
        StringAssert.Contains(generated, "context.BindResource(node1, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"caption\");");
        StringAssert.Contains(generated, "context.BindResource(node2, global::MicroSugar.Mxui.ContractTests.SmokeAttachedProperties.TagProperty, \"marker\");");
        Assert.IsFalse(generated.Contains("SetDynamicResource", StringComparison.Ordinal));
    }

    [TestMethod]
    public void DataContextBindingGeneratesTemplatePriorityPathContribution()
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
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:DrawingButton content="{Binding Profile.Caption, FallbackValue=Missing, TargetNullValue=Empty}" />
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "context.BindDataContext(node0, global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(true, \"Missing\", true, \"Empty\")");
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.ContractTests.BindingProfile)");
        Assert.IsFalse(generated.Contains("SetDataContextBinding", StringComparison.Ordinal));
        var quoted = xaml.Replace("FallbackValue=Missing", "FallbackValue='Missing, item'", StringComparison.Ordinal);
        var quotedGenerated = DrawingXamlTemplateCompiler.Compile(quoted, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(quotedGenerated, "DrawingBindingValueOptions(true, \"Missing, item\", true, \"Empty\")");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(xaml,
            "Generated", "Factory", Objects, Properties));
    }

    [TestMethod]
    public void TemplateBindingConverterUsesSharedTypedFrontend()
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
        const string xaml = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingContentControl\"><d:DrawingButton width=\"{Binding Caption, Converter=TextLength, FallbackValue=5}\"/></ControlTemplate>";
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(generated, "context.BindDataContext(node0, global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty");
        StringAssert.Contains(generated, "BindingConverters.Length(input)");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(xaml,
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
    }

    [TestMethod]
    public void TemplateBindingConverterParameterUsesSharedTypedFrontend()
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
        const string xaml = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingContentControl\"><d:DrawingButton width=\"{Binding Caption, Converter=LengthPlus, ConverterParameter=2}\"/></ControlTemplate>";
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(generated, "BindingConverters.LengthPlus(input, argument)");
        StringAssert.Contains(generated, "true, 2d)");
        var dynamicResource = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("ConverterParameter=2", "ConverterParameter={DynamicResource offset}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(dynamicResource, "DrawingBindingDynamicResource(\"offset\", typeof(double))");
    }

    [TestMethod]
    public void TemplateBindingStaticResourceOptionsUseGeneratedNodeScope()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><x:String x:Key="missing">Missing</x:String></d:DrawingPanel.Resources>
                <d:DrawingButton content="{Binding Caption, FallbackValue={StaticResource missing}}" />
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingResource.ResolveStatic(node1, \"missing\", typeof(string))");
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("StaticResource missing", "StaticResource absent", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources), "\"absent\", typeof(string)");
    }

    [TestMethod]
    public void TemplateBindingDynamicResourceOptionsUseSharedFrontend()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingContentControl\"><d:DrawingButton content=\"{Binding Caption, FallbackValue={DynamicResource missing}}\"/></ControlTemplate>";
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingBindingDynamicResource(\"missing\", typeof(string))");
    }

    [TestMethod]
    public void ObjectResourceAndInlineContentHaveInstanceOwnership()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="action" content="Resource" />
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content><d:DrawingButton content="Inline" /></d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "context.AddOwnedResource(node0, \"action\", owned0);");
        StringAssert.Contains(generated, "owned0.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"Resource\");");
        StringAssert.Contains(generated, "context.SetResource(node1, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, \"action\");");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned1);");
        StringAssert.Contains(generated, "context.Set(node2, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned1);");
        var repeated = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("</d:DrawingPanel>",
                "<d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl></d:DrawingPanel>",
                StringComparison.Ordinal), "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(repeated.Message, "<DrawingContentControl.Content>");
        StringAssert.Contains(repeated.Message, "x:Shared=\"False\"");
    }

    [TestMethod]
    public void NonLeafObjectContentAndResourceOwnEveryGeneratedChild()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingPanel x:Key="action"><d:DrawingButton content="Resource" /></d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingPanel><d:DrawingPanel><d:DrawingButton content="Inline" /></d:DrawingPanel></d:DrawingPanel></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "context.AddOwnedResource(node0, \"action\", owned0);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned1);");
        StringAssert.Contains(generated, "owned0.Children.Add(owned1);");
        StringAssert.Contains(generated, "context.SetResource(node1, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, \"action\");");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned2);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned3);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned4);");
        StringAssert.Contains(generated, "owned3.Children.Add(owned4);");
        StringAssert.Contains(generated, "owned2.Children.Add(owned3);");
        StringAssert.Contains(generated, "context.Set(node2, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned2);");
    }

    [TestMethod]
    public void OrdinaryTemplateOwnedObjectsAcceptLiteralScalarPropertyElementsOnly()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <x:String x:Key="caption">Resource text</x:String>
                  <d:DrawingButton x:Key="action">
                    <d:DrawingButton.content>Resource</d:DrawingButton.content>
                  </d:DrawingButton>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>
                    <d:DrawingButton><d:DrawingButton.width>3</d:DrawingButton.width></d:DrawingButton>
                  </d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated,
            "owned0.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"Resource\");");
        StringAssert.Contains(generated,
            "owned1.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, 3d);");

        var duplicate = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton x:Key=\"action\">", "<d:DrawingButton x:Key=\"action\" content=\"Attribute\">",
                StringComparison.Ordinal), "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(duplicate.Message, "Duplicate template object value property");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton.content>Resource</d:DrawingButton.content>",
                "<d:DrawingButton.content>{StaticResource caption}</d:DrawingButton.content>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton.content>Resource</d:DrawingButton.content>",
                "<d:DrawingButton.content>{Binding Caption}</d:DrawingButton.content>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
    }

    [TestMethod]
    public void ExplicitChildrenPropertyPreservesTemplateOwnershipPaths()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Children>
                  <d:DrawingContentControl>
                    <d:DrawingPanel>
                      <d:DrawingPanel.Children><d:DrawingButton content="Nested" /></d:DrawingPanel.Children>
                    </d:DrawingPanel>
                  </d:DrawingContentControl>
                </d:DrawingPanel.Children>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "node0.Children.Add(node1);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned0);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned1);");
        StringAssert.Contains(generated, "owned0.Children.Add(owned1);");
        StringAssert.Contains(generated, "context.Set(node1, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned0);");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("</d:DrawingPanel.Children>", "</d:DrawingPanel.Children><d:DrawingButton />", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
    }

    [TestMethod]
    public void RegisteredScalarCollectionWorksOnVisualAndOwnedTemplateNodes()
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
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingButton><d:DrawingButton.StyleClasses><x:String>visual</x:String></d:DrawingButton.StyleClasses></d:DrawingButton>
                <d:DrawingContentControl>
                  <d:DrawingButton><d:DrawingButton.StyleClasses><x:String>owned</x:String></d:DrawingButton.StyleClasses></d:DrawingButton>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node1.StyleClasses.Add(\"visual\");");
        StringAssert.Contains(generated, "owned0.StyleClasses.Add(\"owned\");");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<x:String>owned</x:String>", "<x:Boolean>true</x:Boolean>", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
    }

    [TestMethod]
    public void ObjectCollectionItemsAreOwnedByTemplateContext()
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
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:DrawingContentControl>
                <d:DrawingContentControl.Decorations><d:DrawingButton content="Owned" /></d:DrawingContentControl.Decorations>
              </d:DrawingContentControl>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned0);");
        StringAssert.Contains(generated, "node0.Children.Add(owned0);");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("</d:DrawingContentControl.Decorations>",
                "</d:DrawingContentControl.Decorations><d:DrawingContentControl.Decorations />",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties));

        var nested = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:DrawingContentControl>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Decorations><d:DrawingButton content="Nested" /></d:DrawingContentControl.Decorations>
                </d:DrawingContentControl>
              </d:DrawingContentControl>
            </ControlTemplate>
            """, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(nested, "context.OwnGeneratedElement(owned0);");
        StringAssert.Contains(nested, "context.OwnGeneratedElement(owned1);");
        StringAssert.Contains(nested, "owned0.Children.Add(owned1);");
    }

    [TestMethod]
    public void TemplateObjectCollectionStaticResourceSharesTheResourceOwnership()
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
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingContentControl>
                <d:DrawingContentControl.Resources><d:DrawingButton x:Key="action" content="Resource" /></d:DrawingContentControl.Resources>
                <d:DrawingContentControl.Decorations>{StaticResource action}</d:DrawingContentControl.Decorations>
              </d:DrawingContentControl>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "context.AddOwnedResource(node0, \"action\", owned0);");
        StringAssert.Contains(generated, "node0.Children.Add(owned0);");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("</d:DrawingContentControl>",
                "<d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("StaticResource action", "StaticResource missing", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));

        var nested = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><d:DrawingButton x:Key="action" /></d:DrawingPanel.Resources>
                <d:DrawingContentControl>
                  <d:DrawingContentControl>
                    <d:DrawingContentControl.Decorations>{StaticResource action}</d:DrawingContentControl.Decorations>
                  </d:DrawingContentControl>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(nested, "owned1.Children.Add(owned0);");
    }

    [TestMethod]
    public void TemplateObjectCollectionMixedItemsPreserveOrderIncludingBorrowingInBlueprints()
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
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingContentControl>
                <d:DrawingContentControl.Resources><d:DrawingButton x:Key="shared" content="Resource" /></d:DrawingContentControl.Resources>
                <d:DrawingContentControl.Decorations>
                  <d:DrawingButton content="First" />
                  {StaticResource shared} {BorrowedObject external}
                  <d:DrawingButton content="Last" />
                </d:DrawingContentControl.Decorations>
              </d:DrawingContentControl>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties,
            borrowedObjects: borrowed);
        StringAssert.Contains(generated, "provide_external((global::MicroSugar.Mxui.DrawControls.DrawingContentControl)context.Owner)");
        var first = generated.IndexOf("node0.Children.Add(owned1);", StringComparison.Ordinal);
        var resource = generated.IndexOf("node0.Children.Add(owned0);", StringComparison.Ordinal);
        var external = generated.IndexOf("node0.Children.Add(borrowed_external);", StringComparison.Ordinal);
        var last = generated.IndexOf("node0.Children.Add(owned2);", StringComparison.Ordinal);
        Assert.IsTrue(first < resource && resource < external && external < last);
        Assert.IsTrue(generated.IndexOf("context.OwnGeneratedElement(owned2);", StringComparison.Ordinal) < last);
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{BorrowedObject external}", "{BorrowedObject missing}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        var missingResource = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource shared}", "{StaticResource missing}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        StringAssert.Contains(missingResource.Message, "line 5, column");
        StringAssert.Contains(missingResource.Message, "<DrawingContentControl.Decorations>");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{BorrowedObject external}", "{BorrowedObject external} {BorrowedObject external}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource shared}", "{StaticResource shared} {StaticResource shared}", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        const string blueprint = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="shared" x:Shared="False" />
                  <d:DrawingContentControl x:Key="collection" x:Shared="False">
                    <d:DrawingContentControl.Decorations>
                      <d:DrawingButton /> {StaticResource shared} {BorrowedObject external}
                    </d:DrawingContentControl.Decorations>
                  </d:DrawingContentControl>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource collection}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource collection}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var cloned = DrawingXamlTemplateCompiler.Compile(
            blueprint, "Generated", "Factory", objects, Properties, borrowedObjects: borrowed);
        Assert.AreEqual(2, cloned.Split("= provide_external(typedOwner)", StringSplitOptions.None).Length - 1);
        Assert.IsFalse(cloned.Contains("var borrowed_external =", StringComparison.Ordinal));
        const string nestedInvalid = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" TargetType="DrawingContentControl">
              <d:DrawingContentControl>
                <d:DrawingContentControl.Decorations>
                  <d:DrawingContentControl>
                    <d:DrawingContentControl.Decorations>{StaticResource missing}</d:DrawingContentControl.Decorations>
                  </d:DrawingContentControl>
                </d:DrawingContentControl.Decorations>
              </d:DrawingContentControl>
            </ControlTemplate>
            """;
        var nestedError = Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlTemplateCompiler.Compile(nestedInvalid, "Generated", "Factory", objects, Properties));
        StringAssert.Contains(nestedError.Message, "line 5, column");
        StringAssert.Contains(nestedError.Message, "<DrawingContentControl.Decorations>");
    }

    [TestMethod]
    public void TemplateObjectPropertySupportsVisualOwnedAndResourceValues()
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
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources><d:DrawingVirtualizingItemsControl x:Key="items" /></d:DrawingPanel.Resources>
                <d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{StaticResource items}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
                <d:DrawingContentControl>
                  <d:DrawingScrollViewer><d:DrawingScrollViewer.Items><d:DrawingVirtualizingItemsControl /></d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "context.AddOwnedResource(node0, \"items\", owned0);");
        StringAssert.Contains(generated, "node1.Items = owned0;");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned2);");
        StringAssert.Contains(generated, "owned1.Items = owned2;");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("</d:DrawingScrollViewer.Items>",
                "<d:DrawingVirtualizingItemsControl /></d:DrawingScrollViewer.Items>", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingContentControl>",
                "<d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{StaticResource items}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer><d:DrawingContentControl>",
                StringComparison.Ordinal), "Generated", "Factory", objects, Properties));
    }

    [TestMethod]
    public void TemplateBorrowedObjectProvidersArePerApplicationAndNeverOwned()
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
            ["items"] = new("global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl"),
            ["decoration"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton"),
            ["nestedItems"] = new("global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl"),
            ["content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton"),
            ["nestedContent"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton")
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{BorrowedObject items}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Decorations>{BorrowedObject decoration}</d:DrawingContentControl.Decorations>
                  <d:DrawingContentControl.Content>
                    <d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{BorrowedObject nestedItems}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
                  </d:DrawingContentControl.Content>
                </d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{BorrowedObject content}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>
                    <d:DrawingContentControl><d:DrawingContentControl.Content>{BorrowedObject nestedContent}</d:DrawingContentControl.Content></d:DrawingContentControl>
                  </d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory",
            objects, Properties, borrowedObjects: borrowed);
        StringAssert.Contains(generated, "Func<global::MicroSugar.Mxui.DrawControls.DrawingContentControl, global::MicroSugar.Mxui.DrawControls.DrawingButton> provide_decoration");
        StringAssert.Contains(generated, "provide_items((global::MicroSugar.Mxui.DrawControls.DrawingContentControl)context.Owner)");
        StringAssert.Contains(generated, "node1.Items = borrowed_items;");
        StringAssert.Contains(generated, "node2.Children.Add(borrowed_decoration);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned0);");
        StringAssert.Contains(generated, "owned0.Items = borrowed_nestedItems;");
        StringAssert.Contains(generated, "context.Set(node3, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, borrowed_content);");
        StringAssert.Contains(generated, "context.OwnGeneratedElement(owned1);");
        StringAssert.Contains(generated, "owned1.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, borrowed_nestedContent);");
        Assert.IsTrue(generated.IndexOf("context.OwnGeneratedElement(owned0);", StringComparison.Ordinal) <
            generated.IndexOf("owned0.Items = borrowed_nestedItems;", StringComparison.Ordinal));
        Assert.IsTrue(generated.IndexOf("context.OwnGeneratedElement(owned1);", StringComparison.Ordinal) <
            generated.IndexOf("owned1.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, borrowed_nestedContent);", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("BorrowedObject items", "BorrowedObject unknown", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("BorrowedObject nestedItems", "BorrowedObject items", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("BorrowedObject nestedContent", "BorrowedObject content", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("BorrowedObject content", "BorrowedObject unknown", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
    }

    [TestMethod]
    public void NonSharedTemplateObjectResourcesCreateDistinctOwnedValues()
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
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="action" x:Shared="False" content="Fresh" />
                  <d:DrawingVirtualizingItemsControl x:Key="items" x:Shared="False" />
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Decorations>{StaticResource action}</d:DrawingContentControl.Decorations></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Decorations>{StaticResource action}</d:DrawingContentControl.Decorations></d:DrawingContentControl>
                <d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{StaticResource items}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
                <d:DrawingScrollViewer><d:DrawingScrollViewer.Items>{StaticResource items}</d:DrawingScrollViewer.Items></d:DrawingScrollViewer>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "node1.Children.Add(owned0);");
        StringAssert.Contains(generated, "node2.Children.Add(owned1);");
        StringAssert.Contains(generated, "node3.Items = owned2;");
        StringAssert.Contains(generated, "node4.Items = owned3;");
        Assert.AreEqual(4, generated.Split("context.OwnGeneratedElement(", StringSplitOptions.None).Length - 1);
        Assert.IsFalse(generated.Contains("AddOwnedResource(node0, \"action\"", StringComparison.Ordinal));
        Assert.IsFalse(generated.Contains("AddOwnedResource(node0, \"items\"", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("x:Shared=\"False\"", "x:Shared=\"Maybe\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("x:Shared=\"False\"", "x:Shared=\"True\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties));
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("content=\"Fresh\"", "content=\"{StaticResource missing}\"", StringComparison.Ordinal),
            "Generated", "Factory", objects, Properties), "DrawingBindingResource.ResolveStatic");

        var nested = DrawingXamlTemplateCompiler.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingPanel x:Key="panel" x:Shared="False"><d:DrawingButton content="Nested" /></d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource panel}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource panel}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(nested, "owned0.Children.Add(owned1);");
        StringAssert.Contains(nested, "owned2.Children.Add(owned3);");
        StringAssert.Contains(nested, "context.Set(node1, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned0);");
        StringAssert.Contains(nested, "context.Set(node2, global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned2);");
    }

    [TestMethod]
    public void NonSharedBlueprintScalarResourcesUseDeclarationScopeForEveryClone()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <x:String x:Key="caption">Declared</x:String>
                  <x:Double x:Key="size">7</x:Double>
                  <d:DrawingPanel x:Key="panel" x:Shared="False">
                    <d:DrawingButton content="{StaticResource caption}" width="{StaticResource size}" />
                  </d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Resources><x:String x:Key="caption">Shadow</x:String></d:DrawingContentControl.Resources>
                  <d:DrawingContentControl.Content>{StaticResource panel}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
                <d:DrawingContentControl>
                  <d:DrawingContentControl.Content>{StaticResource panel}</d:DrawingContentControl.Content>
                </d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(generated, "owned1.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"caption\", global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty.PropertyType));");
        StringAssert.Contains(generated, "owned1.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_2, \"size\", global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty.PropertyType));");
        StringAssert.Contains(generated, "owned3.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"caption\", global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty.PropertyType));");
        StringAssert.Contains(generated, "owned3.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_2, \"size\", global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty.PropertyType));");
        Assert.IsFalse(generated.Contains("context.SetResource(owned", StringComparison.Ordinal));

        void Reject(string changed) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlTemplateCompiler.Compile(changed, "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(xaml.Replace("{StaticResource caption}", "{StaticResource missing}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties), "DrawingBindingResource.ResolveStatic");
        Reject(xaml.Replace("width=\"{StaticResource size}\"", "width=\"{StaticResource caption}\"", StringComparison.Ordinal));
        var dynamic = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource caption}", "{DynamicResource caption}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties);
        Assert.AreEqual(2, dynamic.Split(".SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"caption\");", StringSplitOptions.None).Length - 1);
        Assert.IsFalse(dynamic.Contains("context.BindResource(owned", StringComparison.Ordinal));
        var late = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource caption}", "{DynamicResource live}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties);
        Assert.AreEqual(2, late.Split(".SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"live\");", StringSplitOptions.None).Length - 1);
        Reject(xaml.Replace("{StaticResource caption}", "{DynamicResource }", StringComparison.Ordinal));
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource caption}", "{DynamicResource two keys}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties), "\"two keys\"");
        Reject(xaml.Replace("width=\"{StaticResource size}\"", "width=\"{DynamicResource caption}\"", StringComparison.Ordinal));
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<x:String x:Key=\"caption\">Declared</x:String>", "", StringComparison.Ordinal)
                .Replace("</d:DrawingPanel.Resources>", "<x:String x:Key=\"caption\">Late</x:String></d:DrawingPanel.Resources>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties), "DrawingBindingResource.ResolveStatic");
    }

    [TestMethod]
    public void NonSharedBlueprintBindingCompilesTypedLocalPathForEachClone()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String),
            ["Profile.Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption",
                DrawingCssValueKind.String,
                [
                    new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Profile"),
                    new("global::MicroSugar.Mxui.ContractTests.BindingProfile", "Caption")
                ])
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <x:String x:Key="fallback">Missing</x:String>
                  <x:String x:Key="empty">Empty</x:String>
                  <x:Double x:Key="number">7</x:Double>
                  <d:DrawingButton x:Key="action" x:Shared="False" content="{Binding Caption}" />
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        Assert.AreEqual(2, generated.Split(".SetDataContextBinding(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty", StringSplitOptions.None).Length - 1);
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.ContractTests.BindingModel)");
        Assert.IsFalse(generated.Contains("context.BindDataContext(owned", StringComparison.Ordinal));

        var nested = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption}", "{Binding Profile.Caption}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(nested, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.ContractTests.BindingProfile)");
        var options = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption}",
                "{Binding Caption, FallbackValue={StaticResource fallback}, TargetNullValue={DynamicResource empty}}",
                StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(options, "DrawingBindingValueOptions(true, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"fallback\", typeof(string)), true, new global::MicroSugar.Mxui.DrawControls.DrawingBindingDynamicResource(\"empty\", typeof(string)))");
        Assert.IsFalse(options.Contains("ResolveStatic(owned", StringComparison.Ordinal));
        var literalOptions = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption}", "{Binding Caption, FallbackValue='Literal, value', TargetNullValue=Empty}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(literalOptions, "DrawingBindingValueOptions(true, \"Literal, value\", true, \"Empty\")");
        var wrongKind = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption}", "{Binding Caption, FallbackValue={StaticResource number}}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        StringAssert.Contains(wrongKind.Message, "line 8, column");
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption}", "{Binding Caption, FallbackValue={StaticResource missing}}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources), "ResolveStatic");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption}", "{Binding Caption, Converter=Missing}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml, "Generated", "Factory", Objects, Properties));
    }

    [TestMethod]
    public void NonSharedBlueprintBindingConverterSupportsTypedParameters()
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
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <x:Double x:Key="offset">2</x:Double>
                  <d:DrawingButton x:Key="action" x:Shared="False"
                                   width="{Binding Caption, Converter=LengthPlus, ConverterParameter={StaticResource offset}}" />
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources, bindingConverters: converters);
        Assert.AreEqual(2, generated.Split("BindingConverters.LengthPlus(input, argument)", StringSplitOptions.None).Length - 1);
        StringAssert.Contains(generated, "true, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"offset\", typeof(double))");
        Assert.IsFalse(generated.Contains("ResolveStatic(owned", StringComparison.Ordinal));

        var literal = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource offset}", "4", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(literal, "true, 4d)");
        var dynamicResource = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource offset}", "{DynamicResource offset}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters);
        StringAssert.Contains(dynamicResource, "DrawingBindingDynamicResource(\"offset\", typeof(double))");

        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(xaml,
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("ConverterParameter={StaticResource offset}", "", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<x:Double x:Key=\"offset\">2</x:Double>", "<x:String x:Key=\"offset\">wrong</x:String>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources, bindingConverters: converters));
    }

    [TestMethod]
    public void NonSharedBlueprintScalarPropertyElementsShareAttributeSemantics()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        {
            ["Caption"] = new("global::MicroSugar.Mxui.ContractTests.BindingModel", "Caption", DrawingCssValueKind.String)
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <x:String x:Key="label">Declared</x:String>
                  <d:DrawingPanel x:Key="action" x:Shared="False">
                    <d:DrawingButton>
                      <d:DrawingButton.content>{Binding Caption, FallbackValue={StaticResource label}}</d:DrawingButton.content>
                      <d:DrawingButton.width>3</d:DrawingButton.width>
                    </d:DrawingButton>
                    <d:DrawingButton>
                      <d:DrawingButton.content>{StaticResource label}</d:DrawingButton.content>
                    </d:DrawingButton>
                    <d:DrawingButton>
                      <d:DrawingButton.content>{DynamicResource live}</d:DrawingButton.content>
                    </d:DrawingButton>
                  </d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties,
            bindingSources: sources);
        StringAssert.Contains(generated, ".SetDataContextBinding(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty");
        StringAssert.Contains(generated, "DrawingBindingValueOptions(true, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"label\", typeof(string))");
        StringAssert.Contains(generated, ".SetValue(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"label\", global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty.PropertyType))");
        StringAssert.Contains(generated, ".SetDynamicResource(global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty, \"live\")");
        StringAssert.Contains(generated, ".SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, 3d);");

        var duplicate = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton>", "<d:DrawingButton content=\"Attribute\">", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        StringAssert.Contains(duplicate.Message, "Duplicate template object value property");
        var wrongKind = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton.content>{StaticResource label}</d:DrawingButton.content>",
                "<d:DrawingButton.width>{StaticResource label}</d:DrawingButton.width>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        StringAssert.Contains(wrongKind.Message, "line 12, column");
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{StaticResource label}</d:DrawingButton.content>",
                "{StaticResource missing}</d:DrawingButton.content>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources), "DrawingBindingResource.ResolveStatic");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton.width>3</d:DrawingButton.width>",
                "<d:DrawingButton.width>{DynamicResource label}</d:DrawingButton.width>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        var typed = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton.width>3</d:DrawingButton.width>",
                "<d:DrawingButton.width><x:Double>3</x:Double></d:DrawingButton.width>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources);
        StringAssert.Contains(typed, ".SetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty, 3d);");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("<d:DrawingButton.width>3</d:DrawingButton.width>",
                "<d:DrawingButton.width><x:String>3</x:String></d:DrawingButton.width>", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        var invalidBinding = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("{Binding Caption, FallbackValue={StaticResource label}}", "{Binding Missing}", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties, bindingSources: sources));
        StringAssert.Contains(invalidBinding.Message, "line 8, column");
        StringAssert.Contains(invalidBinding.Message, "<DrawingButton>.content ({Binding Missing})");
    }

    [TestMethod]
    public void NonSharedBlueprintNamesAreScopedPerClone()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingPanel x:Key="action" x:Shared="False" x:Name="group">
                    <d:DrawingButton x:Name="part" content="Cloned" />
                  </d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl x:Name="part"><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        Assert.AreEqual(2, generated.Split("DrawingTree.AttachGeneratedObjectNameScope(", StringSplitOptions.None).Length - 1);
        Assert.AreEqual(2, generated.Split("(\"group\", owned", StringSplitOptions.None).Length - 1);
        Assert.AreEqual(2, generated.Split("(\"part\", owned", StringSplitOptions.None).Length - 1);
        StringAssert.Contains(generated, "context.RegisterName(\"part\", node1);");

        var duplicate = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("x:Name=\"group\"", "x:Name=\"part\"", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(duplicate.Message, "Duplicate blueprint x:Name");
        StringAssert.Contains(duplicate.Message, "line 6, column");
        var invalid = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("x:Name=\"group\"", "x:Name=\"bad-name\"", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(invalid.Message, "Invalid blueprint x:Name");
        var ordinary = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("x:Shared=\"False\" ", "", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(ordinary.Message, "Unsupported template object value property");
    }

    [TestMethod]
    public void NonSharedBlueprintElementNameBindingUsesTypedCloneLocalSource()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingPanel x:Key="pair" x:Shared="False">
                    <d:DrawingButton x:Name="target" width="{Binding width, ElementName=source}" />
                    <d:DrawingButton x:Name="source" width="12" />
                  </d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl x:Name="outside"><d:DrawingContentControl.Content>{StaticResource pair}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource pair}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties);
        Assert.AreEqual(2, generated.Split("DrawingSourceReference.ElementName(\"source\")", StringSplitOptions.None).Length - 1);
        StringAssert.Contains(generated,
            "static element => ((global::MicroSugar.Mxui.DrawControls.DrawingButton)element).GetValue(global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty)");
        StringAssert.Contains(generated,
            "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty.Name");
        Assert.IsFalse(generated.Contains("BindDataContext(owned", StringComparison.Ordinal));

        var missing = Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("ElementName=source", "ElementName=outside", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        StringAssert.Contains(missing.Message, "Unknown or incompatible ElementName Binding source");
        StringAssert.Contains(missing.Message, "line 6, column");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("Binding width, ElementName=source", "Binding content, ElementName=source", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("ElementName=source", "ElementName=bad-name", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties));
        var options = DrawingXamlTemplateCompiler.Compile(
            xaml.Replace("ElementName=source", "ElementName=source, FallbackValue=3", StringComparison.Ordinal),
            "Generated", "Factory", Objects, Properties);
        StringAssert.Contains(options, "DrawingBindingValueOptions(true, 3d, false, null)");

        var converters = new Dictionary<string, DrawingXamlBindingConverterSymbol>
        {
            ["LengthPlus"] = new("global::MicroSugar.Mxui.ContractTests.BindingConverters", "LengthPlus",
                DrawingCssValueKind.String, DrawingCssValueKind.Double, DrawingCssValueKind.Double)
        };
        var withOptions = xaml.Replace("<d:DrawingPanel.Resources>",
                "<d:DrawingPanel.Resources><x:Double x:Key=\"fallback\">4</x:Double>", StringComparison.Ordinal)
            .Replace("Binding width, ElementName=source",
                "Binding content, ElementName=source, Converter=LengthPlus, ConverterParameter={DynamicResource offset}, FallbackValue={StaticResource fallback}, TargetNullValue={DynamicResource null}", StringComparison.Ordinal);
        var converted = DrawingXamlTemplateCompiler.Compile(withOptions, "Generated", "Factory", Objects, Properties,
            bindingConverters: converters);
        Assert.AreEqual(2, converted.Split("BindingConverters.LengthPlus(input, argument)", StringSplitOptions.None).Length - 1);
        Assert.AreEqual(2, converted.Split("DrawingBindingValueOptions(true, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic(scalarResource0_1, \"fallback\", typeof(double)), true,", StringSplitOptions.None).Length - 1);
        StringAssert.Contains(converted, "DrawingBindingDynamicResource(\"offset\", typeof(double))");
    }

    [TestMethod]
    public void NonSharedBlueprintCompilesNestedElementNameAndRelativeBindings()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingPanel x:Key="pair" x:Shared="False" width="20">
                    <d:DrawingButton width="{Binding Content.Width, ElementName=source, FallbackValue=5}" />
                    <d:DrawingContentControl x:Name="source"><d:DrawingButton width="12" /></d:DrawingContentControl>
                    <d:DrawingButton width="{Binding width, RelativeSource=Ancestor, AncestorType=DrawingPanel}" />
                    <d:DrawingButton content="Hello" width="{Binding content, RelativeSource=Self, Converter=TextLength}" />
                    <d:DrawingButton width="{Binding width, RelativeSource=TemplatedParent}" />
                  </d:DrawingPanel>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource pair}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingPanel"] = Objects["DrawingPanel"] with { Properties = ["width"] }
        };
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
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties,
            bindingSources: paths, bindingConverters: converters);
        StringAssert.Contains(generated, "DrawingSourceReference.ElementName(\"source\")");
        StringAssert.Contains(generated, "DrawingBindingPathSegment(typeof(global::MicroSugar.Mxui.DrawControls.DrawingContentControl)");
        StringAssert.Contains(generated, "DrawingSourceReference.Ancestor(typeof(global::MicroSugar.Mxui.DrawControls.DrawingPanel), 1, global::MicroSugar.Mxui.DrawControls.DrawingAncestorTree.Logical)");
        StringAssert.Contains(generated, "DrawingSourceReference.Self");
        StringAssert.Contains(generated, "DrawingSourceReference.TemplatedParent");
    }

    [TestMethod]
    public void NonSharedBlueprintCanCloneEarlierBlueprintReferencesWithoutSharingObjects()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(Objects)
        {
            ["DrawingContentControl"] = Objects["DrawingContentControl"] with
            {
                Collections = new Dictionary<string, DrawingXamlCollectionSymbol>
                {
                    ["Decorations"] = new("Children", null)
                }
            },
            ["DrawingScrollViewer"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScrollViewer",
                DrawingXamlContentKind.None, [], ObjectProperties:
                new Dictionary<string, DrawingXamlObjectPropertySymbol> { ["Items"] = new("Items") }),
            ["DrawingVirtualizingItemsControl"] = new(
                "global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl",
                DrawingXamlContentKind.None, [])
        };
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:DrawingButton x:Key="leaf" x:Shared="False" content="Leaf" />
                  <d:DrawingVirtualizingItemsControl x:Key="items" x:Shared="False" />
                  <d:DrawingContentControl x:Key="content" x:Shared="False">
                    <d:DrawingContentControl.Content>{StaticResource leaf}</d:DrawingContentControl.Content>
                  </d:DrawingContentControl>
                  <d:DrawingContentControl x:Key="collection" x:Shared="False">
                    <d:DrawingContentControl.Decorations>{StaticResource leaf}</d:DrawingContentControl.Decorations>
                  </d:DrawingContentControl>
                  <d:DrawingScrollViewer x:Key="property" x:Shared="False">
                    <d:DrawingScrollViewer.Items>{StaticResource items}</d:DrawingScrollViewer.Items>
                  </d:DrawingScrollViewer>
                </d:DrawingPanel.Resources>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource content}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource content}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource collection}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource collection}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource property}</d:DrawingContentControl.Content></d:DrawingContentControl>
                <d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource property}</d:DrawingContentControl.Content></d:DrawingContentControl>
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", objects, Properties);
        StringAssert.Contains(generated, "owned0.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned1);");
        StringAssert.Contains(generated, "owned2.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned3);");
        StringAssert.Contains(generated, "owned4.Children.Add(owned5);");
        StringAssert.Contains(generated, "owned6.Children.Add(owned7);");
        StringAssert.Contains(generated, "owned8.Items = owned9;");
        StringAssert.Contains(generated, "owned10.Items = owned11;");
        Assert.IsTrue(generated.IndexOf("context.OwnGeneratedElement(owned1);", StringComparison.Ordinal) <
            generated.IndexOf("owned0.SetValue(global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty, owned1);", StringComparison.Ordinal));
        Assert.IsTrue(generated.IndexOf("context.OwnGeneratedElement(owned9);", StringComparison.Ordinal) <
            generated.IndexOf("owned8.Items = owned9;", StringComparison.Ordinal));
        Assert.AreEqual(12, generated.Split("context.OwnGeneratedElement(", StringSplitOptions.None).Length - 1);
        Assert.IsFalse(generated.Contains("AddOwnedResource(node0", StringComparison.Ordinal));

        void Reject(string changed, IReadOnlyDictionary<string, DrawingXamlBorrowedObjectSymbol>? borrowed = null) =>
            Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
                changed, "Generated", "Factory", objects, Properties, borrowedObjects: borrowed));
        Reject(xaml.Replace("{StaticResource leaf}", "{StaticResource missing}", StringComparison.Ordinal));
        Reject(xaml.Replace("x:Key=\"leaf\" x:Shared=\"False\"", "x:Key=\"leaf\"", StringComparison.Ordinal));
        Reject(xaml.Replace("<d:DrawingButton x:Key=\"leaf\" x:Shared=\"False\" content=\"Leaf\" />", "", StringComparison.Ordinal)
            .Replace("</d:DrawingPanel.Resources>", "<d:DrawingButton x:Key=\"leaf\" x:Shared=\"False\" content=\"Late\" /></d:DrawingPanel.Resources>", StringComparison.Ordinal));
        var borrowedContent = xaml.Replace("<d:DrawingContentControl.Content>{StaticResource leaf}</d:DrawingContentControl.Content>",
                "<d:DrawingContentControl.Content>{BorrowedObject external}</d:DrawingContentControl.Content>",
                StringComparison.Ordinal);
        var borrowedCollection = xaml.Replace("<d:DrawingContentControl.Decorations>{StaticResource leaf}</d:DrawingContentControl.Decorations>",
                "<d:DrawingContentControl.Decorations>{BorrowedObject external}</d:DrawingContentControl.Decorations>",
                StringComparison.Ordinal);
        var borrowedProperty = xaml.Replace("<d:DrawingScrollViewer.Items>{StaticResource items}</d:DrawingScrollViewer.Items>",
                "<d:DrawingScrollViewer.Items>{BorrowedObject external}</d:DrawingScrollViewer.Items>",
                StringComparison.Ordinal);
        foreach (var (changed, type) in new[]
        {
            (borrowedContent, "global::MicroSugar.Mxui.DrawControls.DrawingButton"),
            (borrowedCollection, "global::MicroSugar.Mxui.DrawControls.DrawingButton"),
            (borrowedProperty, "global::MicroSugar.Mxui.DrawControls.DrawingVirtualizingItemsControl")
        })
        {
            var result = DrawingXamlTemplateCompiler.Compile(changed, "Generated", "Factory", objects, Properties,
                borrowedObjects: new Dictionary<string, DrawingXamlBorrowedObjectSymbol>
                {
                    ["external"] = new(type)
                });
            Assert.AreEqual(2, result.Split("= provide_external(typedOwner)", StringSplitOptions.None).Length - 1);
            Assert.IsFalse(result.Contains("var borrowed_external =", StringComparison.Ordinal));
        }
        Reject(borrowedContent,
            new Dictionary<string, DrawingXamlBorrowedObjectSymbol>
            {
                ["unused"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton")
            });
    }

    [TestMethod]
    public void RejectsUnsupportedOrAmbiguousTemplateSyntax()
    {
        void Fails(string xaml) => Assert.ThrowsExactly<FormatException>(() =>
            DrawingXamlTemplateCompiler.Compile(xaml, "Generated", "Factory", Objects, Properties));
        const string start = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" TargetType=\"DrawingContentControl\">";
        Fails(start + "<d:DrawingPanel/><d:DrawingPanel/></ControlTemplate>");
        Fails(start + "<d:Unknown/></ControlTemplate>");
        Fails(start + "<d:DrawingButton><d:DrawingButton/></d:DrawingButton></ControlTemplate>");
        Fails(start + "<d:DrawingButton width=\"{Binding Width}\"/></ControlTemplate>");
        Fails(start + "<d:DrawingButton width=\"{TemplateBinding missing}\"/></ControlTemplate>");
        Fails(start + "<d:DrawingButton width=\"{TemplateBinding content}\"/></ControlTemplate>"); // text has no implicit number form
        Fails(start + "<d:DrawingButton missing=\"1\"/></ControlTemplate>");
        Fails(start + "<d:DrawingButton width=\"abc\"/></ControlTemplate>");
        Fails(start + "<d:DrawingButton width=\"1\"><d:DrawingButton.width>2</d:DrawingButton.width></d:DrawingButton></ControlTemplate>");
        Fails(start + "<d:DrawingButton><d:DrawingButton.width><d:DrawingButton/></d:DrawingButton.width></d:DrawingButton></ControlTemplate>");
        Fails(start + "<d:DrawingButton><d:Smoke.Tag>2</d:Smoke.Tag></d:DrawingButton></ControlTemplate>");
        Fails(start + "<d:DrawingPanel>text</d:DrawingPanel></ControlTemplate>");
        Fails(start + "<d:DrawingPanel><d:DrawingContentPresenter/><d:DrawingContentPresenter/></d:DrawingPanel></ControlTemplate>");
        Fails(start + "<d:DrawingButton/><d:DrawingButton/></ControlTemplate>");
        Fails("<!DOCTYPE ControlTemplate [<!ENTITY x SYSTEM 'file:///secret'>]>" +
            start + "<d:DrawingButton/></ControlTemplate>");

        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            start + "<d:DrawingPanel Smoke.Tag=\"1\"/></ControlTemplate>",
            "Generated", "Factory", Objects, Properties, Attached));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTemplateCompiler.Compile(
            start + "<d:DrawingButton Smoke.Tag=\"1\"><d:Smoke.Tag>2</d:Smoke.Tag></d:DrawingButton></ControlTemplate>",
            "Generated", "Factory", Objects, Properties, Attached));
        const string resourceStart = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"DrawingContentControl\">";
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(resourceStart + "<d:DrawingButton content=\"{StaticResource missing}\"/></ControlTemplate>",
            "Generated", "Factory", Objects, Properties), "context.SetResource");
        Fails(resourceStart + "<d:DrawingButton content=\"{DynamicResource }\"/></ControlTemplate>");
        StringAssert.Contains(DrawingXamlTemplateCompiler.Compile(resourceStart + "<d:DrawingButton content=\"{DynamicResource two keys}\"/></ControlTemplate>",
            "Generated", "Factory", Objects, Properties), "\"two keys\"");
        Fails(resourceStart + "<d:DrawingPanel><d:DrawingPanel.Resources><x:Double x:Key=\"size\">3</x:Double></d:DrawingPanel.Resources><d:DrawingButton content=\"{StaticResource size}\"/></d:DrawingPanel></ControlTemplate>");
        Fails(resourceStart + "<d:DrawingPanel><d:DrawingPanel.Resources><x:Double x:Key=\"size\">3</x:Double></d:DrawingPanel.Resources><d:DrawingButton content=\"{DynamicResource size}\"/></d:DrawingPanel></ControlTemplate>");
        Fails(resourceStart + "<d:DrawingPanel><d:DrawingPanel.Resources><x:String x:Key=\"name\">A</x:String><x:String x:Key=\"name\">B</x:String></d:DrawingPanel.Resources></d:DrawingPanel></ControlTemplate>");
        Fails(resourceStart + "<d:DrawingPanel><d:DrawingPanel.Resources><d:DrawingPanel x:Key=\"panel\"><d:DrawingPanel.width><d:DrawingButton/></d:DrawingPanel.width></d:DrawingPanel></d:DrawingPanel.Resources></d:DrawingPanel></ControlTemplate>");
        Fails(resourceStart + "<d:DrawingPanel><d:DrawingPanel.Resources><d:DrawingButton x:Key=\"action\"/></d:DrawingPanel.Resources><d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl><d:DrawingContentControl><d:DrawingContentControl.Content>{StaticResource action}</d:DrawingContentControl.Content></d:DrawingContentControl></d:DrawingPanel></ControlTemplate>");
    }
}
