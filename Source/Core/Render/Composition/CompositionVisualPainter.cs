namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Portable, session-only replay. No hidden GPU claim or retained IDrawingContext.</summary>
public static class CompositionVisualPainter
{
    public static void Draw(IDrawingContext context, CompositionVisual visual, RenderSurfaceInfo? info = null,
        long layerBudgetBytes = 256L * 1024 * 1024, int activeLayers = 0)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (visual is null) throw new ArgumentNullException(nameof(visual));
        if (layerBudgetBytes <= 0 || activeLayers < 0) throw new ArgumentOutOfRangeException(nameof(layerBudgetBytes));
        Draw(context, visual, info, layerBudgetBytes, activeLayers, 0);
    }
    internal static bool Draw(IDrawingContext context, CompositionVisual visual, RenderSurfaceInfo? info, long budget, int layers, int depth)
    {
        visual.CheckAccess();
        if (depth > 256) throw new InvalidOperationException("Composition tree depth exceeded.");
        if (visual.Opacity == 0) return false;
        var count = layers + (visual.Opacity < 1 ? 1 : 0);
        if (count > 16 || info is not null && checked((long)info.PixelWidth * info.PixelHeight * 4 * count) > budget)
            throw new InvalidOperationException("Composition opacity layer budget exceeded.");
        using var saved = context.Save();
        context.ConcatTransform(DrawingTransform.Translation(visual.Bounds.X, visual.Bounds.Y).Concat(visual.Transform));
        if (visual.Clip is { } clip) context.ClipRectangle(clip);
        using var opacity = visual.Opacity < 1 ? (context as IOpacityLayerDrawingContext ??
            throw new NotSupportedException("Composition requires group opacity support.")).PushOpacity(visual.Opacity) : null;
        bool pending = false;
        if (visual is CompositionSurfaceVisual surface && surface.Surface is { IsDisposed: false, Content: { } content }) pending = content.ReplayWithPendingShaders(context);
        if (visual is CompositionGpuSurfaceVisual gpu && gpu.Surface is { IsValid: true } output)
            (context as IGpuSurfaceDrawingContext ?? throw new NotSupportedException("Backend cannot import GPU surfaces."))
                .DrawGpuSurface(output, new Rect(0, 0, visual.Bounds.Width, visual.Bounds.Height));
        if (visual is CompositionContainerVisual container)
            foreach (var child in container.Children) pending |= Draw(context, child, info, budget, count, depth + 1);
        return pending;
    }
}
