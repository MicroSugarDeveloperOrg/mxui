using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingBrushMaskRoutingContractTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void NativeBrushMasksAreNotAppliedTwiceAndDeclinedBrushesUseOrdinaryLayers(bool native)
    {
        using var owner = new DrawingBorder { OpacityMask = Brushes.Black, BlendMode = DrawingBlendMode.Multiply };
        owner.Arrange(new Rect(0, 0, 100, 80)); var context = new Context { Native = native };
        var scope = DrawingBlendLayerScope.Begin(context, owner, new Rect(0, 0, 100, 80), 100000)!;
        context.FillRectangle(new Rect(0, 0, 100, 80), Colors.Red);
        scope.Dispose(); scope.Dispose();
        Assert.AreEqual(1, context.NativeAttempts);
        Assert.AreEqual(new Rect(0, 0, 100, 80), context.MaskBounds);
        Assert.AreEqual(DrawingBlendMode.Multiply, context.Mode);
        Assert.AreEqual(native ? 0 : 2, context.Blends.Count);
        Assert.AreEqual(native ? 1 : 2, context.Fills);
        Assert.AreEqual(0, context.Depth);
        if (!native) CollectionAssert.AreEqual(new[] { DrawingBlendMode.Multiply, DrawingBlendMode.DestinationIn }, context.Blends);
    }

    [TestMethod]
    public void NativeMaskFailureStartsNoFallbackOrUnbalancedState()
    {
        using var owner = new DrawingBorder { OpacityMask = Brushes.Black };
        owner.Arrange(new Rect(0, 0, 100, 80)); var context = new Context { Fail = true };
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingBlendLayerScope.Begin(context, owner, null, 100000));
        Assert.AreEqual(0, context.Depth); Assert.AreEqual(0, context.Blends.Count);
    }

    private sealed class Context : IBrushMaskDrawingContext
    {
        internal bool Native, Fail;
        internal int NativeAttempts, Depth, Fills;
        internal Rect MaskBounds;
        internal DrawingBlendMode Mode;
        internal readonly List<DrawingBlendMode> Blends = new();
        public IDrawingState? TryPushMaskedLayer(Brush mask, Rect maskBounds, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
        {
            NativeAttempts++; MaskBounds = maskBounds; Mode = blendMode;
            if (Fail) throw new InvalidOperationException("mask");
            return Native ? Save() : null;
        }
        public bool SupportsBlendMode(DrawingBlendMode mode) => true;
        public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode mode, Rect? bounds, long budgetBytes)
        { Blends.Add(mode); return Save(); }
        public IDrawingState Save() { Depth++; return new State(this); }
        private sealed class State(Context owner) : IDrawingState
        { private bool _closed; public void Dispose() { if (_closed) return; _closed = true; owner.Depth--; } }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Fills++;
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
}
