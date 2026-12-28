using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>[DrawingTemplatePart(Alias = ...)] lets conventional part names compile unchanged: template x:Name values
/// and /template/ #name selectors are rewritten to the Mxui part name at build time (no runtime mapping).</summary>
[TestClass]
public class TemplatePartAliasContractTests
{
    private const string Header = """
        <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ControlTheme x:Key="{x:Type d:DrawingScrollBar}" TargetType="{x:Type d:DrawingScrollBar}">
            <Setter Property="Template">
              <ControlTemplate>
                <d:DrawingGrid>
        """;
    private const string Footer = """
                </d:DrawingGrid>
              </ControlTemplate>
            </Setter>
            <Style Selector="^ /template/ d|DrawingRepeatButton#PART_LineUpButton"><Setter Property="IsVisible" Value="False" /></Style>
          </ControlTheme>
        </ResourceDictionary>
        """;

    [TestMethod]
    public void AliasPartNamesCompileToMxuiPartNames()
    {
        var result = Compile(Header + """
                  <d:DrawingRepeatButton x:Name="PART_LineUpButton" />
                  <d:DrawingRepeatButton x:Name="PART_LineDownButton" />
            """ + Footer);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "\"PART_DecreaseButton\"");
        StringAssert.Contains(result.Generated, "\"PART_IncreaseButton\"");
        Assert.IsFalse(result.Generated.Contains("PART_LineUpButton", StringComparison.Ordinal), string.Join("\n",
            result.Generated.Split('\n').Where(line => line.Contains("PART_LineUpButton", StringComparison.Ordinal))));
        Assert.IsFalse(result.Generated.Contains("PART_LineDownButton", StringComparison.Ordinal), "Aliases must not reach generated code.");
    }

    [TestMethod]
    public void NamingBothAliasAndMxuiPartIsADuplicate()
    {
        var result = Compile(Header + """
                  <d:DrawingRepeatButton x:Name="PART_LineUpButton" />
                  <d:DrawingRepeatButton x:Name="PART_DecreaseButton" />
            """ + Footer);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "PART_DecreaseButton");
    }

    [TestMethod]
    public void DeclaredAliasesAreUniqueAndDistinctFromMxuiNames()
    {
        var problems = new List<string>();
        foreach (var type in typeof(DrawingButton).Assembly.GetTypes())
        {
            var parts = type.GetCustomAttributes(typeof(DrawingTemplatePartAttribute), false).Cast<DrawingTemplatePartAttribute>().ToArray();
            var names = parts.Select(part => part.Name).ToHashSet(StringComparer.Ordinal);
            var aliases = new HashSet<string>(StringComparer.Ordinal);
            foreach (var alias in parts.Select(part => part.Alias).OfType<string>())
                if (!alias.StartsWith("PART_", StringComparison.Ordinal) || names.Contains(alias) || !aliases.Add(alias))
                    problems.Add($"{type.Name}: invalid alias {alias}");
        }
        Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
    }

    internal static (int Code, string Generated, string Errors) Compile(string xaml)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-part-alias-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(TemplatePartAliasContractTests).Assembly.Location)
                .Concat([typeof(DrawingButton).Assembly.Location, typeof(BindableObject).Assembly.Location,
                    typeof(MicroSugar.Mxui.Rendering.Hosting.DrawingContentView).Assembly.Location])
                .Distinct();
            var source = Path.Combine(root, "Empty.cs");
            File.WriteAllText(source, "namespace Example;");
            var context = Path.Combine(root, "types.txt");
            File.WriteAllLines(context, references.Select(path => "R|" + path).Append("S|" + source));
            return BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: context);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
