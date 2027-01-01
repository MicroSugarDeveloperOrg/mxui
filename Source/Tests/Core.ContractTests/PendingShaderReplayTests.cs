using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class PendingShaderReplayTests
{
    [TestMethod]
    public void RecordingAndReplayReportOnlyCurrentPendingScopes()
    {
        var target = new Target();
        var commands = CompositionCommandList.Record(target, context =>
        {
            using var state = ((IShaderEffectLayerDrawingContext)context).PushShaderEffect(new ShaderMathEffect(), new Rect(0, 0, 8, 8), null, 4096);
            Assert.IsInstanceOfType<PendingShaderState>(state);
        });
        Assert.IsNotNull(commands);
        Assert.IsTrue(commands.ReplayWithPendingShaders(target));
        target.Pending = false;
        Assert.IsFalse(commands.ReplayWithPendingShaders(target));
        target.Pending = true;
        Assert.IsTrue(commands.ReplayWithPendingShaders(target));
        Assert.AreEqual(4, target.Closed);
    }

    private sealed class Target : IShaderEffectLayerDrawingContext, IBrushDrawingContext, IImageSamplingDrawingContext,
        IImageBrushDrawingContext, IStyledStrokeDrawingContext, IPathClipDrawingContext, ITextDrawingContext,
        ITextLayoutContext, ITextStrokeDrawingContext, IOpacityLayerDrawingContext, IRasterEffectLayerDrawingContext
    {
        public bool Pending = true;
        public int Closed;
        public bool SupportsShaderEffects => true;
        private sealed class State(Target target) : IDrawingState { public void Dispose() => target.Closed++; }
        public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect element, Rect? bounds, long budget)
            => Pending ? new PendingShaderState(new State(this)) : new State(this);
        public IDrawingState Save() => throw new NotSupportedException();
        public IDrawingState PushOpacity(double opacity) => throw new NotSupportedException();
        public IDrawingState PushBlur(double sigma, long budget) => throw new NotSupportedException();
        public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budget) => throw new NotSupportedException();
        public void ConcatTransform(DrawingTransform transform) => throw new NotSupportedException();
        public void ClipRectangle(Rect bounds) => throw new NotSupportedException();
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) => throw new NotSupportedException();
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => throw new NotSupportedException();
        public void FillRectangle(Rect bounds, Color color) => throw new NotSupportedException();
        public void FillEllipse(Rect bounds, Color color) => throw new NotSupportedException();
        public void DrawLine(Point start, Point end, Color color, double width = 1) => throw new NotSupportedException();
        public void FillRectangle(Rect bounds, Brush brush) => throw new NotSupportedException();
        public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero) => throw new NotSupportedException();
        public void FillRectangle(Rect bounds, DrawingImageBrush brush) => throw new NotSupportedException();
        public void FillPath(DrawingPath path, Rect bounds, DrawingImageBrush brush, DrawingFillRule rule = DrawingFillRule.NonZero) => throw new NotSupportedException();
        public void DrawImage(DrawingImage image, Rect source, Rect destination) => throw new NotSupportedException();
        public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling) => throw new NotSupportedException();
        public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style) => throw new NotSupportedException();
        public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero) => throw new NotSupportedException();
        public void DrawText(string text, Point origin, Color color, FontDescriptor? style = null) => throw new NotSupportedException();
        public TextLayout CreateTextLayout(TextLayoutRequest request) => throw new NotSupportedException();
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => throw new NotSupportedException();
        public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style) => throw new NotSupportedException();
    }
}
