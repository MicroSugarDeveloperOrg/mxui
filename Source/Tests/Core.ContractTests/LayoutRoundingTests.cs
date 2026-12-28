using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using Tree = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Layoutable.UseLayoutRounding: opt-in, inherited, rounds to the scene's device pixels.</summary>
[TestClass]
public sealed class LayoutRoundingTests
{
    private static (DrawingPanel Host, DrawingPanel Child) Build(Tree tree, bool rounding)
    {
        var host = new DrawingPanel { UseLayoutRounding = rounding };
        var child = new DrawingPanel
        {
            Width = 10.5, Height = 7.2, Margin = new Thickness(.3, .4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        host.Children.Add(child); tree.Scene.Children.Add(host);
        Layout(child);
        return (host, child);
    }
    private static void Layout(DrawingPanel element) { element.Measure(100, 100); element.Arrange(new Rect(0, 0, 100, 100)); }
    private static bool OnPixel(double value, double scale) => Math.Abs(value * scale - Math.Round(value * scale)) < 1e-9;

    [TestMethod]
    public void OffByDefaultKeepsFractionalLayout()
    {
        using var tree = new Tree(1.5);
        var (host, child) = Build(tree, rounding: false);
        Assert.IsFalse(new DrawingPanel().UseLayoutRounding);
        Assert.AreEqual(new Rect(.3, .4, 10.5, 7.2), child.LayoutRect, child.LayoutRect + " desired " + child.DesiredSize);
        Assert.AreEqual(10.8, child.DesiredSize.Width, 1e-9); Assert.AreEqual(7.6, child.DesiredSize.Height, 1e-9);
        host.Dispose(); child.Dispose();
    }

    [TestMethod]
    public void InheritedRoundingAlignsEdgesToDevicePixelsAndFollowsDpiChanges()
    {
        using var tree = new Tree(1.5);
        var (host, child) = Build(tree, rounding: true);
        Assert.IsTrue(child.UseLayoutRounding, "Inherited from the host.");
        var rect = child.LayoutRect;
        Assert.IsTrue(OnPixel(rect.X, 1.5) && OnPixel(rect.Y, 1.5) && OnPixel(rect.X + rect.Width, 1.5) && OnPixel(rect.Y + rect.Height, 1.5), rect.ToString());
        Assert.IsTrue(OnPixel(child.DesiredSize.Width, 1.5) && OnPixel(child.DesiredSize.Height, 1.5));
        Assert.IsTrue(child.DesiredSize.Width >= 10.8 && child.DesiredSize.Height >= 7.6, "Desired sizes round up: " + child.DesiredSize);

        tree.Renderer.Resize(new RenderSurfaceInfo(new Size(160, 120), 320, 240, 2, 1));
        Layout(child);
        rect = child.LayoutRect;
        Assert.AreEqual(new Rect(.5, .5, 10.5, 7), rect, "A DPI change re-rounds unchanged constraints: " + rect);
        host.UseLayoutRounding = false; Layout(child);
        Assert.AreEqual(.3, child.LayoutRect.X, 1e-9, "Turning the inherited value off restores fractional layout.");
        host.Dispose(); child.Dispose();
    }
}
