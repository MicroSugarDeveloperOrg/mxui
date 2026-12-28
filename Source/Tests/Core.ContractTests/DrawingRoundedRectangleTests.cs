using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Tests;

[TestClass]
public sealed class DrawingRoundedRectangleTests
{
    private sealed class DummyState : IDrawingState { public void Dispose() { } }

    private sealed class PathOnlyClipContext : IDrawingContext, IPathClipDrawingContext
    {
        public readonly List<Rect> FillRects = [];
        public readonly List<IDrawingPath> FillPaths = [];
        public readonly List<DrawingPath> ClipPaths = [];
        public IDrawingState Save() => new DummyState();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) => ClipPaths.Add(path);
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) => FillPaths.Add(path);
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) => FillRects.Add(bounds);
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }

    private sealed class NativeRoundedContext : IDrawingContext, IPathClipDrawingContext, IRoundedRectangleDrawingContext, IRoundedRectangleClipDrawingContext
    {
        public readonly List<Rect> FillRects = [];
        public readonly List<IDrawingPath> FillPaths = [];
        public readonly List<DrawingPath> ClipPaths = [];
        public readonly List<(Rect Bounds, double Radius)> ClipRoundedRects = [];
        public IDrawingState Save() => new DummyState();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) => ClipPaths.Add(path);
        public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners)
        {
            if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
            ClipRoundedRects.Add((bounds, radius));
            return true;
        }
        public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush) => false;
        public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width) => false;
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) => FillPaths.Add(path);
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) => FillRects.Add(bounds);
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }

    [TestMethod]
    public void SharedFallbackGeometryIsImmutableBoundedAndPreservesUnequalCorners()
    {
        var bounds = new Rect(0, 0, 40, 30); var corners = new CornerRadius(1, 2, 3, 4);
        var first = DrawingRoundedRectangle.GetPath(bounds, corners);
        Assert.AreSame(first, DrawingRoundedRectangle.GetPath(bounds, corners));
        CollectionAssert.AreEqual(new DrawingPathBuilder().AddRoundedRectangle(bounds, corners).Build().Commands.ToArray(), first.Commands.ToArray());
        for (var index = 0; index < 257; index++)
            DrawingRoundedRectangle.GetPath(new Rect(index + 1000, 0, 40, 30), corners);
        Assert.AreNotSame(first, DrawingRoundedRectangle.GetPath(bounds, corners), "Old geometry must be evicted; the cache is not an unbounded page resource store.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingRoundedRectangle.GetPath(bounds, new CornerRadius(double.NaN)));
    }
    [TestMethod]
    public void RadiusMatchesPathClampingAndNeverApproximatesUnequalCorners()
    {
        Assert.IsTrue(DrawingRoundedRectangle.TryResolveUniform(new Rect(0, 0, 20, 10), new CornerRadius(100), out var radius));
        Assert.AreEqual(5d, radius);
        Assert.IsTrue(DrawingRoundedRectangle.TryResolveUniform(new Rect(0, 0, 20, 10), new CornerRadius(-2), out radius));
        Assert.AreEqual(0d, radius);
        Assert.IsFalse(DrawingRoundedRectangle.TryResolveUniform(new Rect(0, 0, 20, 10), new CornerRadius(1, 2, 3, 4), out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingRoundedRectangle.TryResolveUniform(new Rect(0, 0, -1, 2), new CornerRadius(1), out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingRoundedRectangle.TryResolveUniform(new Rect(0, 0, 2, 2), new CornerRadius(double.NaN), out _));
    }
    [TestMethod]
    public void ClipOrPathRoutesUniformToNativeAndFallbackToPath()
    {
        var native = new NativeRoundedContext();
        DrawingRoundedRectangle.ClipOrPath(native, new Rect(0, 0, 40, 20), new CornerRadius(8));
        Assert.AreEqual(1, native.ClipRoundedRects.Count);
        Assert.AreEqual(0, native.ClipPaths.Count);
        Assert.AreEqual(8d, native.ClipRoundedRects[0].Radius);

        DrawingRoundedRectangle.ClipOrPath(native, new Rect(0, 0, 40, 20), new CornerRadius(1, 2, 3, 4));
        Assert.AreEqual(1, native.ClipPaths.Count);

        var pathOnly = new PathOnlyClipContext();
        DrawingRoundedRectangle.ClipOrPath(pathOnly, new Rect(0, 0, 40, 20), new CornerRadius(8));
        Assert.AreEqual(1, pathOnly.ClipPaths.Count);
    }
    [TestMethod]
    public void SolidNonUniformSquareBorderEmitsFourFillRectanglesAndRoundedClipUsesNativeOp()
    {
        var border = new DrawingBorder
        {
            BorderBrush = new SolidColorBrush(Colors.Red),
            BorderThickness = new Thickness(1, 2, 3, 4),
            CornerRadius = new CornerRadius(0),
            Width = 40,
            Height = 20,
        };
        border.Measure(40, 20);
        border.Arrange(new Rect(0, 0, 40, 20));
        var ctx = new NativeRoundedContext();
        border.Draw(ctx);
        Assert.AreEqual(0, ctx.FillPaths.Count);
        Assert.AreEqual(4, ctx.FillRects.Count);

        var clipped = new DrawingBorder
        {
            Background = new SolidColorBrush(Colors.White),
            BorderBrush = new SolidColorBrush(Colors.Black),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Child = new DrawingBorder { Background = new SolidColorBrush(Colors.Blue) },
            Width = 40,
            Height = 20,
        };
        clipped.Measure(40, 20);
        clipped.Arrange(new Rect(0, 0, 40, 20));
        var clipCtx = new NativeRoundedContext();
        clipped.Draw(clipCtx);
        Assert.AreEqual(1, clipCtx.ClipRoundedRects.Count);
        Assert.AreEqual(5d, clipCtx.ClipRoundedRects[0].Radius);
        Assert.AreEqual(0, clipCtx.ClipPaths.Count);
    }
    [TestMethod]
    public void DrawingElementFastPropertyCachesStaySynchronizedAcrossSetAndClear()
    {
        var el = new DrawingBorder();
        Assert.IsTrue(el.IsVisible);
        Assert.IsTrue(el.IsHitTestVisible);
        Assert.IsTrue(el.ClipToBounds);
        Assert.AreEqual(0, el.ZIndex);
        Assert.AreEqual(1d, el.Opacity);
        Assert.AreEqual(DrawingTransform.Identity, el.RenderTransform);
        Assert.AreEqual(0, el.Effects.Count);
        Assert.IsNull(el.Clip);
        Assert.IsNull(el.CacheMode);
        Assert.IsNull(el.Background);
        Assert.IsNull(el.BorderBrush);
        Assert.AreEqual(CornerRadius.Zero, el.CornerRadius);

        el.IsVisible = false;
        el.IsHitTestVisible = false;
        el.ClipToBounds = false;
        el.ZIndex = 7;
        el.Opacity = 0.5;
        el.RenderTransform = DrawingTransform.Translation(4, 5);
        el.Effects = DrawingEffectChain.From([new DrawingBlurEffect(2)]);
        el.Clip = DrawingGeometry.Parse("M 0,0 L 10,0 L 10,10 Z");
        el.CacheMode = new BitmapCache();
        el.Background = new SolidColorBrush(Colors.Blue);
        el.BorderBrush = new SolidColorBrush(Colors.Green);
        el.CornerRadius = new CornerRadius(4);

        Assert.IsFalse(el.IsVisible);
        Assert.IsFalse(el.IsHitTestVisible);
        Assert.IsFalse(el.ClipToBounds);
        Assert.AreEqual(7, el.ZIndex);
        Assert.AreEqual(0.5, el.Opacity);
        Assert.AreEqual(DrawingTransform.Translation(4, 5), el.RenderTransform);
        Assert.AreEqual(1, el.Effects.Count);
        Assert.IsNotNull(el.Clip);
        Assert.IsNotNull(el.CacheMode);
        Assert.IsNotNull(el.Background);
        Assert.IsNotNull(el.BorderBrush);
        Assert.AreEqual(new CornerRadius(4), el.CornerRadius);

        el.ClearValue(DrawingElement.IsVisibleProperty);
        el.ClearValue(DrawingElement.IsHitTestVisibleProperty);
        el.ClearValue(DrawingElement.ClipToBoundsProperty);
        el.ClearValue(DrawingElement.ZIndexProperty);
        el.ClearValue(DrawingElement.OpacityProperty);
        el.ClearValue(DrawingElement.RenderTransformProperty);
        el.ClearValue(DrawingElement.EffectsProperty);
        el.ClearValue(DrawingElement.ClipProperty);
        el.ClearValue(DrawingElement.CacheModeProperty);
        el.ClearValue(DrawingElement.BackgroundProperty);
        el.ClearValue(DrawingElement.BorderBrushProperty);
        el.ClearValue(DrawingElement.CornerRadiusProperty);

        Assert.IsTrue(el.IsVisible);
        Assert.IsTrue(el.IsHitTestVisible);
        Assert.IsTrue(el.ClipToBounds);
        Assert.AreEqual(0, el.ZIndex);
        Assert.AreEqual(1d, el.Opacity);
        Assert.AreEqual(DrawingTransform.Identity, el.RenderTransform);
        Assert.AreEqual(0, el.Effects.Count);
        Assert.IsNull(el.Clip);
        Assert.IsNull(el.CacheMode);
        Assert.IsNull(el.Background);
        Assert.IsNull(el.BorderBrush);
        Assert.AreEqual(CornerRadius.Zero, el.CornerRadius);
    }
}
