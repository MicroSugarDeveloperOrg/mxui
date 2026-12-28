using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public partial class DrawingDiagnosticsExtensionTests
{
    [TestMethod]
    public void CompletedScopesRetainStartTimesForNestedAndDeferredTimelineOrdering()
    {
        var samples = new List<RenderPerformanceSample>();
        using var observer = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Subject == "timeline-contract") samples.Add(sample);
        });
        using (RenderPerformanceDiagnostics.Begin("open", "timeline-contract"))
        using (RenderPerformanceDiagnostics.Begin("attach", "timeline-contract")) { }
        using (RenderPerformanceDiagnostics.Begin("frame", "timeline-contract")) { }
        Assert.AreEqual(3, samples.Count);
        var attach = samples[0]; var open = samples[1]; var frame = samples[2];
        Assert.IsTrue(open.StartTimestamp > 0);
        Assert.IsTrue(open.StartTimestamp <= attach.StartTimestamp);
        Assert.IsTrue(attach.StartTimestamp <= attach.EndTimestamp);
        Assert.IsTrue(attach.EndTimestamp <= open.EndTimestamp);
        Assert.IsTrue(open.EndTimestamp <= frame.StartTimestamp);
        Assert.IsTrue(frame.StartTimestamp <= frame.EndTimestamp);
        Assert.AreEqual(open.Elapsed.TotalSeconds,
            (open.EndTimestamp - open.StartTimestamp) / (double)System.Diagnostics.Stopwatch.Frequency, 0.000001);
    }

}
