using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using System.Diagnostics;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingCompilerBatchContractTests
{
    public TestContext TestContext { get; set; } = null!;
    [TestMethod]
    public void StyleStampTracksDeclarationsRatherThanMethodBodies()
    {
        var directory = Directory.CreateTempSubdirectory("mxui-signature-");
        try
        {
            var source = Path.Combine(directory.FullName, "Model.cs");
            var context = source + ".txt";
            var stamp = context + ".signature";
            File.WriteAllLines(context, ["V|1", "R|" + typeof(object).Assembly.Location, "S|" + source]);
            string Signature(string code)
            {
                File.WriteAllText(source, code);
                Assert.AreEqual(0, DrawingCompilerDriver.Run(["--signature", context, stamp]));
                return File.ReadAllText(stamp);
            }
            var original = Signature("public class Model { public int Read() => 1; }");
            Assert.AreEqual(original, Signature("public class Model { public int Read() => 2; }"));
            Assert.AreEqual(original, Signature("// a comment\npublic class Model\n{\n    /// <summary>Documented.</summary>\n    public int Read() => 2;\n}\n"));
            Assert.AreNotEqual(original, Signature("public class Model { public long Read() => 2; }"));
            Assert.AreNotEqual(original, Signature("#nullable enable\npublic class Model { public int Read() => 1; }"));
            Assert.AreNotEqual(original, Signature("public class Model { public static readonly int Default = 1; public int Read() => 1; }"));
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    [DataRow(false, false, "true")]
    [DataRow(false, true, "false")]
    [DataRow(true, false, "true")]
    [DataRow(true, true, "false")]
    public void DefaultBatchingPreservesCustomCommands(bool packaged, bool custom, string expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-batch-mode-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var targets = Path.Combine(ContractPaths.Repository, "Build", "Mxui.Drawing.Style.targets");
            var project = Path.Combine(directory, "mode.proj");
            File.WriteAllText(project, $"""
                <Project><PropertyGroup>
                  <MxuiStyleCompilerPackaged>{packaged.ToString().ToLowerInvariant()}</MxuiStyleCompilerPackaged>
                  {(custom ? "<DrawingStyleCompilerCommand>custom-compiler</DrawingStyleCompilerCommand>" : "")}
                </PropertyGroup><Import Project="{System.Security.SecurityElement.Escape(targets)}"/></Project>
                """);
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in new[] { "msbuild", project, "-nologo", "-getProperty:MxuiStyleCompilerBatching" }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000)) { process.Kill(true); Assert.Fail("Batch configuration evaluation timed out."); }
            Assert.AreEqual(0, process.ExitCode, errors.GetAwaiter().GetResult());
            Assert.AreEqual(expected, output.GetAwaiter().GetResult().Trim());
        }
        finally { Directory.Delete(directory, true); }
    }
    [TestMethod]
    public void BatchMatchesIndependentSourcesAndRefreshesIncrementalOutputs()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-batch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var context = Path.Combine(directory, "types.txt");
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                // This batch compiles 2D DrawingScene sources, not optional 3D Content metadata.
                .Where(path => path != GetType().Assembly.Location && Path.GetFileNameWithoutExtension(path) != "Mxui.DrawControls.3D")
                .Append(typeof(DrawingPanel).Assembly.Location).Distinct();
            File.WriteAllLines(context, references.Select(path => "R|" + path));
            var requests = Enumerable.Range(0, 3).Select(index =>
            {
                var input = Path.Combine(directory, "Page" + index + ".mxaml");
                File.WriteAllText(input, $"<DrawingScene xmlns=\"http://www.microsugar.com/mxui\"><DrawingTextBlock Text=\"Page {index}\"/></DrawingScene>");
                return new[] { input, "", Path.Combine(directory, "Page" + index + ".g.cs"), "Example", "Page" + index, "" };
            }).ToArray();
            var watch = Stopwatch.StartNew();
            foreach (var request in requests) Assert.AreEqual(0, DrawingCompilerDriver.Run([.. request, "", "", context]));
            var separate = watch.Elapsed.TotalMilliseconds;
            var expected = requests.Select(request => File.ReadAllText(request[2])).ToArray();
            var modified = requests.Select(request => File.GetLastWriteTimeUtc(request[2])).ToArray();
            var batch = Path.Combine(directory, "batch.txt");
            File.WriteAllLines(batch, new[] { "V|1", "T|" + context }.Concat(requests.Select(request => "S|" + string.Join('|', request))));
            watch.Restart(); Assert.AreEqual(0, DrawingCompilerDriver.Run(["--batch", batch]));
            TestContext.WriteLine($"3-source in-process comparison: independent={separate:F3}ms; batch={watch.Elapsed.TotalMilliseconds:F3}ms (not process-launch timings)");
            for (var index = 0; index < requests.Length; index++)
            {
                Assert.AreEqual(expected[index], File.ReadAllText(requests[index][2]));
                Assert.IsTrue(File.GetLastWriteTimeUtc(requests[index][2]) >= modified[index], "Generation must refresh outdated output timestamps so MSBuild can skip the next unchanged build.");
            }
            var times = requests.Select(request => File.GetLastWriteTimeUtc(request[2])).ToArray();
            File.Delete(requests[0][2]);
            File.WriteAllText(requests[1][2], "corrupted output");
            Assert.AreEqual(0, DrawingCompilerDriver.Run(["--batch", batch]));
            Assert.AreEqual(expected[0], File.ReadAllText(requests[0][2]));
            Assert.AreEqual(expected[1], File.ReadAllText(requests[1][2]));
            Assert.AreEqual(times[2], File.GetLastWriteTimeUtc(requests[2][2]));
            // Validation happens before compiling any source, so duplicate outputs cannot overwrite another factory.
            File.WriteAllLines(batch, new[] { "V|1", "S|" + string.Join('|', requests[0]), "S|" + string.Join('|', requests[0]) });
            Assert.AreEqual(1, DrawingCompilerDriver.Run(["--batch", batch]));
            Assert.AreEqual(expected[0], File.ReadAllText(requests[0][2]));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestMethod]
    public void InvalidSourceDoesNotPreventLaterDiagnosticsOrCorruptExistingOutput()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mxui-batch-errors-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var symbols = Path.Combine(directory, "symbols.json");
            File.WriteAllText(symbols, """
                {"types":{"DrawingButton":"global::MicroSugar.Mxui.DrawControls.DrawingButton"},
                 "properties":{"width":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty","kind":"Double"}}}
                """);
            var bad = Path.Combine(directory, "bad.mxcss"); var good = Path.Combine(directory, "good.mxcss");
            File.WriteAllText(bad, "DrawingButton { width: broken; }"); File.WriteAllText(good, "DrawingButton { width: 42; }");
            var badOutput = Path.Combine(directory, "bad.g.cs"); var goodOutput = Path.Combine(directory, "good.g.cs");
            File.WriteAllText(badOutput, "prior factory");
            var batch = Path.Combine(directory, "batch.txt");
            File.WriteAllLines(batch, ["V|1", $"S|{bad}|{symbols}|{badOutput}|Example|Bad|", $"S|{good}|{symbols}|{goodOutput}|Example|Good|"]);
            Assert.AreEqual(1, DrawingCompilerDriver.Run(["--batch", batch]));
            Assert.AreEqual("prior factory", File.ReadAllText(badOutput));
            Assert.IsTrue(File.Exists(goodOutput));
        }
        finally { Directory.Delete(directory, true); }
    }
}
