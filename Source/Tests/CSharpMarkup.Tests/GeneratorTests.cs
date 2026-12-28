using MicroSugar.Mxui;
using MicroSugar.Mxui.CSharpMarkup;
using MicroSugar.Mxui.CSharpMarkup.Generator;
using MicroSugar.Mxui.DrawControls;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace MarkupProbe;
[TestClass]
public sealed class GeneratorTests
{
    private static GeneratorDriverRunResult Run(string attributes, out Compilation output, string additional = "")
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(UI).Assembly.Location, typeof(DrawingElement).Assembly.Location, typeof(BindableObject).Assembly.Location, typeof(MicroSugar.Mxui.Rendering.IRenderSurfaceHost).Assembly.Location })
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var source = "using MicroSugar.Mxui.CSharpMarkup; " + attributes + """ namespace Customer { public sealed class TestControl : MicroSugar.Mxui.DrawControls.DrawingButton { public double Progress { get; set; } public string ReadOnly => "read"; } }""" + additional;
        var compilation = CSharpCompilation.Create("Customer.Controls", new[] { CSharpSyntaxTree.ParseText(source) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MarkupGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out output, out _);
        return driver.GetRunResult();
    }
    [TestMethod] public void CustomerGetsDirectSettersAndNoRuntimeReflection()
    {
        var result = Run("[assembly: GenerateMarkup(typeof(Customer.TestControl))]", out var output);
        Assert.IsEmpty(result.Diagnostics); Assert.IsEmpty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray());
        var text = result.GeneratedTrees.Single().GetText().ToString();
        StringAssert.Contains(text, "class CustomUI"); StringAssert.Contains(text, "control.@Progress = value");
        StringAssert.Contains(text, "control.@Content = value"); Assert.IsFalse(text.Contains("ReadOnly("));
        Assert.IsFalse(text.Contains("Reflection")); Assert.IsFalse(text.Contains("Activator"));
        var again = Run("[assembly: GenerateMarkup(typeof(Customer.TestControl))]", out _);
        Assert.AreEqual(text, again.GeneratedTrees.Single().GetText().ToString());
    }
    [TestMethod] public void AssemblyScanSkipsOpenGenericControls()
    {
        var result = Run("[assembly: GenerateMarkupAssembly(typeof(Customer.TestControl))]", out var output,
            "namespace Customer { public class Generic<T> : MicroSugar.Mxui.DrawControls.DrawingButton { public T? Item { get; set; } } }");
        Assert.IsEmpty(result.Diagnostics); Assert.IsEmpty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray());
        Assert.IsFalse(result.GeneratedTrees.Single().GetText().ToString().Contains("Customer.Generic"));
    }
    [TestMethod] public void InvalidIdentifiersAreActionableDiagnostics()
    {
        var result = Run("""[assembly: GenerateMarkup(typeof(Customer.TestControl), ClassName = "not a class")]""", out _);
        Assert.IsTrue(result.Diagnostics.Any(d => d.Id == "MXUIM001"));
    }
}
