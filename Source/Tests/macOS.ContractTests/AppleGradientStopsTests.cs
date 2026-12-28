using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.macOS.ContractTests;

[TestClass]
public sealed class AppleGradientStopsTests
{
    [TestMethod]
    public void FullRangeSpanGetsFifteenInteriorSrgbStopsIncludingAlpha()
    {
        GradientStop[] stops =
        [
            new(0, Color.FromArgb(0, 255, 64, 32)),
            new(1, Color.FromArgb(255, 0, 192, 96))
        ];
        var sampled = AppleGradientStops.Sample(stops);
        Assert.AreEqual(17, sampled.Count);
        Assert.AreEqual(stops[0], sampled[0]);
        Assert.AreEqual(new GradientStop(0.5, Color.FromArgb(128, 128, 128, 64)), sampled[8]);
        Assert.AreEqual(stops[1], sampled[^1]);
    }

    [TestMethod]
    public void IdenticalOffsetsAndSmallChannelStepsKeepTheOriginalList()
    {
        GradientStop[] stops = [new(0, Colors.Black), new(0.5, Color.FromRgb(16, 16, 16)),
            new(0.5, Colors.White), new(1, Colors.White)];
        Assert.AreSame(stops, AppleGradientStops.Sample(stops));
    }
}
