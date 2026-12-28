using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard OpacityMask and blending (RenderOptions.BitmapBlendingMode): the element and its subtree are drawn into an
// isolated layer composited with BlendMode; an OpacityMask (any brush, mapped to the element's bounds) multiplies the
// layer's alpha. Both need the backend's IBlendLayerDrawingContext; without it the element draws normally.
// Defaults (no mask, source-over) push nothing: zero cost.
public abstract partial class DrawingElement
{
    public static readonly BindableProperty<DrawingElement, Brush?> OpacityMaskProperty =
        BindableProperty<DrawingElement, Brush?>.Create(nameof(OpacityMask), null,
            propertyChanged: static (element, _, _) => element.BlendLayerChanged(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, DrawingBlendMode> BlendModeProperty =
        BindableProperty<DrawingElement, DrawingBlendMode>.Create(nameof(BlendMode), DrawingBlendMode.SourceOver,
            validateValue: static (_, v) => v is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Luminosity,
            propertyChanged: static (element, _, _) => element.BlendLayerChanged(), options: BindablePropertyOptions.AffectsRender);
    /// <summary>Brush whose alpha masks the element (mapped to its bounds); null for none.</summary>
    public Brush? OpacityMask { get => GetValue(OpacityMaskProperty); set => SetValue(OpacityMaskProperty, value); }
    /// <summary>How the element composites onto what is behind it (default source-over).</summary>
    public DrawingBlendMode BlendMode { get => GetValue(BlendModeProperty); set => SetValue(BlendModeProperty, value); }

    /// <summary>The element needs a blend layer (a mask or a non-default blend mode).</summary>
    internal bool HasBlendLayer => _hasBlendLayer;
    private bool _hasBlendLayer;
    private void BlendLayerChanged() => _hasBlendLayer = GetValue(OpacityMaskProperty) is not null || GetValue(BlendModeProperty) != DrawingBlendMode.SourceOver;
}

/// <summary>Paint-time scope for an element's blend layer: pushed before the content, the mask is applied when it ends.</summary>
internal sealed class DrawingBlendLayerScope : IDisposable
{
    private readonly IDrawingContext _context;
    private readonly IBlendLayerDrawingContext _layers;
    private IDrawingState? _layer;
    private readonly Brush? _mask;
    private readonly Rect _maskBounds;
    private readonly Rect? _bounds;
    private readonly long _budget;

    private DrawingBlendLayerScope(IDrawingContext context, IBlendLayerDrawingContext layers, IDrawingState layer, Brush? mask, Rect maskBounds, Rect? bounds, long budget)
    { _context = context; _layers = layers; _layer = layer; _mask = mask; _maskBounds = maskBounds; _bounds = bounds; _budget = budget; }

    /// <summary>Begins the element's layer, or returns null when nothing is needed or the backend cannot composite.</summary>
    internal static DrawingBlendLayerScope? Begin(IDrawingContext context, DrawingElement element, Rect? bounds, long budget)
    {
        if (!element.HasBlendLayer || context is not IBlendLayerDrawingContext layers) return null;
        var blend = element.BlendMode; var mask = element.OpacityMask;
        if (!layers.SupportsBlendMode(blend)) blend = DrawingBlendMode.SourceOver;
        // Mask support is checked when the mask is applied: some backends (GDI+) can only blend into their own layers.
        if (mask is null && blend == DrawingBlendMode.SourceOver) return null;
        var maskBounds = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
        if (mask is not null && context is IBrushMaskDrawingContext direct &&
            direct.TryPushMaskedLayer(mask, maskBounds, blend, bounds, budget) is { } maskedLayer)
            return new DrawingBlendLayerScope(context, layers, maskedLayer, null, maskBounds, bounds, budget);
        return new DrawingBlendLayerScope(context, layers, layers.PushBlendLayer(1, blend, bounds, budget), mask, maskBounds, bounds, budget);
    }

    public void Dispose()
    {
        var layer = _layer; _layer = null;
        if (layer is null) return;
        try
        {
            if (_mask is not null && !_maskBounds.IsEmpty && _layers.SupportsBlendMode(DrawingBlendMode.DestinationIn))
                using (_layers.PushBlendLayer(1, DrawingBlendMode.DestinationIn, _bounds, _budget))
                    DrawingBrushPainter.FillRectangle(_context, _maskBounds, _mask);
        }
        finally { layer.Dispose(); }
    }
}
