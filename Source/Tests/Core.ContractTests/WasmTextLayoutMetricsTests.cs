using MicroSugar.Mxui.Wasm.Rendering;
using System.Diagnostics;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WasmTextLayoutMetricsTests
{
    [TestMethod]
    public void NumericMetricsPreserveFractionalGeometryTrimAndRtlOverflow()
    {
        double[] packet = [1, 30.125, 40.5, 1, 2,
            0, 8, -12.375, 0, 42.5, 20.25, 14.125, 0,
            9, 3, 2.5, 20.25, 27.625, 20.25, 34.375, 1];
        var metrics = WasmTextLayoutMetrics.Parse(packet);
        Assert.AreEqual(30.125, metrics.Size.Width);
        Assert.AreEqual(40.5, metrics.Size.Height);
        Assert.IsTrue(metrics.HasOverflow);
        Assert.AreEqual(2, metrics.LineCount);
        Assert.AreEqual(-12.375, metrics.Lines[0].Left);
        Assert.AreEqual(42.5, metrics.Lines[0].Width);
        Assert.AreEqual(14.125, metrics.FirstBaseline);
        Assert.AreEqual(34.375, metrics.LastBaseline);
        Assert.AreEqual(9, metrics.Lines[1].TextStart);
        Assert.AreEqual(3, metrics.Lines[1].TextLength);
        Assert.AreEqual(20.25, metrics.Lines[1].Top);
        Assert.IsTrue(metrics.Lines[1].IsTrimmed);
        packet[5] = 99;
        Assert.AreEqual(0, metrics.Lines[0].TextStart, "Metrics own their data, not the synchronous buffer.");
        Assert.AreEqual(0, WasmTextLayoutMetrics.Parse([1, 0, 0, 0, 0]).LineCount);
    }

    [TestMethod]
    public void LongLayoutHeaderRequestsAllLinesWithoutAcceptingATruncatedPacket()
    {
        var packet = new double[5 + 12 * 8];
        packet[0] = 1; packet[1] = 100; packet[2] = 12 * 14; packet[4] = 12;
        for (var index = 0; index < 12; index++)
        {
            var offset = 5 + index * 8;
            packet[offset] = index * 10; packet[offset + 1] = 9;
            packet[offset + 3] = index * 14; packet[offset + 4] = 90;
            packet[offset + 5] = 14; packet[offset + 6] = index * 14 + 11;
        }
        Assert.AreEqual(packet.Length, WasmTextLayoutMetrics.RequiredLength(packet.AsSpan(0, WasmTextLayoutMetrics.InlineLength)));
        Assert.ThrowsExactly<InvalidOperationException>(() => WasmTextLayoutMetrics.Parse(packet.AsSpan(0, WasmTextLayoutMetrics.InlineLength)));
        var metrics = WasmTextLayoutMetrics.Parse(packet);
        Assert.AreEqual(12, metrics.LineCount);
        Assert.AreEqual(110, metrics.Lines[11].TextStart);
        Assert.AreEqual(165.0, metrics.LastBaseline);
    }

    [TestMethod]
    public void MalformedAndStalePacketsFailExplicitly()
    {
        foreach (var packet in new double[][] { [], [0, 0, 0, 0, 0], [2, 0, 0, 0, 0],
            [1, 0, 0, 0, -1], [1, 0, 0, 0, 1.5], [1, 0, 0, 0, double.NaN],
            [1, 0, 0, 0, double.PositiveInfinity], [1, 0, 0, 0, int.MaxValue], [1, 0, 0, 2, 0] })
            Assert.ThrowsExactly<InvalidOperationException>(() => WasmTextLayoutMetrics.Parse(packet));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WasmTextLayoutMetrics.Parse([1, double.NaN, 0, 0, 0]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WasmTextLayoutMetrics.Parse([1, 100, 14, 0, 1, 0, 1, 0, 0, 10, 14, 15, 0]));
        Assert.ThrowsExactly<InvalidOperationException>(() => WasmTextLayoutMetrics.Parse([1, 100, 14, 0, 1, 0.5, 1, 0, 0, 10, 14, 11, 0]));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ShortMetricsDecodeHasBoundedAllocationWithoutJsonOrStringWork()
    {
        double[] packet = [1, 100, 14, 0, 1, 0, 8, 0, 0, 80, 14, 11, 0];
        for (var warm = 0; warm < 2000; warm++) _ = WasmTextLayoutMetrics.Parse(packet);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew(); var checksum = 0;
        for (var read = 0; read < 20000; read++) checksum += WasmTextLayoutMetrics.Parse(packet).Lines[0].TextLength;
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"20,000 single-line metrics: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B, checksum {checksum}.");
        Assert.AreEqual(160000, checksum);
        Assert.IsTrue(allocated < 20000L * 512, "Only immutable line metrics should allocate per layout.");
    }
}
