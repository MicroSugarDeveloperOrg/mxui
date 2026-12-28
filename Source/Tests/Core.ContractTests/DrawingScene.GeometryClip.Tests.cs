using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    [TestMethod]
    public void GeometryClipFailsExplicitlyOnUnsupportedContextAndRestoresState()
    {
        using var scene = Scene(); using var leaf = new PaintProbe(Colors.Red) { Clip = DrawingGeometry.Rectangle(new Rect(0, 0, 20, 20)) };
        scene.Children.Add(leaf); var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info); leaf.Arrange(new Rect(0, 0, 20, 20));
        try
        {
            Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
            Assert.AreEqual(0, surface.Context.Depth);
            leaf.Clip = DrawingGeometry.Parse(""); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(0, surface.Context.Fills, "Empty clip suppresses the subtree without requiring path capability.");
            leaf.Clip = null; renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(1, surface.Context.Fills);
        }
        finally { renderer.Detach(); }
    }
}
