using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Targeted cost of the layout-rounding hooks: a full invalidate/measure/arrange of a 2,000-cell stack, rounding off
/// (the default path every application takes) and on.</summary>
[TestClass, DoNotParallelize]
public sealed class LayoutRoundingPerformanceTests
{
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void FullRelayoutOfALargeStack(bool rounding)
    {
        using var root = new DrawingStack();
        if (rounding) EnableRounding(root); // separate method: the probe also runs against framework builds without the property
        for (var row = 0; row < 200; row++)
        {
            var line = new DrawingStack { Orientation = Orientation.Horizontal, Margin = new Thickness(.25) };
            for (var column = 0; column < 10; column++)
                line.Children.Add(new DrawingBorder { Width = 33.3, Height = 17.7, Margin = new Thickness(.4, .3, .2, .1) });
            root.Children.Add(line);
        }
        static void EnableRounding(DrawingStack stack) => stack.UseLayoutRounding = true;
        void Pass(double width)
        {
            root.Measure(width, double.PositiveInfinity);
            root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        }
        for (var i = 0; i < 20; i++) Pass(900 + i % 2); // warm-up; alternating widths force real passes
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        const int Passes = 200;
        for (var i = 0; i < Passes; i++) Pass(900 + i % 2);
        watch.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"PERF rounding={rounding} {watch.Elapsed.TotalMilliseconds / Passes:F3} ms/pass {allocated / Passes} B/pass");
    }
}
