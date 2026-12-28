using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class RenderSamplePerformanceLogTests
{
    [TestMethod]
    public void FileDiagnosticsAvoidTheConsoleAndReleaseTheSinkAndFile()
    {
        var previous = RenderPerformanceDiagnostics.Sink;
        var path = Path.GetTempFileName();
        try
        {
            using (var log = new RenderSamplePerformanceLog(_ => Assert.Fail("File diagnostics must not write the console."),
                       verbose: true, enabled: true, traceFile: path))
            {
                using var sample = RenderPerformanceDiagnostics.Begin("Gtk.Software.Draw", "probe");
            }
            Assert.AreSame(previous, RenderPerformanceDiagnostics.Sink);
            Assert.IsTrue(File.ReadAllText(path).Contains("Gtk.Software.Draw"));
            using var released = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally { File.Delete(path); RenderPerformanceDiagnostics.Sink = previous; }
    }
    [TestMethod]
    public void NormalF5AndDirectExecutionDoNotInstallDiagnosticsWithoutExplicitOptIn()
    {
        var previous = RenderPerformanceDiagnostics.Sink;
        var trace = Environment.GetEnvironmentVariable("MXUI_RENDER_TRACE");
        Action<string, string, TimeSpan> owner = (_, _, _) => { };
        RenderPerformanceDiagnostics.Sink = owner;
        try
        {
            Environment.SetEnvironmentVariable("MXUI_RENDER_TRACE", null);
            using (var log = new RenderSamplePerformanceLog()) Assert.AreSame(owner, RenderPerformanceDiagnostics.Sink);
            foreach (var value in new[] { "1", "verbose", "frames" })
            {
                Environment.SetEnvironmentVariable("MXUI_RENDER_TRACE", value);
                using (var log = new RenderSamplePerformanceLog()) Assert.AreNotSame(owner, RenderPerformanceDiagnostics.Sink);
                Assert.AreSame(owner, RenderPerformanceDiagnostics.Sink);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("MXUI_RENDER_TRACE", trace);
            RenderPerformanceDiagnostics.Sink = previous;
        }
    }

    [TestMethod]
    public void FrameStateLogRetainsRequestExposeAndFailuresWithoutPerControlNoise()
    {
        var previous = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = null;
        try
        {
            var output = new List<string>();
            using var log = new RenderSamplePerformanceLog(output.Add, frameState: true);
            for (var index = 0; index < 1000; index++)
                RenderPerformanceDiagnostics.Sink!("Styles.Batch.Callback", "button", TimeSpan.FromMilliseconds(40));
            Assert.AreEqual(0, output.Count);
            foreach (var stage in new[] { "Surface.FrameRequested", "Surface.NativeExpose", "Surface.Frame", "Surface.Failed" })
                RenderPerformanceDiagnostics.Sink!(stage, "native state", TimeSpan.Zero);
            Assert.AreEqual(4, output.Count, "Frame boundaries and exceptions must not be hidden by slow-frame throttling.");
            StringAssert.Contains(output[^1], "Surface.Failed");
            foreach (var stage in new[] { "WinForms.Input.Message", "WinForms.Input.Down", "WinForms.Input.Up",
                         "WinForms.Input.Click", "WinForms.Input.Capture", "Sample.Navigation" })
                RenderPerformanceDiagnostics.Sink!(stage, "native input", TimeSpan.Zero);
            Assert.AreEqual(10, output.Count, "Input and navigation boundaries must remain visible in the opt-in diagnostic log.");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    [TestMethod]
    public void DefaultLogBoundsExistingAndFutureHotStagesAndPreservesLifecycleTimings()
    {
        var previous = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = null;
        try
        {
            var output = new List<string>();
            using var log = new RenderSamplePerformanceLog(output.Add);
            foreach (var stage in new[] { "Styles.Batch.Callback", "Styles.Membership.Reconcile", "Future.Hot.Callback" })
                for (var index = 0; index < 10000; index++)
                    RenderPerformanceDiagnostics.Sink!(stage, "button", TimeSpan.FromTicks(10));
            Assert.AreEqual(0, output.Count, "Fast callbacks must never synchronously flood the UI output pipe.");
            for (var index = 0; index < 1000; index++)
                RenderPerformanceDiagnostics.Sink!("Future.Slow.Callback", "button", TimeSpan.FromMilliseconds(40));
            Assert.AreEqual(1, output.Count, "Slow callbacks are rate limited across stages.");
            RenderPerformanceDiagnostics.Sink!("Sample.Page", "Button", TimeSpan.FromMilliseconds(5));
            Assert.AreEqual(2, output.Count);
            StringAssert.Contains(output[1], "Sample.Page: Button");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    [TestMethod]
    public void VerboseLogIsExplicitAndDisposeRestoresPreviousSinkWithoutClobberingNewOwners()
    {
        var previous = RenderPerformanceDiagnostics.Sink;
        var callbacks = 0;
        Action<string, string, TimeSpan> owner = (_, _, _) => callbacks++;
        RenderPerformanceDiagnostics.Sink = owner;
        try
        {
            var output = new List<string>();
            var log = new RenderSamplePerformanceLog(output.Add, verbose: true);
            RenderPerformanceDiagnostics.Sink!("Styles.Batch.Callback", "button", TimeSpan.Zero);
            Assert.AreEqual(1, output.Count);
            Assert.AreEqual(1, callbacks);
            log.Dispose();
            Assert.AreSame(owner, RenderPerformanceDiagnostics.Sink);
            using var another = new RenderSamplePerformanceLog(output.Add);
            Action<string, string, TimeSpan> replacement = (_, _, _) => { };
            RenderPerformanceDiagnostics.Sink = replacement;
            another.Dispose();
            Assert.AreSame(replacement, RenderPerformanceDiagnostics.Sink);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }
}
