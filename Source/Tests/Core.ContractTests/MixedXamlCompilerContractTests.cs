using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Markup;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: XmlnsDefinition("urn:contract:native", "MicroSugar.Mxui")]
[assembly: XmlnsDefinition("urn:contract:drawing", "MicroSugar.Mxui.DrawControls")]

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class MixedXamlCompilerContractTests
{
    private static string CompilePointer(string gesture) => MixedXamlCompiler.Compile($$"""
        <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing">
          <DrawingContentView><d:DrawingScene><d:DrawingButton>
            <d:DrawingButton.InputBindings>
              <d:KeyBinding Gesture="Ctrl+K"/>
              <d:PointerBinding Gesture="{{gesture}}" Command="{StaticResource Run}" IsEnabled="True"/>
            </d:DrawingButton.InputBindings>
          </d:DrawingButton></d:DrawingScene></DrawingContentView>
        </Window>
        """, "Contract", "Commands", Native, Drawing, new Dictionary<string, DrawingCssPropertySymbol>());

    [TestMethod]
    public void DrawingPointerDeclarationPreservesOrderAndChecksModifiers()
    {
        var code = CompilePointer("Mod+LeftDoubleClick");
        StringAssert.Contains(code, "PointerGesture.Parse");
        StringAssert.Contains(code, "ResolveStatic");
        Assert.IsTrue(code.IndexOf("Input.KeyBinding()", StringComparison.Ordinal) >= 0 &&
            code.IndexOf("Input.KeyBinding()", StringComparison.Ordinal) < code.IndexOf("Input.PointerBinding()", StringComparison.Ordinal));
        foreach (var bad in new[] { "LeftDrag", "Any+Ctrl+Wheel", "Primary+Cmd+LeftClick", "Shift+Shift+RightClick" })
            Assert.ThrowsExactly<FormatException>(() => CompilePointer(bad));
    }

    [TestMethod]
    public void NativePointerDeclarationIsRejected()
    {
        Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:i="using:MicroSugar.Mxui.Input">
              <Window.InputBindings><i:PointerBinding Gesture="LeftClick"/></Window.InputBindings>
            </Window>
            """, "Contract", "Commands", Native, Drawing, new Dictionary<string, DrawingCssPropertySymbol>()));
    }

    [TestMethod]
    public void NativeInputBindingsGenerateStaticDeclarationsAndResolveResourcesAfterAncestryIsBuilt()
    {
        var generated = MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:i="using:MicroSugar.Mxui.Input" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Window.InputBindings><i:KeyBinding Gesture="Ctrl+K" Command="{x:Null}" /></Window.InputBindings>
              <Stack>
                <Stack.InputBindings><i:KeyBinding Gesture="Ctrl+Shift+F6" Command="{StaticResource Run}" CommandParameter="nested" /></Stack.InputBindings>
                <Button Content="Native" />
              </Stack>
            </Window>
            """, "Contract", "Commands", Native, Drawing, new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(generated, "this.InputBindings.Add(");
        StringAssert.Contains(generated, "node0.InputBindings.Add(");
        StringAssert.Contains(generated, "node0.FindResource(\"Run\")");
        Assert.IsTrue(generated.IndexOf("this.Content = node0;", StringComparison.Ordinal) <
            generated.IndexOf("node0.FindResource(\"Run\")", StringComparison.Ordinal));
        Assert.IsFalse(generated.Contains("Reflection", StringComparison.Ordinal));
    }

    [TestMethod]
    public void NativeInputBindingsRejectDrawingContextBindingWithUsefulDiagnostic()
    {
        var error = Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:i="using:MicroSugar.Mxui.Input">
              <Window.InputBindings><i:KeyBinding Gesture="Ctrl+K" Command="{Binding Run}" /></Window.InputBindings>
            </Window>
            """, "Contract", "Commands", Native, Drawing, new Dictionary<string, DrawingCssPropertySymbol>()));
        StringAssert.Contains(error.Message, "explicit-source TypedBinding");
    }

    [TestMethod]
    public void NativeInputBindingDuplicatesAndInvalidGesturesAreBuildErrors()
    {
        foreach (var sections in new[]
        {
            "<Window.InputBindings/><Window.InputBindings/>",
            "<Window.InputBindings><i:KeyBinding Gesture='Ctrl+Ctrl+K'/></Window.InputBindings>"
        })
            Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile(
                "<Window xmlns='urn:mxui:native' xmlns:i='using:MicroSugar.Mxui.Input'>" + sections + "</Window>",
                "Contract", "Commands", Native, Drawing, new Dictionary<string, DrawingCssPropertySymbol>()));
    }
    private static readonly IReadOnlyDictionary<string, NativeXamlObjectSymbol> Native =
        new Dictionary<string, NativeXamlObjectSymbol>
        {
            ["Window"] = new("global::MicroSugar.Mxui.Window", NativeXamlContentKind.Content,
                new Dictionary<string, DrawingCssValueKind> { ["Title"] = DrawingCssValueKind.String }),
            ["UserControl"] = new("global::MicroSugar.Mxui.UserControl", NativeXamlContentKind.Content,
                new Dictionary<string, DrawingCssValueKind>()),
            ["Stack"] = new("global::MicroSugar.Mxui.Stack", NativeXamlContentKind.Children,
                new Dictionary<string, DrawingCssValueKind>()),
            ["DrawingContentView"] = new("global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView",
                NativeXamlContentKind.DrawingContent, new Dictionary<string, DrawingCssValueKind>()),
            ["Button"] = new("global::MicroSugar.Mxui.Button", NativeXamlContentKind.None,
                new Dictionary<string, DrawingCssValueKind> { ["Content"] = DrawingCssValueKind.String })
        };
    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Drawing =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingScene"] = new("global::MicroSugar.Mxui.DrawControls.DrawingScene", DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, [])
        };

    [TestMethod]
    public void WindowAndUserControlFactoriesOwnMixedChildren()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleWindow();
        Assert.AreSame(window.Shell, window.Content);
        CollectionAssert.Contains(window.Shell.Children.ToArray(), window.MarkupDrawingView);
        Assert.AreSame(window.MarkupScene, window.MarkupDrawingView.Content);
        Assert.IsInstanceOfType<DrawingButton>(window.MarkupScene.Children[0]);
        var editorView = window.Shell.Children.OfType<DrawingContentView>().Single(view => ReferenceEquals(view.Content, window.MarkupEditorScene));
        Assert.AreSame(window.MarkupEditorScene, editorView.Content);
        var editor = (DrawingTextBox)window.MarkupEditorScene.Children[0];
        Assert.IsInstanceOfType<DrawingTextBoxPresenter>(editor.TemplateRoot);
        var editorVisual = (DrawingTextBoxPresenter)editor.TemplateRoot!;
        Assert.AreEqual(editor.Background, editorVisual.Background);
        editor.Background = Brushes.Gold;
        Assert.AreEqual(Brushes.Gold, editorVisual.Background);
        window.MarkupEditorScene.Arrange(new Rect(0, 0, 640, 44));
        window.MarkupEditorScene.OnGotFocus(EventArgs.Empty);
        window.MarkupEditorScene.OnTextInput(new TextInputEventArgs("中文"));
        Assert.AreEqual("中文", editor.Text);
        var drawingPageView = window.Shell.Children.OfType<DrawingContentView>().Single(view =>
            view.Content is DrawingScene candidate && candidate.Children.OfType<RenderSampleDrawingUserControl>().Any());
        var drawingPageScene = drawingPageView.Content as DrawingScene
            ?? throw new AssertFailedException("The third host must contain a DrawingScene.");
        Assert.IsInstanceOfType<RenderSampleDrawingUserControl>(drawingPageScene.Children[0]);
        window.MarkupScene.Arrange(new Rect(0, 0, 640, 64));
        Assert.AreEqual(new Rect(200, 16, 240, 32), window.MarkupScene.Children[0].LayoutRect, "A fixed-size Stretch button is centred (WPF, C85).");
        var button = (DrawingButton)window.MarkupScene.Children[0];
        Assert.IsInstanceOfType<DrawingButtonPresenter>(button.TemplateRoot);
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 22, 119, 255)), button.Background);
        Assert.AreEqual(new SolidColorBrush(Colors.White), button.Foreground);
        Assert.AreEqual(new SolidColorBrush(Colors.Gold), button.FocusIndicatorBrush);
        using var control = new RenderSampleUserControl();
        Assert.AreSame(control.ContentStack, control.Content);
        Assert.AreSame(control.NativeMarkupButton, control.ContentStack.Children[0]);
        Assert.AreEqual(2, control.ContentStack.Children.Count);
        Assert.IsInstanceOfType<DrawingButton>(control.UserControlDrawingScene.Children[0]);
        var nativePageButton = (DrawingButton)control.UserControlDrawingScene.Children[0];
        Assert.IsInstanceOfType<DrawingButtonPresenter>(nativePageButton.TemplateRoot);
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 217, 237, 255)), nativePageButton.Background);
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 23, 54, 93)), nativePageButton.Foreground);
        using var drawingPage = new RenderSampleDrawingUserControl();
        Assert.AreSame(drawingPage.PageButton, drawingPage.Children[0]);
        Assert.IsInstanceOfType<DrawingButtonPresenter>(drawingPage.PageButton.TemplateRoot);
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 22, 119, 255)), drawingPage.PageButton.Background);
        Assert.AreEqual(new SolidColorBrush(Colors.White), drawingPage.PageButton.Foreground);
        drawingPage.Measure(640, 80);
        Assert.AreEqual(new Size(240, 32), drawingPage.DesiredSize);
        drawingPage.Arrange(new Rect(0, 0, 640, 80));
        Assert.AreEqual(new Rect(200, 24, 240, 32), drawingPage.PageButton.LayoutRect,
            "A generated page needs no code-behind layout forwarding to arrange its declared root (centred, WPF C85).");
        drawingPage.Dispose();
        Assert.IsTrue(drawingPage.PageButton.IsDisposed);
        window.Dispose();
        Assert.IsTrue(window.MarkupScene.IsDisposed);
    }

    [TestMethod]
    public void CompilerAcceptsNativeAndDrawingBoundary()
    {
        var generated = MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing" Title="Demo">
              <Stack><Button Content="Native"/><DrawingContentView><d:DrawingScene><d:DrawingButton/></d:DrawingScene></DrawingContentView></Stack>
            </Window>
            """, "Generated", "DemoWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>(), pageCssClassName: "DemoWindow_PageStyle");
        StringAssert.Contains(generated, "class DemoWindow : global::MicroSugar.Mxui.Window");
        StringAssert.Contains(generated, "private void InitializeModule()");
        Assert.IsFalse(generated.Contains("public DemoWindow()", StringComparison.Ordinal));
        StringAssert.Contains(generated, "DemoWindow_PageStyle.Create().AttachScope(");
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView");
        StringAssert.Contains(generated, "class DemoWindow_DrawingScene");
        StringAssert.Contains(generated, ".SizeChanged +=");
    }

    [TestMethod]
    public void EmbeddedDrawingSceneAcceptsRegisteredThemeFactoryResources()
    {
        const string xaml = """
            <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingContentView>
                <d:DrawingScene>
                  <d:DrawingScene.Resources>
                    <d:FactoryResource x:Key="{x:Type DrawingButton}" Factory="ButtonTheme" />
                  </d:DrawingScene.Resources>
                  <d:DrawingButton />
                </d:DrawingScene>
              </DrawingContentView>
            </Window>
            """;
        var factories = new Dictionary<string, DrawingXamlFactoryResourceSymbol>
        {
            ["ButtonTheme"] = new("global::MicroSugar.Mxui.DrawControls.DrawingControlTheme",
                "global::Generated.ButtonTheme.Create")
        };
        var generated = MixedXamlCompiler.Compile(xaml, "Generated", "ThemeWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>(), resourceFactories: factories);
        StringAssert.Contains(generated, "AddGeneratedSharedResource");
        StringAssert.Contains(generated, "global::Generated.ButtonTheme.Create");
        Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile(xaml, "Generated", "ThemeWindow",
            Native, Drawing, new Dictionary<string, DrawingCssPropertySymbol>()));
    }

    [TestMethod]
    public void CompilerRejectsCrossingNativeDrawingBoundary()
    {
        var cssWithoutDrawing = Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <UserControl xmlns="urn:mxui:native"><Button Content="Native"/></UserControl>
            """, "Generated", "InvalidPage", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>(), pageCssClassName: "InvalidPage_PageStyle"));
        StringAssert.Contains(cssWithoutDrawing.Message, "native controls have no CSS style system");
        Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing">
              <Stack><d:DrawingButton/></Stack>
            </Window>
            """, "Generated", "InvalidWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>()));
        Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing">
              <d:DrawingScene><d:DrawingButton/></d:DrawingScene>
            </Window>
            """, "Generated", "InvalidWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>()));
        Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <Window xmlns="urn:mxui:native" xmlns:d="urn:mxui:drawing">
              <DrawingContentView><d:DrawingScene><Button/></d:DrawingScene></DrawingContentView>
            </Window>
            """, "Generated", "InvalidWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>()));
    }

    [TestMethod]
    public void UsingNamespacesResolveOnlyRegisteredTypes()
    {
        var generated = MixedXamlCompiler.Compile("""
            <Window xmlns="using:MicroSugar.Mxui"
                    xmlns:r="using:MicroSugar.Mxui.Rendering.Hosting"
                    xmlns:d="using:MicroSugar.Mxui.DrawControls">
              <r:DrawingContentView><d:DrawingScene><d:DrawingButton/></d:DrawingScene></r:DrawingContentView>
            </Window>
            """, "Generated", "UsingWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(generated, "new global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView");
        Assert.ThrowsExactly<FormatException>(() => MixedXamlCompiler.Compile("""
            <Window xmlns="using:Unregistered.Namespace" />
            """, "Generated", "InvalidWindow", Native, Drawing,
            new Dictionary<string, DrawingCssPropertySymbol>()));
    }

    [TestMethod]
    public void AssemblyXmlnsDefinitionsMapOnlyManifestAuthorizedTypes()
    {
        var definitions = XamlNamespaceMappings.ReadAssemblies([typeof(MixedXamlCompilerContractTests).Assembly.Location]);
        var native = XamlNamespaceMappings.Expand(Native, definitions, symbol => symbol.TypeName);
        var drawing = XamlNamespaceMappings.Expand(Drawing, definitions, symbol => symbol.TypeName);
        var generated = MixedXamlCompiler.Compile("""
            <Window xmlns="urn:contract:native" xmlns:r="using:MicroSugar.Mxui.Rendering.Hosting"
                    xmlns:d="urn:contract:drawing">
              <r:DrawingContentView><d:DrawingScene><d:DrawingButton/></d:DrawingScene></r:DrawingContentView>
            </Window>
            """, "Generated", "MappedWindow", native, drawing,
            new Dictionary<string, DrawingCssPropertySymbol>());
        StringAssert.Contains(generated, "class MappedWindow");
        Assert.IsFalse(drawing.ContainsKey("{urn:contract:drawing}UnknownControl"));
    }
}
