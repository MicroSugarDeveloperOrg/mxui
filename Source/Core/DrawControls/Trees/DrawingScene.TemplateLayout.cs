using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingLayoutSurfaceContent, IDrawingPreShowLayout
{
    private IRenderSurface? _layoutSurface;
    private IRenderSurfacePreShowTextLayoutFeature? _preShowTextLayout;

    void IDrawingPreShowLayout.MeasureBeforeShow(Action measure)
    {
        if (IsDisposed || IsRendering || _preShowTextLayout is not null ||
            _layoutSurface is not { } surface) return;

        var available = surface.IsAvailable;
        var text = (available ? null : (IRenderSurfacePreShowTextLayoutFeature?)
            surface.GetFeature<IRenderSurfacePreRealizeTextLayoutFeature>()) ??
            surface.GetFeature<IRenderSurfacePreShowTextLayoutFeature>();
        var transient = text is IRenderSurfaceTransientPreShowTextLayoutFeature;
        if (text is null || (!available && !transient &&
            text is not IRenderSurfacePreRealizeTextLayoutFeature)) return;

        _preShowTextLayout = text;
        try
        {
            using var update = BeginUpdate();
            var info = surface.Info;
            var scaleX = info.ScaleX;
            var scaleY = info.ScaleY;
            if (transient && Window?.Handler is { } handler)
            {
                var request = new DisplayDensityRequest();
                handler.Invoke(nameof(IWindow.GetDisplayDensity), request);
                if (request.TryGetResult(out var density) && density > 0 && !float.IsInfinity(density))
                    scaleX = scaleY = density;
            }
            UpdateLayoutScale(scaleX, scaleY);
            InvalidateSubtreeMeasure();
            try { measure(); }
            finally
            {
                if (transient && !IsDisposed && ReferenceEquals(_layoutSurface, surface))
                    ReleaseSurfaceDrawingResources(densityOnly: false);
            }
        }
        finally
        {
            _preShowTextLayout = null;
            // Layouts from an unrealized surface belong to its temporary generation.
            if (!transient && !available && !IsDisposed && ReferenceEquals(_layoutSurface, surface))
                ReleaseSurfaceDrawingResources(densityOnly: false);
        }
    }

    internal event EventHandler? TemplateLayoutSurfaceChanged;
    void IDrawingLayoutSurfaceContent.SetLayoutSurface(IRenderSurface? surface)
    {
        if (ReferenceEquals(_layoutSurface, surface)) return;
        _layoutSurface = surface;
        InvalidateMeasure();
        var notifications = new DrawingNotificationBatch();
        foreach (EventHandler handler in TemplateLayoutSurfaceChanged?.GetInvocationList() ?? Array.Empty<Delegate>())
            notifications.Run(() => handler(this, EventArgs.Empty));
        notifications.ThrowIfAny();
    }
    internal IDrawingDataTemplateLayoutFeature? DataTemplateLayoutFeature
        => _layoutSurface?.GetFeature<IDrawingDataTemplateLayoutFeature>();
    internal IDrawingControlTemplateLayoutFeature? ControlTemplateLayoutFeature
        => _layoutSurface?.GetFeature<IDrawingControlTemplateLayoutFeature>();
    internal bool HasLayoutSurface => _layoutSurface is not null;
}
