using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

// GC AllocationTick events (about one per 100 KB allocated) name the allocated type: which types dominate a step.
internal sealed class AllocationTypeListener : System.Diagnostics.Tracing.EventListener
{
    public readonly Dictionary<string, long> Bytes = new(StringComparer.Ordinal);
    protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, System.Diagnostics.Tracing.EventLevel.Verbose, (System.Diagnostics.Tracing.EventKeywords)0x1);
    }
    protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs e)
    {
        if (e.EventName is not { } name || !name.StartsWith("GCAllocationTick", StringComparison.Ordinal) || e.PayloadNames is null) return;
        var type = e.Payload![e.PayloadNames.IndexOf("TypeName")] as string ?? "?";
        var index = e.PayloadNames.IndexOf("AllocationAmount64");
        var amount = index >= 0 ? Convert.ToInt64(e.Payload[index]) : Convert.ToInt64(e.Payload[e.PayloadNames.IndexOf("AllocationAmount")]);
        lock (Bytes) Bytes[type] = Bytes.GetValueOrDefault(type) + amount;
    }
}

public partial class AntDesignInputTests
{
    private sealed class JitMethodListener : System.Diagnostics.Tracing.EventListener
    {
        internal Dictionary<string, int>? Methods;
        protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource source)
        {
            if (source.Name == "Microsoft-Windows-DotNETRuntime")
                EnableEvents(source, System.Diagnostics.Tracing.EventLevel.Verbose,
                    (System.Diagnostics.Tracing.EventKeywords)0x10);
        }
        protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs e)
        {
            if (e.EventName is not { } name || !name.StartsWith("MethodLoadVerbose", StringComparison.Ordinal) ||
                e.PayloadNames is null || e.Payload is null) return;
            var namespaceIndex = e.PayloadNames.IndexOf("MethodNamespace");
            var methodIndex = e.PayloadNames.IndexOf("MethodName");
            if (namespaceIndex < 0 || methodIndex < 0) return;
            var key = e.Payload[namespaceIndex] + "." + e.Payload[methodIndex];
            lock (this)
            {
                Methods ??= new(StringComparer.Ordinal);
                Methods[key] = Methods.GetValueOrDefault(key) + 1;
            }
        }
    }
    // Opt-in profile (MXUI_PROFILE=1): the Gallery budget steps with the framework's own stage timings, to see where a page
    // switch spends its time. "self" is a stage's time minus the stages nested inside it; "total" is inclusive.
    [TestMethod, Timeout(120000)] public void GalleryStageProfileGdi() => ProfileGalleryStages(false);
#if MXUI_TEST_SKIA
    [TestMethod, Timeout(120000)] public void GalleryStageProfileSkia() => ProfileGalleryStages(true);
#endif

    private void ProfileGalleryStages(bool skia)
    {
        if (Environment.GetEnvironmentVariable("MXUI_PROFILE") is null) { Assert.Inconclusive("Set MXUI_PROFILE=1 to profile."); return; }
        var saved = MxuiApplication.SharedApplication;
        var samples = new List<RenderPerformanceSample>();
        var thread = Environment.CurrentManagedThreadId;
        using var observer = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (!sample.IsCounter && sample.ThreadId == thread && sample.StartTimestamp != 0) samples.Add(sample); });
        var previousCounter = RenderPerformanceDiagnostics.AllocationCounter;
        RenderPerformanceDiagnostics.AllocationCounter = GC.GetAllocatedBytesForCurrentThread;
        using var types = Environment.GetEnvironmentVariable("MXUI_PROFILE") == "types" ? new AllocationTypeListener() : null;
        using var jit = Environment.GetEnvironmentVariable("MXUI_PROFILE") == "jit" ? new JitMethodListener() : null;
        void Step(string name, Action work)
        {
            samples.Clear();
            lock (types?.Bytes ?? new()) types?.Bytes.Clear();
            if (jit is not null) lock (jit) jit.Methods?.Clear();
            var pause = GC.GetTotalPauseDuration(); int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
            var jitAll = System.Runtime.JitInfo.GetCompilationTime(false);
            var jitThread = System.Runtime.JitInfo.GetCompilationTime(true);
            var jitMethods = System.Runtime.JitInfo.GetCompiledMethodCount(false);
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew(); work(); watch.Stop();
            Console.WriteLine($"MXUI_PROFILE GC {name}: pause {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:F1} ms, collections {GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}");
            Console.WriteLine($"MXUI_PROFILE JIT {name}: process {(System.Runtime.JitInfo.GetCompilationTime(false) - jitAll).TotalMilliseconds:F1} ms, " +
                $"current thread {(System.Runtime.JitInfo.GetCompilationTime(true) - jitThread).TotalMilliseconds:F1} ms, " +
                $"methods {System.Runtime.JitInfo.GetCompiledMethodCount(false) - jitMethods}; CPU compilation time, not additional wall time");
            Report(name, watch.Elapsed.TotalMilliseconds, (GC.GetAllocatedBytesForCurrentThread() - allocated) / 1048576.0);
            if (types is not null) lock (types.Bytes)
                foreach (var (type, bytes) in types.Bytes.OrderByDescending(pair => pair.Value).Take(25))
                    Console.WriteLine($"  type {bytes / 1048576.0,7:F2} MiB  {type}");
            if (jit is not null) lock (jit)
                foreach (var pair in (jit.Methods ?? new()).OrderByDescending(pair => pair.Value).Take(25))
                    Console.WriteLine($"  compiled {pair.Value,5}x {pair.Key}");
        }
        void Report(string name, double ms, double mib)
        {
            // Nest intervals: earlier start first, longer first on ties; a sample's parent is the innermost open interval.
            var ordered = samples.OrderBy(sample => sample.StartTimestamp).ThenByDescending(sample => sample.EndTimestamp).ToArray();
            var self = new double[ordered.Length];
            var selfBytes = new long[ordered.Length];
            var open = new Stack<int>();
            double topLevel = 0; long topLevelBytes = 0;
            for (var i = 0; i < ordered.Length; i++)
            {
                while (open.Count > 0 && ordered[open.Peek()].EndTimestamp <= ordered[i].StartTimestamp) open.Pop();
                var duration = ordered[i].Elapsed.TotalMilliseconds;
                var bytes = ordered[i].AllocatedBytes ?? 0;
                self[i] += duration; selfBytes[i] += bytes;
                if (open.Count > 0) { self[open.Peek()] -= duration; selfBytes[open.Peek()] -= bytes; }
                else { topLevel += duration; topLevelBytes += bytes; }
                open.Push(i);
            }
            Console.WriteLine($"MXUI_PROFILE {name}: {ms:F1} ms, {mib:F1} MiB; uninstrumented {Math.Max(0, ms - topLevel):F1} ms, {Math.Max(0, mib - topLevelBytes / 1048576.0):F1} MiB");
            var rows = ordered.Select((sample, index) => (Key: sample.Stage + "/" + sample.Subject, Self: self[index], Bytes: selfBytes[index], Total: sample.Elapsed.TotalMilliseconds))
                .GroupBy(row => row.Key).Select(group => (group.Key, Self: group.Sum(row => row.Self), Bytes: group.Sum(row => row.Bytes), Total: group.Sum(row => row.Total), Count: group.Count()))
                .ToArray();
            var sort = Environment.GetEnvironmentVariable("MXUI_PROFILE") == "alloc";
            foreach (var row in (sort ? rows.OrderByDescending(row => row.Bytes) : rows.OrderByDescending(row => row.Self)).Take(30))
                Console.WriteLine($"  self {row.Self,8:F2} ms {row.Bytes / 1048576.0,7:F2} MiB  total {row.Total,8:F2} ms {row.Count,6}x  {row.Key}");
        }
        try
        {
            var app = new GallerySampleApp(); ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
            using var frame = new InputRasterFixture(skia); frame.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var css = GalleryAppearance.Create().AttachScope(frame.Scene); var model = new GalleryWindowViewModel(); GalleryShell shell = null!;
            Step("shell-first-frame", () => { shell = new GalleryShell(); shell.Attach(model); frame.Scene.Content = shell; frame.Paint(); });
            var menu = SelectWalk(shell).OfType<DrawingMenu>().Single(item => item.Mode == DrawingMenuMode.Inline);
            var overview = menu.Items.OfType<DrawingMenuItem>().Single(item => Equals(item.Key, "overview"));
            for (var index = 0; index < 3; index++)
            {
                model.SelectedKey = "button"; frame.Paint();
                Step("overview-warm-" + (index + 1), () => { frame.Click(overview); frame.Paint(); });
            }
            foreach (var key in new[] { "calendar", "pagination", "combo-box" }) Step("page-" + key, () => { model.SelectedKey = key; frame.Paint(); });
            var combo = SelectWalk(shell).OfType<DrawingComboBox>().First();
            Step("popup-first", () => { frame.Click(combo); frame.Paint(); });
            combo.IsDropDownOpen = false; frame.Paint();
            Step("popup-warm", () => { frame.Click(combo); frame.Paint(); });
        }
        finally
        {
            RenderPerformanceDiagnostics.AllocationCounter = previousCounter;
            MxuiApplication.SharedApplication = saved;
        }
    }
}
