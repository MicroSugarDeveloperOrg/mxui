using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class CommunityToolkitMvvmContractTests
{
    [DrawingDataGridColumns]
    public partial class GeneratedColumnsModel : ObservableObject
    {
        [ObservableProperty] public partial string Name { get; set; }
        [ObservableProperty] public partial int Count { get; set; }
    }
    [TestMethod]
    public void ToolkitPartialPropertiesAlsoComposeWithTheIndependentAutoColumnsGenerator()
    {
        Assert.IsTrue(DrawingDataGridColumnRegistry.TryCreate(typeof(GeneratedColumnsModel), out var columns));
        CollectionAssert.AreEqual(new[] { "Name", "Count" }, columns.Select(column => column.Header).ToArray());
        var model = new GeneratedColumnsModel { Name = "Generated", Count = 3 };
        Assert.AreEqual("Generated", columns[0].Binding!.Read(model));
        Assert.IsTrue(columns[0].Binding!.CanWrite);
    }
    [TestMethod]
    public void IndependentGeneratorConsumesAdditionalFilesConfigAndAssemblyNameWithoutStaleGeneratedFiles()
    {
        var directory = Directory.CreateTempSubdirectory("mxui-generator-").FullName;
        var source = Path.Combine(directory, "Marker.cs"); var payload = Path.Combine(directory, "payload.txt");
        var global = Path.Combine(directory, "settings.globalconfig"); var local = Path.Combine(directory, ".editorconfig");
        var generator = Path.Combine(directory, "IndependentGenerator.dll"); var context = Path.Combine(directory, "types.txt");
        try
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != GetType().Assembly.Location).Append(typeof(Compilation).Assembly.Location).Distinct().ToArray();
            const string code = """
                using Microsoft.CodeAnalysis;
                [Generator] public sealed class Independent : ISourceGenerator {
                    public void Initialize(GeneratorInitializationContext context) { }
                    public void Execute(GeneratorExecutionContext context) {
                        var file = context.AdditionalFiles[0];
                        context.AnalyzerConfigOptions.GlobalOptions.TryGetValue("build_property.GeneratedMember", out var prefix);
                        context.AnalyzerConfigOptions.GetOptions(file).TryGetValue("build_metadata.AdditionalFiles.Suffix", out var suffix);
                        var member = prefix + file.GetText().ToString().Trim() + suffix;
                        context.AddSource("Model.g.cs", "namespace " + context.Compilation.AssemblyName + " { public class Model { public string " + member + " { get; set; } = \"generated\"; } }");
                    }
                }
                """;
            var compilation = CSharpCompilation.Create("IndependentGenerator", [CSharpSyntaxTree.ParseText(code)],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var emitted = compilation.Emit(generator); Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            File.WriteAllText(source, "public class Marker { }"); File.WriteAllText(payload, "Payload");
            File.WriteAllText(global, "is_global = true\nbuild_property.GeneratedMember = From\n");
            File.WriteAllText(local, "root = true\n[payload.txt]\nbuild_metadata.AdditionalFiles.Suffix = Value\n");
            File.WriteAllLines(context, references.Append(typeof(DrawingTextBox).Assembly.Location).Select(path => "R|" + path)
                .Concat(["S|" + source, "A|" + generator, "T|" + payload, "C|" + global, "C|" + local, "B|IndependentModels", "L|preview"]));
            string Markup(string member) => "<DrawingTextBlock xmlns=\"http://www.microsugar.com/mxui\" xmlns:m=\"using:IndependentModels\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:DataType=\"m:Model\" Text=\"{Binding " + member + "}\" />";
            var initial = BuiltInCompilerMetadataContractTests.Compile(Markup("FromPayloadValue"), discoveryContext: context);
            Assert.AreEqual(0, initial.Code, initial.Errors);
            File.WriteAllText(payload, "Changed");
            var changed = BuiltInCompilerMetadataContractTests.Compile(Markup("FromChangedValue"), discoveryContext: context);
            Assert.AreEqual(0, changed.Code, changed.Errors);
            Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile(Markup("FromPayloadValue"), discoveryContext: context).Code);
            File.WriteAllText(global, "is_global = true\nbuild_property.GeneratedMember = Next\n");
            var configured = BuiltInCompilerMetadataContractTests.Compile(Markup("NextChangedValue"), discoveryContext: context);
            Assert.AreEqual(0, configured.Code, configured.Errors);
        }
        finally
        {
            foreach (var file in new[] { source, payload, global, local, generator, context }) File.Delete(file);
            Directory.Delete(directory);
        }
    }
    [TestMethod]
    public void MxamlDiscoveryRunsTheActualToolkitGeneratorForFieldsPartialPropertiesAndCommands()
    {
        var directory = Directory.CreateTempSubdirectory("mxui-toolkit-").FullName;
        var source = Path.Combine(directory, "Model.cs"); var context = Path.Combine(directory, "types.txt");
        try
        {
            File.WriteAllText(source, """
                using CommunityToolkit.Mvvm.ComponentModel;
                using CommunityToolkit.Mvvm.Input;
                namespace ToolkitProbe;
                public partial class Model : ObservableObject {
                    [ObservableProperty] private string name = "Initial";
                    [ObservableProperty] public partial string Caption { get; set; }
                    [RelayCommand] private void Rename(string name) => Name = name;
                    [RelayCommand] private async System.Threading.Tasks.Task ReloadAsync() { await System.Threading.Tasks.Task.Yield(); Caption = "Async"; }
                }
                """);
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != GetType().Assembly.Location)
                .Append(typeof(DrawingTextBox).Assembly.Location).Append(typeof(ObservableObject).Assembly.Location).Distinct();
            var lines = references.Select(path => "R|" + path).Append("S|" + source).Append("L|preview").ToArray();
            const string markup = """
                <DrawingStack xmlns="http://www.microsugar.com/mxui" xmlns:m="using:ToolkitProbe" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="m:Model">
                  <DrawingTextBox Text="{Binding Name, Mode=TwoWay}" />
                  <DrawingTextBlock Text="{Binding Caption}" />
                  <DrawingButton Command="{Binding RenameCommand}" CommandParameter="Renamed" />
                  <DrawingButton Command="{Binding ReloadCommand}" />
                </DrawingStack>
                """;
            File.WriteAllLines(context, lines);
            var missing = BuiltInCompilerMetadataContractTests.Compile(markup, discoveryContext: context);
            Assert.AreNotEqual(0, missing.Code, "A raw field is not a readable binding property.");
            var generator = Path.Combine(AppContext.BaseDirectory, "assets/CommunityToolkit.Mvvm.SourceGenerators.dll");
            Assert.IsTrue(File.Exists(generator));
            File.WriteAllLines(context, lines.Append("A|" + generator));
            var generated = BuiltInCompilerMetadataContractTests.Compile(markup, discoveryContext: context);
            Assert.AreEqual(0, generated.Code, generated.Errors);
            foreach (var name in new[] { ".Name", ".Caption", ".RenameCommand", ".ReloadCommand" }) StringAssert.Contains(generated.Generated, name);
            Assert.IsFalse(generated.Generated.Contains("GetProperty("), "The runtime binding must remain statically typed.");
        }
        finally { File.Delete(source); File.Delete(context); Directory.Delete(directory); }
    }

    [TestMethod]
    public async Task GeneratedPropertiesAndRelayCommandsUseNormalTwoWayBindingsAndCanExecute()
    {
        var model = new RenderSampleDataGridModel();
        using var first = new DrawingTextBox(); using var second = new DrawingTextBox();
        foreach (var editor in new[] { first, second }) editor.SetBinding(DrawingTextBox.TextProperty,
            new TypedBinding<RenderSampleDataGridModel, string>(model, m => m.DraftName, nameof(model.DraftName), BindingMode.TwoWay, (m, value) => m.DraftName = value));
        Assert.AreEqual(model.DraftName, first.Text);
        first.Text = "Generated TwoWay 中文";
        Assert.AreEqual(first.Text, model.DraftName); Assert.AreEqual(first.Text, second.Text);
        model.AppendDraftCommand.Execute(" + parameter");
        Assert.AreEqual("Generated TwoWay 中文 + parameter", first.Text);
        var changes = 0; model.RenameFirstCommand.CanExecuteChanged += (_, _) => changes++;
        model.RenameFirstCommand.Execute(null);
        Assert.AreEqual(model.DraftName, ((RenderSampleDataGridRowModel)model.Rows[0]!).Name);
        second.Text = ""; Assert.IsFalse(model.RenameFirstCommand.CanExecute(null)); Assert.IsTrue(changes > 0);
        await model.ResetDraftCommand.ExecuteAsync(null);
        Assert.AreEqual("Toolkit async 中文", first.Text); Assert.AreEqual(first.Text, second.Text);
        Assert.IsTrue(model.RenameFirstCommand.CanExecute(null));
        var replacement = new object[] { new RenderSampleDataGridRowModel { Id = 1, Name = "Replacement" } };
        using var grid = new DrawingDataGrid();
        grid.SetBinding(DrawingDataGrid.ItemsSourceProperty, new TypedBinding<RenderSampleDataGridModel, System.Collections.IEnumerable>(model, m => m.Items, nameof(model.Items)));
        model.Items = replacement; Assert.AreSame(replacement, grid.ItemsSource);
    }
}
