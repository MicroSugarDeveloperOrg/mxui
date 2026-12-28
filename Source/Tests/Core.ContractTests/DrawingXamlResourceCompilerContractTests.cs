using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlResourceCompilerContractTests
{
    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, Array.Empty<string>())
        };

    private static readonly IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol> Factories =
        new Dictionary<string, DrawingXamlFactoryResourceSymbol>
        {
            ["ButtonTheme"] = new("global::MicroSugar.Mxui.DrawControls.DrawingControlTheme",
                "global::Example.ButtonTheme.Create")
        };

    [TestMethod]
    public void StandaloneDictionaryCompilesBrushesVariantsAndTypeKeyedFactories()
    {
        var generated = DrawingXamlResourceCompiler.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources"
                                xmlns:d="urn:mxui:drawing"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <d:FactoryResource x:Key="{x:Type DrawingButton}" Factory="ButtonTheme" />
              <d:Brush x:Key="accent">#1677ff</d:Brush>
              <ThemeDictionary Variant="Dark"><d:Brush x:Key="accent">#1668dc</d:Brush></ThemeDictionary>
            </ResourceDictionary>
            """, "Example", "Resources", Objects, Factories);

        StringAssert.Contains(generated, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton)");
        StringAssert.Contains(generated, "global::Example.ButtonTheme.Create");
        StringAssert.Contains(generated, "resources.ThemeDictionaries.Add(\"Dark\", theme0)");
        StringAssert.Contains(generated, "resources.Add(\"accent\"");
    }

    [TestMethod]
    public void DuplicateKeysVariantsAndUnsupportedEntriesFailAtBuildTime()
    {
        static void Fails(string content)
            => Assert.ThrowsExactly<FormatException>(() => DrawingXamlResourceCompiler.Compile(
                "<ResourceDictionary xmlns=\"urn:mxui:drawing-resources\" " +
                "xmlns:d=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
                content + "</ResourceDictionary>", "Example", "Resources", Objects, Factories));

        Fails("<d:Brush x:Key=\"a\">Red</d:Brush><d:Brush x:Key=\"a\">Blue</d:Brush>");
        Fails("<ThemeDictionary Variant=\"Dark\"/><ThemeDictionary Variant=\"Dark\"/>");
        Fails("<d:FactoryResource x:Key=\"{x:Type DrawingButton}\" Factory=\"Missing\"/>");
        Fails("<d:Brush x:Key=\"accent\">{DynamicResource other}</d:Brush>");
        Fails("<Unknown x:Key=\"accent\" />");
    }
}
