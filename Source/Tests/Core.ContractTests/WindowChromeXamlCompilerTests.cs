using MicroSugar.Mxui.Drawing.Css.Compiler;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowChromeXamlCompilerTests
{
    [TestMethod]
    public void OwnedTemplateContentUsesInstanceScopedAncestorBindings()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.Content, ["Foreground", "Content"])
                { ContentPropertyField = "global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty" },
            ["DrawingPathShape"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPathShape", DrawingXamlContentKind.None, ["Stroke"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["Foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ForegroundProperty", DrawingCssValueKind.Brush),
            ["Content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty", DrawingCssValueKind.Object),
            ["Stroke"] = new("global::MicroSugar.Mxui.DrawControls.DrawingShape.StrokeProperty", DrawingCssValueKind.Brush)
        };
        const string source = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="DrawingButton">
              <d:DrawingButton>
                <d:DrawingPathShape Stroke="{Binding Foreground, RelativeSource={RelativeSource FindAncestor, AncestorType=DrawingButton}}" />
              </d:DrawingButton>
            </ControlTemplate>
            """;
        var generated = DrawingXamlTemplateCompiler.Compile(source, "Generated", "CaptionTemplate", objects, properties);
        StringAssert.Contains(generated, "context.BindSource(owned0");
        StringAssert.Contains(generated, "DrawingShape.StrokeProperty");
        Assert.IsFalse(generated.Contains("Reflection", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TitleBarContentIsAnIndependentStaticallyConstructedSlot()
    {
        var native = new Dictionary<string, NativeXamlObjectSymbol>
        {
            ["Window"] = new("global::MicroSugar.Mxui.Window", NativeXamlContentKind.Content, new Dictionary<string, DrawingCssValueKind>()),
            ["DrawingContentView"] = new("global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView", NativeXamlContentKind.DrawingContent, new Dictionary<string, DrawingCssValueKind>()),
            ["Button"] = new("global::MicroSugar.Mxui.Button", NativeXamlContentKind.None, new Dictionary<string, DrawingCssValueKind>())
        };
        var drawing = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, [])
        };
        const string xaml = """
            <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing">
              <Window.TitleBarContent><DrawingContentView><d:DrawingScene><d:DrawingButton/></d:DrawingScene></DrawingContentView></Window.TitleBarContent>
              <DrawingContentView><d:DrawingScene><d:DrawingButton/></d:DrawingScene></DrawingContentView>
            </Window>
            """;
        string Compile(string source) => MixedXamlCompiler.Compile(source, "Generated", "ChromeWindow", native, drawing, new Dictionary<string, DrawingCssPropertySymbol>());
        var generated = Compile(xaml);
        StringAssert.Contains(generated, "this.TitleBarContent ="); StringAssert.Contains(generated, "this.Content =");
        Assert.IsFalse(generated.Contains("Reflection", StringComparison.Ordinal));
        Assert.ThrowsExactly<FormatException>(() => Compile(xaml.Replace("</Window>", "<Window.TitleBarContent><Button/></Window.TitleBarContent></Window>", StringComparison.Ordinal)));
        Assert.ThrowsExactly<FormatException>(() => Compile(xaml.Replace("<Window.TitleBarContent>", "<Window.TitleBarContent><Button/>", StringComparison.Ordinal)));
    }
}
