using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingPixelEffectTests
{
    private sealed class Spread : DrawingPixelEffect
    {
        internal int Calls; internal byte[]? Seen;
        public override Rect GetSourceBounds(Rect bounds) => new(bounds.X - 2, bounds.Y - 2, bounds.Width + 4, bounds.Height + 4);
        protected override void Process(DrawingPixelEffectContext context)
        {
            Calls++; Seen = context.Source.ToArray(); Assert.AreEqual(0, context.Destination.ToArray().Max(value => (int)value));
            for (var i = 0; i < context.Destination.Length; i += 4) { context.Destination[i] = 255; context.Destination[i + 3] = 128; }
        }
    }

    [TestMethod]
    public void AnApplicationEffectIsFoundAndItsBoundsAreUsed()
    {
        using var scene = new DrawingScene(null); var effect = new Spread();
        Assert.IsTrue(scene.EffectHandlers.TryGet(effect, out var handler)); Assert.IsTrue(handler.IsRaster);
        Assert.IsTrue(handler.TryExpandBounds(effect, new Rect(10, 10, 20, 20), out var bounds)); Assert.AreEqual(new Rect(8, 8, 24, 24), bounds);
    }

    [TestMethod]
    public void PixelsArePremultipliedInBothDirections()
    {
        var effect = new Spread(); var source = DrawingImage.FromRgba32(1, 1, [200, 100, 0, 128]);
        var result = DrawingPixelEffects.Apply(source, effect, 1).CopyRgba32Pixels();
        CollectionAssert.AreEqual(new byte[] { 100, 50, 0, 128 }, effect.Seen);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 128 }, result, "A color above its alpha is limited to it.");
        CollectionAssert.AreEqual(new byte[] { 0, 0, 128, 128 }, DrawingPixelEffects.Run(effect, [0, 50, 100, 128], 1, 1, 1, bgra: true));
        CollectionAssert.AreEqual(new byte[] { 100, 50, 0, 128 }, effect.Seen, "Blue first in the back end, red first in the effect.");
        Assert.AreEqual(2, effect.Calls);
        Assert.AreEqual(1.5, DrawingPixelEffects.ScaleOf(1.5, 0, 0, 1.5), 1e-9); Assert.AreEqual(2, DrawingPixelEffects.ScaleOf(0, 2, -2, 0), 1e-9);
    }

    [TestMethod]
    public void BackendsWithoutPixelReadbackDrawOriginalContentWithoutThrowing()
    {
        var context = new NoPixelContext();
        using var scene = new DrawingScene(null);
        var effect = new Spread();
        Assert.IsTrue(scene.EffectHandlers.TryGet(effect, out var handler));
        using (handler.Push(effect, context, 1 << 20, new Rect(0, 0, 20, 20)))
            context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Red);
        Assert.AreEqual(1, context.Fills);
        Assert.AreEqual(0, effect.Calls);
    }

    private sealed class NoPixelContext : IDrawingContext
    {
        internal int Fills;
        private sealed class State : IDrawingState { public void Dispose() { } }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Fills++;
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        public void DrawImage(DrawingImage image, Rect source, Rect destination) { }
        public void DrawText(string text, Point origin, Color color, string? fontFamily = null, double fontSize = 14, bool bold = false, bool italic = false) { }
    }
}
