using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard GradientSpreadMethod: the shared pad-equivalent expansion used by backends, checked against the direct
/// spread mapping, and drawn by a real backend.</summary>
[TestClass]
public sealed class GradientSpreadTests
{
    private static readonly GradientStop[] Stops = { new(0.2, Colors.Red), new(0.8, Colors.Blue) };

    [TestMethod]
    public void LinearExpansionMatchesTheSpreadMappingAcrossTheBox()
    {
        var box = new Size(400, 100);
        foreach (var method in new[] { GradientSpreadMethod.Reflect, GradientSpreadMethod.Repeat })
        {
            var brush = new LinearGradientBrush(new Point(0.4, 0.5), new Point(0.6, 0.5), Stops) { SpreadMethod = method };
            var padded = GradientSpread.Normalize(brush, box);
            Assert.AreEqual(GradientSpreadMethod.Pad, padded.SpreadMethod);
            var original = LinearGradientAxis.Resolve(new Rect(0, 0, box.Width, box.Height), brush);
            var expanded = LinearGradientAxis.Resolve(new Rect(0, 0, box.Width, box.Height), padded);
            for (var x = 0.5; x < box.Width; x += 7)
            {
                var t = (x - original.Start.X) / (original.End.X - original.Start.X);
                var u = (x - expanded.Start.X) / (expanded.End.X - expanded.Start.X);
                var expected = LinearGradientSampler.Sample(brush.GradientStops, GradientSpread.Map(t, method));
                var actual = LinearGradientSampler.Sample(padded.GradientStops, u);
                Assert.IsTrue(Close(expected, actual), $"{method} at x={x}: {expected} vs {actual}");
            }
        }
    }

    [TestMethod]
    public void RadialExpansionMatchesTheSamplerSpread()
    {
        var box = new Size(200, 200);
        foreach (var method in new[] { GradientSpreadMethod.Reflect, GradientSpreadMethod.Repeat })
        {
            var brush = new RadialGradientBrush(new Point(0.5, 0.5), 0.15, 0.15, new Point(0.45, 0.5), Stops) { SpreadMethod = method };
            var padded = GradientSpread.Normalize(brush, box);
            Assert.AreEqual(GradientSpreadMethod.Pad, padded.SpreadMethod);
            for (var y = 3.5; y < box.Height; y += 19)
                for (var x = 3.5; x < box.Width; x += 19)
                {
                    var expected = RadialGradientSampler.Sample(brush, box, new Point(x, y));
                    var actual = RadialGradientSampler.Sample(padded, box, new Point(x, y));
                    Assert.IsTrue(Close(expected, actual), $"{method} at {x},{y}: {expected} vs {actual}");
                }
        }
    }

    [TestMethod]
    public void PadBrushesAreReturnedUnchangedAndAnySizeExpansionCoversEveryAspect()
    {
        var pad = new LinearGradientBrush(Stops);
        Assert.AreSame(pad, GradientSpread.Normalize(pad, new Size(100, 100)));
        var brush = new LinearGradientBrush(new Point(0.3, 0.3), new Point(0.5, 0.6), Stops) { SpreadMethod = GradientSpreadMethod.Repeat };
        var any = (LinearGradientBrush)GradientSpread.NormalizeForAnySize(brush);
        foreach (var box in new[] { new Size(1000, 10), new Size(10, 1000), new Size(300, 200) })
        {
            var original = LinearGradientAxis.Resolve(new Rect(0, 0, box.Width, box.Height), brush);
            var expanded = LinearGradientAxis.Resolve(new Rect(0, 0, box.Width, box.Height), any);
            foreach (var corner in new[] { new Point(0, 0), new Point(box.Width, 0), new Point(0, box.Height), new Point(box.Width, box.Height) })
            {
                double T(LinearGradientAxis a) { var dx = a.End.X - a.Start.X; var dy = a.End.Y - a.Start.Y; return ((corner.X - a.Start.X) * dx + (corner.Y - a.Start.Y) * dy) / (dx * dx + dy * dy); }
                var u = T(expanded);
                Assert.IsTrue(u >= -1e-9 && u <= 1 + 1e-9, $"Corner {corner} of {box} stays inside the expanded gradient (u={u}).");
                Assert.IsTrue(Close(LinearGradientSampler.Sample(brush.GradientStops, GradientSpread.Map(T(original), GradientSpreadMethod.Repeat)),
                    LinearGradientSampler.Sample(any.GradientStops, u)));
            }
        }
    }


    private static bool Close(Color a, Color b) => Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 && Math.Abs(a.B - b.B) <= 2 && Math.Abs(a.A - b.A) <= 2;
}
