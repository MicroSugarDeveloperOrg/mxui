using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Uses optional brush capabilities when present and a stable representative color otherwise.</summary>
internal static partial class DrawingBrushPainter
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DrawingPath,StrokeMask> StrokeMasks=new();
    private sealed class StrokeMask { internal DrawingStrokeStyle? Style; internal DrawingPath? Path; }
    /// <summary>A uniform color ignores the brush transform, so its opacity folds into the color.</summary>
    internal static Color SolidColor(SolidColorBrush brush)
    {
        var color=brush.Color;
        return brush.Opacity==1?color:Color.FromArgb((byte)Math.Round(color.A*brush.Opacity),color.R,color.G,color.B);
    }
    /// <summary>The same paint without composition when it is a uniform color; other brushes are returned unchanged.</summary>
    internal static Brush FlattenSolid(Brush brush)=>brush is SolidColorBrush{HasComposition:true} solid?new SolidColorBrush(SolidColor(solid)):brush;

    // IDrawingContext.StrokePath draws exactly this style: solid, flat caps and round joins.
    private static bool IsPlain(DrawingStrokeStyle style)=>style.Cap==DrawingLineCap.Flat&&style.Join==DrawingLineJoin.Round&&style.DashPattern.Count==0;

    /// <summary>Null brush bounds map the brush to the stroked outline, line width included.</summary>
    internal static void StrokePath(IDrawingContext context,DrawingPath path,Rect? brushBounds,Brush brush,DrawingStrokeStyle style)
    {
        if(brush is SolidColorBrush solid)
        {
            var color=SolidColor(solid);
            if(color.A==0)return;
            if(context is IStyledStrokeDrawingContext styled){styled.StrokePath(path,color,style);return;}
            if(IsPlain(style)){context.StrokePath(path,color,style.Width);return;}
            context.FillPath(Outline(path,style),color,DrawingFillRule.NonZero);
            return;
        }
        var mask=Outline(path,style);
        if((brushBounds??mask.Bounds) is Rect bounds)FillPath(context,mask,bounds,brush,DrawingFillRule.NonZero);
    }
    private static DrawingPath Outline(DrawingPath path,DrawingStrokeStyle style)
    {
        var cache=StrokeMasks.GetValue(path,static _=>new());
        lock(cache)
        {
            var previous=cache.Style;
            if(cache.Path is null||previous is null||previous.Width!=style.Width||previous.Cap!=style.Cap||previous.Join!=style.Join||previous.MiterLimit!=style.MiterLimit||
                previous.DashOffset!=style.DashOffset||!previous.DashPattern.SequenceEqual(style.DashPattern))
            { cache.Path=path.StrokeToFillPath(style); cache.Style=style; }
            return cache.Path;
        }
    }
    internal static Color FallbackColor(Brush brush) => brush switch
    {
        DrawingLayoutBrush layout => FallbackColor(layout.Paint),
        DrawingPlacedBrush placed => FallbackColor(placed.Paint),
        DrawingLayeredBrush layers => LayerColor(layers),
        DrawingTileBrush => default,
        SolidColorBrush solid => solid.Color,
        LinearGradientBrush linear when linear.GradientStops.Count > 0 => linear.GradientStops[0].Color,
        RadialGradientBrush radial when radial.GradientStops.Count > 0 => radial.GradientStops[0].Color,
        DrawingImageBrush image => image.FallbackColor,
        DrawingSampledGradientBrush gradient => gradient.Sample(Point.Zero),
        _ => Colors.Black
    };
    private static Color LayerColor(DrawingLayeredBrush layers)
    {
        foreach (var layer in layers.Layers)
        { var color = FallbackColor(layer); if (color.A != 0) return color; }
        return Colors.Transparent;
    }

    internal static void FillRectangle(IDrawingContext context, Rect bounds, Brush brush)
    {
        if (bounds.IsEmpty) return;
        if (brush.HasComposition) { FillComposed(context, null, bounds, default, brush, DrawingFillRule.NonZero); return; }
        if (brush is DrawingLayoutBrush definition) brush = definition.Resolve(null);
        if (brush is DrawingPlacedBrush background) { background.Draw(context, bounds); return; }
        if (brush is DrawingLayeredBrush layers)
        {
            for (var index = layers.Layers.Count - 1; index >= 0; index--) FillRectangle(context, bounds, layers.Layers[index]);
            return;
        }
        if (brush is DrawingTileBrush) { FillPathCore(context, DrawingRoundedRectangle.GetPath(bounds, default), bounds, brush, DrawingFillRule.NonZero); return; }
        brush = Resolve(context, bounds, brush);
        if (brush is SolidColorBrush solid)
        {
            if (solid.Color.A != 0) context.FillRectangle(bounds, solid.Color);
            return;
        }
        if (brush is DrawingImageBrush image && context is IImageBrushDrawingContext imageContext)
        {
            try { imageContext.FillRectangle(bounds, image); return; }
            catch (NotSupportedException) { }
        }
        if (brush is LinearGradientBrush or RadialGradientBrush && context is IBrushDrawingContext brushContext)
        {
            try { brushContext.FillRectangle(bounds, brush); return; }
            catch (NotSupportedException) { }
        }
        context.FillRectangle(bounds, FallbackColor(brush));
    }
    internal static void FillRoundedRectangle(IDrawingContext context, Rect bounds, CornerRadius corners, Brush brush)
    {
        if (bounds.IsEmpty) return;
        if (brush.HasComposition) { FillComposed(context, null, bounds, corners, brush, DrawingFillRule.NonZero); return; }
        if (brush is DrawingLayoutBrush definition) brush = definition.Resolve(null);
        if (brush is DrawingPlacedBrush background)
        { background.Draw(context, bounds, corners); return; }
        if (brush is DrawingLayeredBrush layers)
        {
            for (var index = layers.Layers.Count - 1; index >= 0; index--) FillRoundedRectangle(context, bounds, corners, layers.Layers[index]);
            return;
        }
        if (brush is DrawingTileBrush) { FillPathCore(context, DrawingRoundedRectangle.GetPath(bounds, corners), bounds, brush, DrawingFillRule.NonZero); return; }
        brush = Resolve(context, bounds, brush);
        if (brush is SolidColorBrush { Color.A: 0 }) return;
        if (context is IRoundedRectangleDrawingContext native)
        {
            try { if (native.TryFillRoundedRectangle(bounds, corners, brush)) return; }
            catch (NotSupportedException) { }
        }
        FillPath(context, DrawingRoundedRectangle.GetPath(bounds, corners), bounds, brush);
    }
    internal static void FillEllipse(IDrawingContext context, Rect bounds, Brush brush)
    {
        if (brush is SolidColorBrush { HasComposition: false } solid)
        { if (solid.Color.A != 0) context.FillEllipse(bounds, solid.Color); }
        else if (bounds.Width == bounds.Height) FillRoundedRectangle(context, bounds, new CornerRadius(bounds.Width / 2), brush);
        else
        {
            // A uniform radius would clamp to half the shorter side and draw a capsule.
            double x = bounds.Width / 2, y = bounds.Height / 2;
            FillRoundedRectangle(context, bounds, new CornerRadius(x, x, x, x, y, y, y, y), brush);
        }
    }

    internal static void FillPath(IDrawingContext context, DrawingPath path, Rect bounds, Brush brush,
        DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        if (bounds.IsEmpty) return;
        if (brush.HasComposition) { FillComposed(context, path, bounds, default, brush, fillRule); return; }
        FillPathCore(context, path, bounds, brush, fillRule);
    }
    /// <summary>FillPath without the composition check (the residual path of FillComposed draws the brush itself).</summary>
    private static void FillPathCore(IDrawingContext context, DrawingPath path, Rect bounds, Brush brush, DrawingFillRule fillRule)
    {
        if (brush is DrawingLayoutBrush definition) brush = definition.Resolve(null);
        if (brush is DrawingPlacedBrush background)
        {
            if (context is not IPathClipDrawingContext clip) throw new NotSupportedException("Positioned backgrounds require path clipping for shaped fills.");
            using var state = context.Save(); clip.ClipPath(path, fillRule); background.Draw(context, bounds); return;
        }
        if (brush is DrawingLayeredBrush layers)
        {
            for (var index = layers.Layers.Count - 1; index >= 0; index--) FillPath(context, path, bounds, layers.Layers[index], fillRule);
            return;
        }
        if (brush is DrawingTileBrush tiles)
        {
            using var tileState = context.Save();
            if (context is IPathClipDrawingContext tileClip) tileClip.ClipPath(path, fillRule); else context.ClipRectangle(path.Bounds ?? bounds);
            tiles.Paint(context, bounds, path.Bounds ?? bounds);
            return;
        }
        brush = Resolve(context, bounds, brush);
        // Transparent paint still participates in hit testing and damage, but
        // source-over ink contributes no pixels. Unknown brushes keep dispatching.
        if (brush is SolidColorBrush solid)
        {
            if (solid.Color.A != 0) context.FillPath(path, solid.Color, fillRule);
            return;
        }
        if (brush is DrawingImageBrush image && context is IImageBrushDrawingContext imageContext)
        {
            try { imageContext.FillPath(path, bounds, image, fillRule); return; }
            catch (NotSupportedException) { }
        }
        if (brush is LinearGradientBrush or RadialGradientBrush && context is IBrushDrawingContext brushContext)
        {
            try { brushContext.FillPath(path, bounds, brush, fillRule); return; }
            catch (NotSupportedException) { }
        }
        context.FillPath(path, FallbackColor(brush), fillRule);
    }
    private static Brush Resolve(IDrawingContext context, Rect bounds, Brush brush)
        => brush is DrawingSampledGradientBrush gradient
            ? gradient.Rasterize(new Size(bounds.Width, bounds.Height), context is IDrawingRasterScaleContext density ? density.RasterScale : new Point(1, 1))
            : brush;
}
