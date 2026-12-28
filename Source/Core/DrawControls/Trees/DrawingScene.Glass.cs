using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private Dictionary<GlassSurface, Rect>? _glassInputs;
    private HashSet<IDrawingElement>? _glassDamageSources;
    private long _glassTreeVersion = -1;
    private bool _glassOrderChanged;
    // A backdrop consumer painted above an independently moving element needs fresh scene pixels.
    internal string? IndependentAnimationBlock(IDrawingElement source)
    {
        var atomic = GetRenderFeature<MicroSugar.Mxui.Rendering.Composition.AtomicScenePresentation>();
        if (atomic == null) return null;
        if (atomic.CheckHost?.Invoke() is { } reason) return reason;
        if (_glassInputs is { Count: > 0 })
            foreach (var glass in _glassInputs.Keys)
                if (glass.IsGlassEnabled && glass.AreEffectsEnabled && !PaintsAfterGlass(glass, source))
                    return "Glass above the moving content requires a shared backdrop.";
        return null;
    }

    internal void RemoveGlass(GlassSurface glass)
    {
        if (_glassInputs is not { } inputs || !inputs.Remove(glass)) return;
        if (inputs.Count == 0) _glassDamageSources?.Clear();
    }

    internal void RecordGlassDamage(IDrawingElement source)
    {
        if (_glassInputs is { Count: > 0 }) (_glassDamageSources ??= new()).Add(source);
    }

    internal void InvalidateGlassPaintOrder() => _glassOrderChanged = _glassInputs is { Count: > 0 };

    internal Rect ExpandGlassDamage(Rect damage)
    {
        if (_glassInputs is null) return damage;
        foreach (var entry in _glassInputs)
            if (entry.Key.IsGlassEnabled && entry.Key.AreEffectsEnabled &&
                !DrawingEffectBounds.Intersect(entry.Value, damage).IsEmpty)
                damage = DrawingEffectBounds.Union(damage, entry.Value);
        return damage;
    }

    private long _glassDamageVersion = -1;

    private void InvalidateDamagedBackdrops(Rect? damage)
    {
        var paintOrderChanged = _glassOrderChanged || _glassTreeVersion != VisualTreeVersion;
        if (_glassDamageVersion == _damage.Version && !paintOrderChanged) return;
        _glassDamageVersion = _damage.Version;
        _glassTreeVersion = VisualTreeVersion;
        _glassOrderChanged = false;
        if (_glassInputs is not { Count: > 0 }) return;
        foreach (var pair in _glassInputs)
        {
            if (!paintOrderChanged)
            {
                if (damage is { } dirty && DrawingEffectBounds.Intersect(dirty, pair.Value).IsEmpty) continue;
                if (_glassDamageSources is { Count: > 0 } && AllSourcesPaintAfter(pair.Key, _glassDamageSources))
                    continue;
            }
            pair.Key.CachedBackdrop = null;
            // A bitmap/effect ancestor also depends on changes behind its subtree.
            for (IDrawingElement? owner = pair.Key; owner is not null; owner = owner.VisualParent)
                if (owner is IDrawingRenderRevision revision && (owner is DrawingElement { CacheMode: not null }
                    || owner is IDrawingEffectState { Effects.Count: > 0 }))
                    revision.AdvanceEffectEpoch();
        }
        _glassDamageSources?.Clear();
    }

    private static bool AllSourcesPaintAfter(GlassSurface glass, HashSet<IDrawingElement> sources)
    {
        foreach (var source in sources)
            if (!PaintsAfterGlass(glass, source))
                return false;
        return true;
    }

    private static bool PaintsAfterGlass(GlassSurface glass, IDrawingElement source)
    {
        if (ReferenceEquals(glass, source)) return true;
        for (var branch = source; branch.VisualParent is IDrawingContainer parent; branch = parent)
        {
            if (ReferenceEquals(parent, glass)) return true;
            for (IDrawingElement glassBranch = glass; glassBranch.VisualParent is { } owner; glassBranch = owner)
            {
                if (!ReferenceEquals(owner, parent)) continue;
                if (ReferenceEquals(glassBranch, branch)) return false;
                foreach (var sibling in PaintOrder(parent))
                {
                    if (ReferenceEquals(sibling, branch)) return false;
                    if (ReferenceEquals(sibling, glassBranch)) return true;
                }
                return false;
            }
        }
        return false;
    }

    private sealed partial class SceneRenderer
    {
        // The path to the glass sets the stopping point in each ancestor's paint order.
        // Keeping it explicit also works when dirty-region culling skips an ancestor.
        private readonly Dictionary<IDrawingElement, IDrawingElement> _backdropPath = new();
        private void PaintGlass(IDrawingContext context, GlassSurface glass, RenderSurfaceInfo info,
            DrawingTransform transform, int activeLayers, bool live)
        {
            var bounds = new Rect(0, 0, glass.LayoutRect.Width, glass.LayoutRect.Height);
            if (bounds.IsEmpty) return;
            using var saved = context.Save();
            if (glass.AreRoundedCornersEnabled && !glass.CornerRadius.IsZero &&
                context is IPathClipDrawingContext)
                DrawingRoundedRectangle.ClipOrPath(context, bounds, glass.CornerRadius);
            else context.ClipRectangle(bounds);

            var sigma = glass.BlurSigma;
            var refraction = glass.RefractionStrength;
            var sampled = false;
            if (live && glass.IsGlassEnabled && glass.AreEffectsEnabled && sigma > 0)
            {
                var liquid = refraction > 0;
                var density = Math.Min(info.ScaleX, info.ScaleY);
                var scale = liquid ? density : Math.Min(density, Math.Max(.25, Math.Min(1, 2 / sigma)));
                var pad = Math.Ceiling(3 * sigma * scale);
                var sample = DrawingEffectBounds.Inflate(bounds, liquid ? (pad + 1) / scale : Math.Ceiling(3 * sigma) + 1);
                var input = SceneBounds(transform, sample);
                var bytes = (Math.Ceiling(sample.Width * scale) + 2 * pad) *
                            (Math.Ceiling(sample.Height * scale) + 2 * pad) * 32;
                var mapBytes = liquid ? Math.Ceiling(bounds.Width * scale) * (Math.Ceiling(bounds.Height * scale) + 1) * 16 : 0;
                var budget = scene.LayerBudgetBytes;
                var snapshot = (context as IBackdropSnapshotContext)?.BackdropSnapshot ??
                    (liquid ? scene.GetRenderFeature<GlassSnapshotFeature>()?.Backend ??
                        scene.GetRenderFeature<IDrawingSnapshotFeature>() : null);
                IDisplacementMap? map = null;
                if (liquid && bytes + mapBytes <= budget)
                {
                    map = glass.GetMap(bounds, scale);
                    budget -= (long)mapBytes;
                }

                if (context is IRasterEffectLayerDrawingContext raster &&
                    (double)info.PixelWidth * info.PixelHeight * 8 * (activeLayers + 1) + (liquid ? bytes : 0) <= budget)
                {
                    IDrawingState? layer = null;
                    if ((!liquid && snapshot is null) || (map is not null &&
                        context is IDisplacementLayerDrawingContext displacement &&
                        displacement.TryPushDisplacement(sample, scale,
                            glass.GetPaddedMap((int)pad + 1, sample, scale), budget, out layer)))
                    {
                        using (layer)
                        using (var blur = raster is IBoundedRasterEffectLayerDrawingContext bounded
                            ? bounded.PushBlur(sigma, budget, sample)
                            : raster.PushBlur(sigma, budget))
                        using (context.Save())
                        {
                            context.ClipRectangle(sample);
                            PaintBehind(context, glass, info, transform, input, activeLayers + 1);
                        }
                        sampled = true;
                    }
                }
                if (!sampled && snapshot is not null && context is IImageDrawingContext images &&
                    (!liquid || map is not null))
                {
                    if (bytes <= budget)
                    {
                        var radius = glass.AreRoundedCornersEnabled ? glass.CornerRadius.Max : 0;
                        var source = new Rect(pad - sample.X * scale, pad - sample.Y * scale, bounds.Width * scale, bounds.Height * scale);
                        var cacheKey = (transform, sample, scale, sigma, refraction, radius, info.Generation);
                        if (glass.CachedBackdrop is null || !glass.CacheKey.Equals(cacheKey))
                        {
                            using var timing = RenderPerformanceDiagnostics.Begin("Scene.Glass.Capture", nameof(GlassSurface));
                            var capture = new DrawingSnapshotOptions(new Size(sample.Width, sample.Height),
                                scale, scale, scene.LayerBudgetBytes);
                            var pixels = snapshot.Capture(capture.SurfaceInfo, target =>
                            {
                                target.ConcatTransform(DrawingTransform.Translation(-sample.X, -sample.Y));
                                PaintBehind(target, glass, info, transform, input, 0);
                            });
                            var blurred = DrawingRasterEffects.Blur(pixels, sigma * scale, scene.LayerBudgetBytes).Image;
                            glass.CachedBackdrop = map is not null
                                ? DrawingRasterEffects.Displace(blurred, source, scale, map) : blurred;
                            glass.CacheKey = cacheKey;
                        }
                        images.DrawImage(glass.CachedBackdrop, source, bounds);
                        sampled = true;
                    }
                }
                if (sampled) (scene._glassInputs ??= new())[glass] = input;
            }
            if (live && !sampled)
            {
                scene.RemoveGlass(glass);
                glass.CachedBackdrop = null;
            }
            glass.FillMaterial(context, bounds, sampled, refraction > 0);
        }

        // The blur must see the surrounding background before the final shape clip.
        // Padding never evaluates user code and is not part of the optical map.
        private void PaintBehind(IDrawingContext context, GlassSurface glass, RenderSurfaceInfo info,
            DrawingTransform transform, Rect input, int activeLayers)
        {
            using var source = context.Save();
            context.ConcatTransform(transform.Inverse());
            _snapshotPaintDepth++;
            try
            {
                for (IDrawingElement node = glass; node.VisualParent is { } parent; node = parent)
                    _backdropPath.Add(parent, node);
                PaintCore(context, scene, scene, info, root: true, activeLayers: activeLayers,
                    cull: input, snapshotRoot: scene);
            }
            finally
            {
                _snapshotPaintDepth--;
                _backdropPath.Clear();
            }
        }

    }
}
