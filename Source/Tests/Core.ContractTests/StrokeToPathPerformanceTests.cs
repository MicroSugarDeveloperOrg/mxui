using System.Diagnostics;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class StrokeToPathPerformanceTests
{
    [TestMethod]
    public void RepresentativeControlGeometryFitsDefaultBudgetsAndIsDeterministic()
    {
        var source = CreateWave(96);
        var style = new DrawingStrokeStyle(3, join: DrawingLineJoin.Round,
            dashPattern: new[] { 12d, 5d }, dashOffset: 2);

        var stopwatch = Stopwatch.StartNew();
        var first = source.StrokeToPath(style);
        stopwatch.Stop();
        var firstElapsed = stopwatch.Elapsed;

        var allocatedBeforeSecond = GC.GetAllocatedBytesForCurrentThread();
        stopwatch.Restart();
        var second = source.StrokeToPath(style);
        stopwatch.Stop();
        var secondAllocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBeforeSecond;

        Assert.IsTrue(first.Commands.Count > 0);
        Assert.IsTrue(first.Commands.Count < DrawingPath.DefaultStrokeMaximumPrimitiveSegments);
        Assert.IsFalse(first.Commands.Any(command =>
            command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.AreEqual(first.Commands.Count(command =>
                command.Kind == DrawingPathCommandKind.MoveTo),
            first.Commands.Count(command => command.Kind == DrawingPathCommandKind.Close));
        Assert.AreEqual(first.Commands.Count, second.Commands.Count);
        for (var i = 0; i < first.Commands.Count; i++)
        {
            Assert.AreEqual(first.Commands[i].Kind, second.Commands[i].Kind);
            Assert.AreEqual(first.Commands[i].P1, second.Commands[i].P1);
        }

        Console.WriteLine($"StrokeToPath representative baseline: source commands={source.Commands.Count}, " +
            $"output commands={first.Commands.Count}, first={firstElapsed.TotalMilliseconds:0.###} ms, " +
            $"second={stopwatch.Elapsed.TotalMilliseconds:0.###} ms, " +
            $"second allocations={secondAllocated:N0} bytes.");
    }

    [TestMethod]
    public void DefaultBudgetsRejectCenterlineAndPrimitiveGrowthBeforeNormalization()
    {
        var centerlineHeavy = CreateWave(
            DrawingPath.DefaultStrokeMaximumCenterlineSegments + 1);
        var centerlineError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            centerlineHeavy.StrokeToPath(new DrawingStrokeStyle(1,
                join: DrawingLineJoin.Bevel)));
        StringAssert.Contains(centerlineError.Message, "maximumCenterlineSegments");

        // A Bevel polyline contributes four rectangle edges per source segment and three join
        // edges per vertex. 1200 centerline segments fit the first budget but exceed 8192
        // primitive edges, so generation stops before the O(n²) intersection stage.
        var primitiveHeavy = CreateWave(1200);
        var primitiveError = Assert.ThrowsExactly<InvalidOperationException>(() =>
            primitiveHeavy.StrokeToPath(new DrawingStrokeStyle(1,
                join: DrawingLineJoin.Bevel)));
        StringAssert.Contains(primitiveError.Message, "maximumPrimitiveSegments");
    }

    private static DrawingPath CreateWave(int segmentCount)
    {
        var builder = new DrawingPathBuilder().MoveTo(0, 20);
        for (var i = 1; i <= segmentCount; i++)
            builder.LineTo(i * 2, 20 + Math.Sin(i * 0.35) * 8);
        return builder.Build();
    }
}
