using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal static class BuiltInDrawingEffectHandlers
{
    internal static DrawingEffectRegistry Create()
    {
        var registry = new DrawingEffectRegistry();
        registry.Register<DrawingOpacityEffect>(new OpacityHandler());
        registry.Register<DrawingClipEffect>(new ClipHandler());
        registry.Register<DrawingBlurEffect>(new BlurHandler());
        registry.Register<DrawingDropShadowEffect>(new ShadowHandler());
        registry.Register<DrawingColorMatrixEffect>(new ColorMatrixHandler());
        registry.Register<DrawingComponentTransferEffect>(new ComponentTransferHandler());
        registry.Register<DrawingPixelEffect>(new PixelHandler());
        registry.Register<DrawingShaderEffect>(new ShaderHandler());
        return registry;
    }

    // per-pixel color filters. The ink keeps its bounds, unless the filter turns transparent black into
    // a visible color; then the bounds cannot be proven and the scene repaints the whole layer.
    private sealed class ColorMatrixHandler : DrawingEffectHandler<DrawingColorMatrixEffect>
    {
        public override int LayerCount => 1;
        public override bool IsRaster => true;
        protected override bool TryExpandBounds(DrawingColorMatrixEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = sourceBounds; return !DrawingColorFilterKernels.AffectsTransparent(effect.Matrix); }
        protected override IDrawingState Push(DrawingColorMatrixEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
            => ColorFilters(context).PushColorMatrix(effect.Matrix, effect.Interpolation,
                DrawingColorFilterKernels.AffectsTransparent(effect.Matrix) ? null : sourceBounds, budgetBytes);
    }

    private sealed class ComponentTransferHandler : DrawingEffectHandler<DrawingComponentTransferEffect>
    {
        public override int LayerCount => 1;
        public override bool IsRaster => true;
        protected override bool TryExpandBounds(DrawingComponentTransferEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = sourceBounds; return !DrawingColorFilterKernels.AffectsTransparent(effect.Transfer); }
        protected override IDrawingState Push(DrawingComponentTransferEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
            => ColorFilters(context).PushComponentTransfer(effect.Transfer, effect.Interpolation,
                DrawingColorFilterKernels.AffectsTransparent(effect.Transfer) ? null : sourceBounds, budgetBytes);
    }

    internal sealed class ShaderHandler : DrawingEffectHandler<DrawingShaderEffect>
    {
        private sealed class PassThrough : IDrawingState
        {
            internal static readonly PassThrough Instance = new();
            public void Dispose() { }
        }

        public override int LayerCount => 1;
        public override bool IsRaster => true;
        protected override bool TryExpandBounds(DrawingShaderEffect effect, Rect source, out Rect bounds)
        {
            var p = effect.Padding;
            bounds = new Rect(source.X - p.Left, source.Y - p.Top,
                source.Width + p.Left + p.Right, source.Height + p.Top + p.Bottom);
            return true;
        }

        protected override IDrawingState Push(DrawingShaderEffect effect, IDrawingContext context, long budgetBytes, Rect? sourceBounds)
            => Begin(effect, context, budgetBytes, sourceBounds, sourceBounds ?? default);

        internal static IDrawingState Begin(DrawingShaderEffect effect, IDrawingContext context,
            long budgetBytes, Rect? layerBounds, Rect elementBounds)
            => context is IShaderEffectLayerDrawingContext { SupportsShaderEffects: true } layer
                ? layer.PushShaderEffect(effect, elementBounds, layerBounds, budgetBytes)
                : PassThrough.Instance;
    }

    private sealed class PixelHandler : DrawingEffectHandler<DrawingPixelEffect>
    {
        public override int LayerCount => 1;
        public override bool IsRaster => true;
        protected override bool TryExpandBounds(DrawingPixelEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = DrawingEffectBounds.Union(sourceBounds, effect.GetSourceBounds(sourceBounds)); return true; }
        protected override IDrawingState Push(DrawingPixelEffect effect, IDrawingContext context, long budgetBytes, Rect? sourceBounds)
        {
            var layer = context as IPixelEffectLayerDrawingContext ?? throw new NotSupportedException("This drawing backend does not support pixel effects.");
            return layer.PushPixelEffect(effect, sourceBounds is Rect ink ? DrawingEffectBounds.Union(ink, effect.GetSourceBounds(ink)) : null, budgetBytes);
        }
    }

    private static IColorFilterLayerDrawingContext ColorFilters(IDrawingContext context)
        => context as IColorFilterLayerDrawingContext ?? throw new NotSupportedException(
            "This drawing backend does not support color filter layers.");

    private sealed class OpacityHandler : DrawingEffectHandler<DrawingOpacityEffect>
    {
        public override int LayerCount => 1;
        public override bool IsRaster => false;
        public override bool AffectsDescendantDamage => false;
        public override bool NeedsExpandedDamageBounds => false;
        protected override bool SuppressesDrawing(DrawingOpacityEffect effect) => effect.Opacity == 0;
        protected override bool TryExpandBounds(DrawingOpacityEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = sourceBounds; return true; }
        protected override IDrawingState Push(DrawingOpacityEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
            => sourceBounds is Rect ink && context is IBoundedOpacityLayerDrawingContext bounded
                ? bounded.PushOpacity(effect.Opacity, ink)
                : (context as IOpacityLayerDrawingContext ?? throw new NotSupportedException(
                    "This drawing backend does not support composited opacity effects.")).PushOpacity(effect.Opacity);
    }

    private sealed class ClipHandler : DrawingEffectHandler<DrawingClipEffect>
    {
        public override int LayerCount => 0;
        public override bool IsRaster => false;
        public override bool AffectsDescendantDamage => false;
        public override bool NeedsExpandedDamageBounds => false;
        protected override bool ContainsPoint(DrawingClipEffect effect, Point point) => effect.Bounds.Contains(point.X, point.Y);
        protected override bool TryExpandBounds(DrawingClipEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = DrawingEffectBounds.Intersect(sourceBounds, effect.Bounds); return true; }
        protected override IDrawingState Push(DrawingClipEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
        {
            var state = context.Save();
            try { context.ClipRectangle(effect.Bounds); return state; }
            catch { try { state.Dispose(); } catch { /* Preserve the setup failure. */ } throw; }
        }
    }

    private sealed class BlurHandler : DrawingEffectHandler<DrawingBlurEffect>
    {
        public override int LayerCount => 1;
        public override bool IsRaster => true;
        protected override bool TryExpandBounds(DrawingBlurEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = DrawingEffectBounds.Inflate(sourceBounds, 3 * effect.Sigma + 2); return true; }
        protected override IDrawingState Push(DrawingBlurEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
            => Push(effect, context, budgetBytes, sourceBounds, default);
        protected override IDrawingState Push(DrawingBlurEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
        {
            var raster = context as IRasterEffectLayerDrawingContext ?? throw new NotSupportedException(
                "This drawing backend does not support blur layers.");
            return sourceBounds is Rect bounds
                ? raster switch
                {
                    IElementKeyedRasterEffectLayerDrawingContext keyed => keyed.PushBlur(effect.Sigma, budgetBytes, bounds, key),
                    IBoundedRasterEffectLayerDrawingContext bounded => bounded.PushBlur(effect.Sigma, budgetBytes, bounds),
                    _ => raster.PushBlur(effect.Sigma, budgetBytes),
                }
                : raster is IUnboundedElementKeyedRasterEffectLayerDrawingContext unbounded
                    ? unbounded.PushBlur(effect.Sigma, budgetBytes, key)
                    : raster.PushBlur(effect.Sigma, budgetBytes);
        }
    }

    private sealed class ShadowHandler : DrawingEffectHandler<DrawingDropShadowEffect>
    {
        public override int LayerCount => 1;
        public override bool IsRaster => true;
        protected override bool TryExpandBounds(DrawingDropShadowEffect effect, Rect sourceBounds, out Rect bounds)
        {
            var shadow = DrawingEffectBounds.Inflate(new Rect(sourceBounds.X + effect.OffsetX,
                sourceBounds.Y + effect.OffsetY, sourceBounds.Width, sourceBounds.Height), 3 * effect.Sigma + 2);
            bounds = DrawingEffectBounds.Union(sourceBounds, shadow);
            return true;
        }
        protected override IDrawingState Push(DrawingDropShadowEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
            => Push(effect, context, budgetBytes, sourceBounds, default);
        protected override IDrawingState Push(DrawingDropShadowEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
        {
            var raster = context as IRasterEffectLayerDrawingContext ?? throw new NotSupportedException(
                "This drawing backend does not support drop-shadow layers.");
            return sourceBounds is Rect bounds
                ? raster switch
                {
                    IElementKeyedRasterEffectLayerDrawingContext keyed => keyed.PushDropShadow(effect.Sigma, effect.OffsetX, effect.OffsetY, effect.Color, budgetBytes, bounds, key),
                    IBoundedRasterEffectLayerDrawingContext bounded => bounded.PushDropShadow(effect.Sigma, effect.OffsetX, effect.OffsetY, effect.Color, budgetBytes, bounds),
                    _ => raster.PushDropShadow(effect.Sigma, effect.OffsetX, effect.OffsetY, effect.Color, budgetBytes),
                }
                : raster is IUnboundedElementKeyedRasterEffectLayerDrawingContext unbounded
                    ? unbounded.PushDropShadow(effect.Sigma, effect.OffsetX, effect.OffsetY, effect.Color, budgetBytes, key)
                    : raster.PushDropShadow(effect.Sigma, effect.OffsetX, effect.OffsetY, effect.Color, budgetBytes);
        }
    }
}
