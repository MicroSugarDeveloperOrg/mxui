using MicroSugar.Mxui.macOS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MacInputRegionProjectionTests
{
    private static WindowInputRegion TopLeft() => new(new WindowShapeRectangle(new Rect(.1, .1, .3, .3)));

    [TestMethod]
    [DataRow(100d, 100d)]
    [DataRow(-1800d, 100d)]
    [DataRow(100d, -1200d)]
    [DataRow(-1800d, -1200d)]
    public void ScreenOriginsDoNotChangeTheAppKitClientProjection(double x, double y)
    {
        var frame = new Rect(x, y, 800, 630); var bounds = new Rect(12, -8, 800, 600);
        // AppKit converts the global screen point to an unflipped local point.
        Assert.IsTrue(MacInputRegionProjection.Contains(TopLeft(), new Point(x + 160, y + 480), frame,
            new Point(172, 472), bounds, flipped: false));
        Assert.IsFalse(MacInputRegionProjection.Contains(TopLeft(), new Point(x + 640, y + 120), frame,
            new Point(652, 112), bounds, flipped: false));
    }

    [TestMethod]
    [DataRow(800d, 600d)]
    [DataRow(1200d, 900d)]
    [DataRow(400d, 300d)]
    public void ResizeUsesCurrentPointBoundsWithoutBackingPixelDimensions(double width, double height)
    {
        Assert.IsTrue(MacInputRegionProjection.Contains(TopLeft(), new Point(-1800 + .2 * width, -900 + .8 * height),
            new Rect(-1800, -900, width, height + 30), new Point(.2 * width, .8 * height), new Rect(0, 0, width, height), false));
    }

    [TestMethod]
    public void FlippedAndUnflippedClientsUseTheSameNormalizedRegion()
    {
        var frame = new Rect(10, 20, 800, 630); var screen = new Point(170, 500); var bounds = new Rect(12, 8, 800, 600);
        Assert.IsTrue(MacInputRegionProjection.Contains(TopLeft(), screen, frame, new Point(172, 128), bounds, true));
        Assert.IsTrue(MacInputRegionProjection.Contains(TopLeft(), screen, frame, new Point(172, 488), bounds, false));
    }

    [TestMethod]
    public void ActualChromeIsKeptButOtherScreensAndFrameEdgesAreNotChrome()
    {
        var frame = new Rect(-800, -600, 800, 630); var bounds = new Rect(0, 0, 800, 600); var empty = new WindowInputRegion();
        Assert.IsTrue(MacInputRegionProjection.Contains(empty, new Point(-400, 15), frame, new Point(400, 615), bounds, false));
        foreach (var outside in new[] { new Point(-801, -100), new Point(0, -100), new Point(-400, 30), new Point(-400, -601) })
            Assert.IsFalse(MacInputRegionProjection.Contains(empty, outside, frame, new Point(400, 615), bounds, false));
        Assert.IsFalse(MacInputRegionProjection.Contains(empty, new Point(-400, -300), frame, new Point(400, 300), bounds, false));
    }

    [TestMethod]
    public void InvalidOrTransientClientGeometryCannotAccidentallyAcceptInput()
    {
        var frame = new Rect(0, 0, 800, 630); var screen = new Point(160, 480);
        foreach (var bounds in new[] { new Rect(0, 0, 0, 600), new Rect(0, 0, 800, 0), new Rect(double.NaN, 0, 800, 600) })
            Assert.IsFalse(MacInputRegionProjection.Contains(TopLeft(), screen, frame, new Point(160, 480), bounds, false));
        Assert.IsFalse(MacInputRegionProjection.Contains(TopLeft(), screen, frame, new Point(double.NaN, 480), new Rect(0, 0, 800, 600), false));
        Assert.IsFalse(MacInputRegionProjection.Contains(TopLeft(), new Point(double.PositiveInfinity, 480), frame,
            new Point(160, 480), new Rect(0, 0, 800, 600), false));
    }

    [TestMethod]
    public void RegionReplayAfterMoveResizeOrReplacementRetainsOriginalMouseOwner()
    {
        var state = new MacMouseInputRegionState(); var epoch = state.BeginMonitoring(); state.Down(0, true);
        var frames = new[] { new Rect(10, 20, 800, 630), new Rect(-1800, -900, 800, 630), new Rect(-1800, -900, 1200, 930) };
        var saved = TopLeft(); var replacement = new WindowInputRegion();
        foreach (var frame in frames)
        foreach (var region in new[] { saved, replacement, saved })
        {
            var geometry = MacInputRegionProjection.Contains(region, new Point(frame.X + 160, frame.Y + 480), frame,
                new Point(160, 480), new Rect(0, 0, frame.Width, frame.Height - 30), false);
            Assert.IsTrue(state.Accepts(1, geometry));
            Assert.IsTrue(state.IsCurrentMonitor(epoch), "Presentation replay must not restart a live monitor.");
        }
        state.Up(0);
        Assert.IsFalse(state.Accepts(0, false));
        Assert.IsTrue(saved.Contains(new Point(.2, .2)), "Replaying must not mutate the retained snapshot.");
    }

    [TestMethod]
    public void ReplayAfterTeardownUsesANewEpochAndCannotResurrectAHeldSequence()
    {
        var state = new MacMouseInputRegionState(); var before = state.BeginMonitoring(); state.Down(1, true);
        state.EndMonitoring(); var after = state.BeginMonitoring();
        Assert.IsFalse(state.IsCurrentMonitor(before)); Assert.IsTrue(state.IsCurrentMonitor(after));
        Assert.IsFalse(state.Accepts(2, true), "Restored geometry must not adopt a button held across hide/teardown.");
        state.Up(1); Assert.IsTrue(state.Accepts(0, true));
        state.Down(1, true); Assert.IsTrue(state.Accepts(2, false));
    }
}
