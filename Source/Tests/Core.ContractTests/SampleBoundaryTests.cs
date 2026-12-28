using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.SampleBoundary;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SampleBoundaryTests
{
    private static SampleBoundaryRules.Finding[] Analyze(string body)
    {
        var source = "using System; using System.IO; using MicroSugar.Mxui; using MicroSugar.Mxui.DrawControls; " + body;
        var tree = CSharpSyntaxTree.ParseText(source, path: "Sample.cs");
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat([typeof(DrawingButton).Assembly.Location, typeof(BindableObject).Assembly.Location]);
        var compilation = CSharpCompilation.Create("Sample", [tree], paths.Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(error => error.ToString())));
        return SampleBoundaryRules.Analyze(compilation, tree).ToArray();
    }
    [TestMethod]
    public void QualifiedAliasedAndWrappedBatchesFailAtTheActualCall()
    {
        var result = Analyze("using Batches = MicroSugar.Mxui.DrawControls.DrawingUpdates; static class Helpers { public static void Optimize(DrawingElement root) { using var lease = Batches.Begin(root); } }");
        Assert.AreEqual(1, result.Length); Assert.AreEqual("MXUISAMPLE001", result[0].Id);
        Assert.AreEqual(1, Analyze("static class Helpers { public static void X() { using var x = DrawingStyles.BeginUpdate(); } }").Length);
    }
    [TestMethod]
    [DataRow("using var page = new DrawingButton();")]
    [DataRow("var page = new DrawingButton(); using ((IDisposable)page) { }")]
    [DataRow("IDisposable page = new DrawingButton(); page.Dispose();")]
    [DataRow("DrawingButton page = new(); page?.Dispose();")]
    [DataRow("var page = new DrawingButton(); Action release = page.Dispose;")]
    [DataRow("var window = new Window(); window.Dispose();")]
    public void ManualUiDisposalIncludesUsingCastsNullConditionalsAndDelegates(string body)
    {
        Assert.IsTrue(Analyze("static class Helpers { public static void X() { " + body + " } }").Any(item => item.Id == "MXUISAMPLE002"));
    }
    [TestMethod]
    public void BusinessResourcesAndNormalUiConstructionRemainAllowed()
    {
        Assert.AreEqual(0, Analyze("static class Example { public static void X() { using var file = new MemoryStream(); var page = new DrawingStack(); page.Children.Add(new DrawingButton { Content = \"ready\" }); file.Dispose(); } }").Length);
    }
    [TestMethod]
    public void SelfInvalidationInCustomControlDiffersFromRefreshingAnExternalPage()
    {
        Assert.AreEqual(0, Analyze("sealed class Custom : DrawingElement { protected override void OnDraw(MicroSugar.Mxui.Rendering.IDrawingContext context) { base.OnDraw(context); } public void ChangeState() { InvalidateVisual(); } }").Length);
        Assert.AreEqual(1, Analyze("sealed class Page : DrawingStack { public void Optimize() { InvalidateMeasure(); } }").Length);
        var errors = Analyze("sealed class Wrapper : DrawingStack { public void RefreshPage(DrawingButton page) { page.InvalidateMeasure(); page.ApplyTemplate(); } }");
        Assert.AreEqual(2, errors.Length); Assert.IsTrue(errors.All(error => error.Id == "MXUISAMPLE003"));
    }
    [TestMethod]
    public void CommentAndStringSpellingsAreNotCalls()
    {
        Assert.AreEqual(0, Analyze("static class Example { public static void X() { var description = \"DrawingUpdates.Begin(root); page.Dispose();\"; /* page.BeginInit(); */ } }").Length);
    }
}
