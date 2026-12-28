using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class IndependentScrollWindowTests
{
    private static readonly Size Viewport = new(260, 200);
    private static Rect Plan(Point offset, Point velocity, double width = 260, double height = 9600, bool list = true, long budget = 64L << 20, long other = 0, double scale = 1)
    {
        var window = IndependentScrollWindow.Plan(offset, velocity, Viewport, new(width, height), 8, list, scale, scale, other, budget);
        // The motion itself checks that the window holds the viewport.
        _ = new IndependentScrollAnimation(offset, velocity, new(Math.Max(0, width - 260), Math.Max(0, height - 200)), window, Viewport);
        return window;
    }
    /// <summary>Windows a fling needs until it stops.</summary>
    private static int Windows(Func<Point, Point, Rect> plan, double velocity, double maximum = 9400)
    {
        var offset = new Point(0, 3000); var speed = new Point(0, velocity);
        for (var count = 1; ; count++)
        {
            var motion = new IndependentScrollAnimation(offset, speed, new(0, maximum), plan(offset, speed), Viewport);
            var time = TimeSpan.Zero; var sample = motion.Sample(time); while (!sample.NeedsContent && !sample.IsCompleted) sample = motion.Sample(time += TimeSpan.FromMilliseconds(1));
            if (sample.IsCompleted) return count; offset = sample.Offset; speed = sample.Velocity; Assert.IsTrue(count < 50);
        }
    }
    private static Rect Centered(Point at, Point velocity) => new(0, at.Y - 100, 260, 400);

    [TestMethod]
    [DataRow(1000d, 1)] [DataRow(-1000d, 1)] [DataRow(4000d, 1)] [DataRow(-4000d, 1)] [DataRow(16000d, 4)]
    public void AFlingChangesItsWindowRarely(double velocity, int expected)
    {
        Assert.AreEqual(expected, Windows((at, speed) => Plan(at, speed), velocity));
        Assert.IsTrue(expected < Windows(Centered, velocity), "The centered window needed more.");
    }
    [TestMethod]
    public void TheWindowLiesInTheDirectionOfTheMotionWithAQuarterBehind()
    {
        Assert.AreEqual(new Rect(0, 950, 260, 850), Plan(new(0, 1000), new(0, 9000)));
        Assert.AreEqual(new Rect(0, 400, 260, 850), Plan(new(0, 1000), new(0, -9000)));
        var shortFling = Plan(new(0, 1000), new(0, 405)); Assert.AreEqual(new Rect(0, 950, 260, 400), shortFling); // Never less than before.
        Assert.AreEqual(new Rect(0, 1000, 260, 200), Plan(new(0, 1000), new(0, 3)));
        var across = Plan(new(1000, 0), new(9000, 0), 9600, 200, list: false); Assert.AreEqual(new Rect(935, 0, 1105, 200), across);
        var both = Plan(new(1000, 1000), new(9000, -9000), 9600, 9600, list: false); Assert.AreEqual(new Rect(935, 400, 1105, 850), both);
    }
    [TestMethod]
    public void TheEndsOfTheDocumentKeepTheWindowInside()
    {
        Assert.AreEqual(new Rect(0, 0, 260, 850), Plan(new(0, 20), new(0, 9000)));
        Assert.AreEqual(new Rect(0, 0, 260, 400), Plan(new(0, 0), new(0, -9000)));
        Assert.AreEqual(new Rect(0, 0, 260, 550), Plan(new(0, 300), new(0, -9000)));
        Assert.AreEqual(new Rect(0, 9200, 260, 400), Plan(new(0, 9400), new(0, 9000)));
        Assert.AreEqual(new Rect(0, 9050, 260, 550), Plan(new(0, 9100), new(0, 9000)));
        Assert.AreEqual(new Rect(0, 0, 260, 300), Plan(new(0, 50), new(0, 9000), height: 300));
    }
    [TestMethod]
    public void TheBudgetShrinksTheWindowToTheFormerSizeAndNoFurther()
    {
        Assert.AreEqual(400d, Plan(new(0, 1000), new(0, 9000), budget: 260 * 400 * 12).Height, .01);
        Assert.AreEqual(400d, Plan(new(0, 1000), new(0, 9000), budget: 1).Height, .01);
        var part = Plan(new(0, 1000), new(0, 9000), budget: 260 * 600 * 12 + 5000, other: 5000); Assert.AreEqual(600d, part.Height, 1.01); Assert.AreEqual(950d, part.Y);
        Assert.AreEqual(600d, Plan(new(0, 1000), new(0, 9000), budget: 260 * 600 * 12 * 4, scale: 2).Height, 1.01, "The budget counts physical pixels.");
        var both = Plan(new(1000, 1000), new(9000, 9000), 9600, 9600, list: false, budget: 800 * 600 * 12);
        Assert.IsTrue(both.Width * both.Height * 12 <= 800 * 600 * 12 && both.Width > 520 && both.Height > 400);
    }
}
