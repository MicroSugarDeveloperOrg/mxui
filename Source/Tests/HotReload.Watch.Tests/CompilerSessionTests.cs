using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.HotReload.Watch;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadWatch.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CompilerSessionTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class Files : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui-watch-session-" + Guid.NewGuid().ToString("N"));
        public string PathOf(string file) => Path.Combine(Root, file);
        public Files() => Directory.CreateDirectory(Root);
        public void Dispose() => Directory.Delete(Root, true);
        public string Write(string name, string value) { var path = PathOf(name); File.WriteAllText(path, value); return path; }
        public string Context(string source)
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(DrawingControl).Assembly.Location).Distinct();
            return Write("types.txt", "V|1\n" + string.Join('\n', references.Select(path => "R|" + path)) + "\nS|" + source);
        }
        public string Batch(params string[] records) => Write("batch.txt", "V|1\n" + string.Join('\n', records));
    }
    private const string Symbols = """
        {"types":{"DrawingButton":"global::MicroSugar.Mxui.DrawControls.DrawingButton"},
         "properties":{"width":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty","kind":"Double"}}}
        """;

    [TestMethod]
    public void SnapshotIgnoresDuplicateAndTimestampOnlySavesAndDetectsSameLengthEdits()
    {
        using var files = new Files();
        var source = files.Write("page.mxaml", "red");
        var before = MarkupInputSnapshot.Read([source]);
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(1));
        CollectionAssert.AreEqual(Array.Empty<string>(), MarkupInputSnapshot.Read([source]).ChangesSince(before));
        File.WriteAllText(source, "tan");
        CollectionAssert.AreEqual(new[] { source }, MarkupInputSnapshot.Read([source]).ChangesSince(before));
        var latest = MarkupInputSnapshot.Read([source]);
        CollectionAssert.AreEqual(Array.Empty<string>(), MarkupInputSnapshot.Read([source]).ChangesSince(latest));
        File.Delete(source);
        CollectionAssert.AreEqual(new[] { source }, MarkupInputSnapshot.Read([source]).ChangesSince(latest));
        File.WriteAllText(source, "tan");
        CollectionAssert.AreEqual(Array.Empty<string>(), MarkupInputSnapshot.Read([source]).ChangesSince(latest));
    }

    [TestMethod]
    public void CssEditDoesNotRewriteUnrelatedOrUnchangedFactories()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var symbols = files.Write("symbols.json", Symbols);
        var first = files.Write("a.mxcss", "DrawingButton { width: 40; }");
        var second = files.Write("b.mxcss", "DrawingButton { width: 50; }");
        var a = files.PathOf("a.g.cs"); var b = files.PathOf("b.g.cs");
        var batch = files.Batch($"S|{first}|{symbols}|{a}|Example|A|", $"S|{second}|{symbols}|{b}|Example|B|");
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        var old = DateTime.UtcNow.AddHours(-1); File.SetLastWriteTimeUtc(a, old); File.SetLastWriteTimeUtc(b, old);
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        Assert.AreEqual(old, File.GetLastWriteTimeUtc(a)); Assert.AreEqual(old, File.GetLastWriteTimeUtc(b));
        File.WriteAllText(first, "DrawingButton { width: 60; }");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [first]));
        StringAssert.Contains(File.ReadAllText(a), "60d"); Assert.AreEqual(old, File.GetLastWriteTimeUtc(b));
        // Normal builds keep their timestamp refresh semantics.
        Assert.AreEqual(0, DrawingCompilerDriver.Run(["--batch", batch]));
        Assert.IsTrue(File.GetLastWriteTimeUtc(b) > old);
    }

    [TestMethod]
    public void PageCssDependencyIsRecompiledAlongWithCssFactory()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var css = files.Write("page.mxcss", "DrawingButton { width: 40; }");
        var symbols = files.Write("symbols.json", Symbols);
        var source = files.Write("page.cs", "namespace Example; public partial class Page : MicroSugar.Mxui.DrawControls.DrawingUserControl { }");
        var context = files.Context(source);
        var xaml = files.Write("page.mxaml", "<DrawingUserControl xmlns=\"http://www.microsugar.com/mxui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:Class=\"Example.Page\" />");
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{xaml}|{symbols}|{output}|Example|Page|{css}");
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        File.WriteAllText(css, "DrawingButton { width: 90; }");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [css]));
        StringAssert.Contains(File.ReadAllText(output), "90d");
    }

    [TestMethod]
    public void AddedRequestIsCompiledEvenAfterAnUnrelatedCssOnlySave()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var source = files.Write("control.cs", "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        var context = files.Context(source);
        var css = files.Write("page.mxcss", "Custom { width: 40; }"); var style = files.PathOf("style.g.cs");
        var xaml = files.Write("page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"40\" />"); var page = files.PathOf("page.g.cs");
        var styleOnly = $"S|{css}||{style}|Example|Styles|"; var both = $"S|{xaml}||{page}|Example|Page|";
        Assert.AreEqual(0, compiler.CompileBatch(files.Batch("T|" + context, styleOnly)));
        File.WriteAllText(css, "Custom { width: 60; }");
        Assert.AreEqual(0, compiler.CompileBatch(files.Batch("T|" + context, styleOnly, both), [css]));
        StringAssert.Contains(File.ReadAllText(style), "60d"); StringAssert.Contains(File.ReadAllText(page), "40d");
        // Removing and restoring a request must not leave it with a stale or missing factory.
        Assert.AreEqual(0, compiler.CompileBatch(files.Batch("T|" + context, styleOnly))); File.Delete(page);
        Assert.AreEqual(0, compiler.CompileBatch(files.Batch("T|" + context, styleOnly, both), [css]));
        StringAssert.Contains(File.ReadAllText(page), "40d");
        // The types themselves still retire everything.
        File.WriteAllText(source, "namespace Example; public class Renamed : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddSeconds(1));
        Assert.AreEqual(1, compiler.CompileBatch(files.Batch("T|" + context, styleOnly), [css]));
    }

    [TestMethod]
    public void InvalidMarkupKeepsLastGoodOutputAndRecovers()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var symbols = files.Write("symbols.json", Symbols);
        var css = files.Write("page.mxcss", "DrawingButton { width: 40; }");
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch($"S|{css}|{symbols}|{output}|Example|Page|");
        Assert.AreEqual(0, compiler.CompileBatch(batch)); var prior = File.ReadAllText(output);
        File.WriteAllText(css, "DrawingButton { width: invalid; }");
        Assert.AreEqual(1, compiler.CompileBatch(batch, [css])); Assert.AreEqual(prior, File.ReadAllText(output));
        File.WriteAllText(css, "DrawingButton { width: 70; }");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [css])); StringAssert.Contains(File.ReadAllText(output), "70d");
    }

    [TestMethod]
    public void BrokenXmlKeepsLastGoodFactoryAndSessionStaysUsable()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var source = files.Write("control.cs", "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        var context = files.Context(source);
        var xaml = files.Write("page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"40\" />");
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{xaml}||{output}|Example|Page|");
        Assert.AreEqual(0, compiler.CompileBatch(batch)); var prior = File.ReadAllText(output);
        File.WriteAllText(xaml, "<Custom xmlns=\"using:Example\" Width=\"");
        Assert.AreEqual(1, compiler.CompileBatch(batch, [xaml])); Assert.AreEqual(prior, File.ReadAllText(output));
        File.WriteAllText(xaml, "<Custom xmlns=\"using:Example\" Width=\"80\" />");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [xaml])); StringAssert.Contains(File.ReadAllText(output), "80d");
    }

    [TestMethod]
    public void MalformedReferencedXmlReportsItsOwnFileInTheDriverAndWatchSession()
    {
        using var files = new Files();
        using var session = new DrawingCompilerSession();
        var page = files.Write("page.mxaml", "<DrawingButton xmlns=\"urn:mxui:drawing\" />");
        var broken = files.Write("broken.mxaml", "<Missing\nWidth=\"");
        var code = files.Write("page.cs", "namespace Example; public class Page {}");
        var context = files.Context(code);
        File.AppendAllText(context, "\nX|" + broken);
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{page}|-|{output}|Example|Page|");
        using var errors = new StringWriter();
        var previous = Console.Error;
        try
        {
            Console.SetError(errors);
            Assert.AreEqual(1, DrawingCompilerDriver.Run(["--batch", batch]));
            StringAssert.Contains(errors.ToString(), $"{broken}(2,");
            StringAssert.Contains(errors.ToString(), "error MXUI1001:");
            errors.GetStringBuilder().Clear();
            Assert.AreEqual(1, session.CompileBatch(batch));
            StringAssert.Contains(errors.ToString(), $"{broken}(2,");
            StringAssert.Contains(errors.ToString(), "error MXUI1001:");
        }
        finally { Console.SetError(previous); }
        Assert.IsFalse(File.Exists(output));
    }

    [TestMethod]
    public void CSharpTypeChangesRetireSemanticCache()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var source = files.Write("control.cs", "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        var context = files.Context(source);
        var xaml = files.Write("page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"40\" />");
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{xaml}||{output}|Example|Page|");
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        File.WriteAllText(source, "namespace Example; public class Renamed : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddSeconds(1));
        File.WriteAllText(xaml, "<Renamed xmlns=\"using:Example\" Width=\"50\" />");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [xaml]));
        StringAssert.Contains(File.ReadAllText(output), "global::Example.Renamed");
    }

    [TestMethod]
    public void ChangedCSharpContractChecksUntouchedXmlEvenAfterCssOnlySave()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var source = files.Write("control.cs", "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        var context = files.Context(source);
        var xaml = files.Write("page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"40\" />");
        var css = files.Write("page.mxcss", "DrawingButton { width: 40; }");
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{xaml}||{output}|Example|Page|", $"S|{css}||{files.PathOf("style.g.cs")}|Example|Styles|");
        Assert.AreEqual(0, compiler.CompileBatch(batch)); var prior = File.ReadAllText(output);
        File.WriteAllText(source, "namespace Example; public class Renamed : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddSeconds(1));
        File.WriteAllText(css, "DrawingButton { width: 60; }");
        Assert.AreEqual(1, compiler.CompileBatch(batch, [css])); Assert.AreEqual(prior, File.ReadAllText(output));
        File.WriteAllText(xaml, "<Renamed xmlns=\"using:Example\" Width=\"40\" />");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [xaml]));
    }

    [TestMethod]
    public void ImportedSymbolsInvalidateWarmCatalogueWithoutTimestampChange()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var css = files.Write("page.mxcss", "DrawingButton { width: 40; }");
        var index = files.Write("library.json", "{\"Version\":1,\"Assembly\":\"Example.Library\",\"Symbols\":" + Symbols + "}");
        var output = files.PathOf("style.g.cs");
        var batch = files.Batch("M|" + index, $"S|{css}||{output}|Example|Styles|");
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        StringAssert.Contains(File.ReadAllText(output), "40d");
        var stamp = File.GetLastWriteTimeUtc(index);
        File.WriteAllText(index, File.ReadAllText(index).Replace("Double", "String", StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(index, stamp);
        Assert.AreEqual(1, compiler.CompileBatch(batch, [css]), "Changed metadata must reject the old numeric literal.");
        StringAssert.Contains(File.ReadAllText(output), "40d");
        File.WriteAllText(css, "DrawingButton { width: \"40\"; }");
        Assert.AreEqual(0, compiler.CompileBatch(batch, [css]));
        StringAssert.Contains(File.ReadAllText(output), "\"40\"");
        var incremental = File.ReadAllText(output);
        Assert.AreEqual(0, DrawingCompilerDriver.Run(["--batch", batch]));
        Assert.AreEqual(incremental, File.ReadAllText(output));
    }

    [TestMethod]
    public void RepeatedScalarXamlEditsReuseDiscoveryAndMeetInteractiveBudget()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var source = files.Write("control.cs", "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        var context = files.Context(source);
        var xaml = files.Write("page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"40\" />");
        var output = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{xaml}||{output}|Example|Page|");
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        var watch = Stopwatch.StartNew();
        for (var index = 0; index < 20; index++)
        {
            File.WriteAllText(xaml, $"<Custom xmlns=\"using:Example\" Width=\"{index + 100}\" />");
            Assert.AreEqual(0, compiler.CompileBatch(batch, [xaml]));
        }
        watch.Stop();
        StringAssert.Contains(File.ReadAllText(output), "119d");
        TestContext.WriteLine($"20 warm scalar XAML edits: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(3));
        var incremental = File.ReadAllText(output);
        Assert.AreEqual(0, DrawingCompilerDriver.Run(["--batch", batch]));
        Assert.AreEqual(incremental, File.ReadAllText(output), "Incremental and normal builds must generate identical factories.");
    }

    [TestMethod]
    public void RepeatedCssEditsWithDiscoveredMetadataMeetInteractiveBudget()
    {
        using var files = new Files(); using var compiler = new DrawingCompilerSession();
        var source = files.Write("control.cs", "namespace Example; public class Custom : MicroSugar.Mxui.DrawControls.DrawingControl { }");
        var context = files.Context(source);
        var css = files.Write("page.mxcss", "Custom { width: 40; }");
        var output = files.PathOf("style.g.cs");
        var xaml = files.Write("page.mxaml", "<Custom xmlns=\"using:Example\" Width=\"40\" />");
        var pageOutput = files.PathOf("page.g.cs");
        var batch = files.Batch("T|" + context, $"S|{css}||{output}|Example|Styles|", $"S|{xaml}||{pageOutput}|Example|Page|");
        Assert.AreEqual(0, compiler.CompileBatch(batch));
        var old = DateTime.UtcNow.AddHours(-1); File.SetLastWriteTimeUtc(pageOutput, old);
        var watch = Stopwatch.StartNew();
        for (var index = 0; index < 20; index++)
        {
            File.WriteAllText(css, $"Custom {{ width: {index + 100}; }}");
            Assert.AreEqual(0, compiler.CompileBatch(batch, [css]));
        }
        watch.Stop();
        StringAssert.Contains(File.ReadAllText(output), "119d");
        Assert.AreEqual(old, File.GetLastWriteTimeUtc(pageOutput));
        TestContext.WriteLine($"20 warm CSS edits with type discovery: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(3));
        var incremental = File.ReadAllText(output);
        Assert.AreEqual(0, DrawingCompilerDriver.Run(["--batch", batch]));
        Assert.AreEqual(incremental, File.ReadAllText(output), "Incremental and normal builds must generate identical factories.");
    }
}
