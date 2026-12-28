using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How an element's rendering is cached (standard CacheMode).</summary>
public abstract class CacheMode
{
    private protected CacheMode() { }
}

/// <summary>
/// Retains the element and its subtree as a layer (standard BitmapCache): while nothing inside changes, frames draw the
/// retained layer instead of painting the subtree, also while the element's transform, opacity or projection animates.
/// Backends retain natively (a picture or command list where available, otherwise an offscreen bitmap at the device
/// scale times <see cref="RenderAtScale"/>).
/// </summary>
public sealed class BitmapCache : CacheMode
{
    /// <summary>Resolution multiplier for bitmap-backed layers (1 = device scale).</summary>
    public double RenderAtScale
    {
        get => _renderAtScale;
        init => _renderAtScale = value > 0 && value <= 16 && !double.IsNaN(value) ? value : throw new ArgumentOutOfRangeException(nameof(RenderAtScale));
    }
    private readonly double _renderAtScale = 1;
    /// <summary>Accepted for compatibility; text in cached layers keeps the backend's normal antialiasing.</summary>
    public bool EnableClearType { get; init; }
    /// <summary>Accepted for compatibility; cached layers are drawn at the element's transformed position.</summary>
    public bool SnapsToDevicePixels { get; init; }
}

public abstract partial class DrawingElement
{
    public static readonly BindableProperty<DrawingElement, CacheMode?> CacheModeProperty =
        // Registered as "ElementCacheMode": the attached DrawingComposition.CacheMode (composition command caching) owns "CacheMode".
        BindableProperty<DrawingElement, CacheMode?>.Create("ElementCacheMode", null,
            propertyChanged: static (element, _, value) => element.CacheModeChanged(value),
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>Caches the element's rendering (null: painted every frame, the default).</summary>
    public CacheMode? CacheMode { get => _hasBitmapCache ? GetValue(CacheModeProperty) : null; set => SetValue(CacheModeProperty, value); }
    private bool _hasBitmapCache;
    private void CacheModeChanged(CacheMode? value)
    {
        _hasBitmapCache = value is not null;
        ReleaseCachedLayers();
    }
    private void ReleaseCachedLayers()
    {
        // Invalidates publication by a recording that was already in flight when resources were retired.
        ((IDrawingRenderRevision)this).AdvanceEffectEpoch();
        DrawingCachedLayerLifetime.Release(this);
    }
}
