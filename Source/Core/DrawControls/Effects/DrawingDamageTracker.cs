using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Conservative scene-space damage. An ancestor clip can bound otherwise unknown ink.</summary>
internal sealed class DrawingDamageTracker
{
    private Dictionary<IDrawingElement, Rect?>? _presented;
    private Dictionary<IDrawingElement, Rect?>? _captureBuffer;
    private Rect? _partial;
    private RenderDamageRegion? _region;
    internal bool TracksRegions { get; set; }
    internal IReadOnlyList<Rect>? PendingRegions => !_full && _region is { Count: > 1 } ? _region.Rectangles : null;
    private bool _full = true;
    // —— 批内部分重算 ——
    // Record 需要回答"source 当前的子树边界"。原实现每次失效都全树 TryCapture + 新建
    // 字典：一帧内 N 次失效 = N 次 O(全树) 遍历。而 Record 对该字典唯一读取的就是
    // current[source] 一项。于是：批（两次 Capture 之间）内首个失效仍做全树采集 ——
    // 保留"无界且无祖先裁剪 ⇒ 整帧"的全局保守校验；后续失效只沿 scene→source 的祖先链
    // 累计变换/裁剪后读取 source 的新鲜并集；有布局裁剪且无扩展效果时直接使用自身边界，
    // 其余情况遍历子树。完整采集与结构变化仍校验全树，永不复用过期的布局/变换边界。
    private Dictionary<IDrawingElement, Rect?>? _batch;
    private Dictionary<IDrawingElement, Rect?>? _batchBuffer;
    private long _batchTreeVersion;
    private long _presentedTreeVersion = -1;
    private long _presentedGeometryVersion = -1;
    private readonly List<IDrawingElement> _chain = new();
    private MutationScope? _mutation;
    internal IDisposable BeginUpdate(DrawingScene scene, IDrawingElement source)
    {
        return _mutation = new MutationScope(this, scene, source, _mutation);
    }
    /// <summary>Records what the open scopes have collected, then records directly until the returned action runs.</summary>
    internal Action? SuspendUpdate(DrawingScene scene)
    {
        if (_mutation is not { } suspended) return null;
        _mutation = null;
        for (var scope = suspended; scope is not null; scope = scope.Previous) scope.Publish();
        return () => _mutation = suspended;
    }
    private sealed class MutationScope(DrawingDamageTracker owner, DrawingScene scene, IDrawingElement source, MutationScope? previous) : IDisposable
    {
        internal readonly IDrawingElement Source = source;
        internal readonly MutationScope? Previous = previous;
        private readonly long _treeVersion = scene.VisualTreeVersion;
        private List<IDrawingElement>? _changed;
        private List<IDrawingElement>? _ancestors;
        internal void RecordAncestor(IDrawingElement element)
        {
            _ancestors ??= new();
            foreach (var recorded in _ancestors)
                if (ReferenceEquals(recorded, element)) return;
            // Keep identities, not live ancestry-based coverage: reparenting the
            // scoped subtree must not discard a former ancestor's old pixels.
            _ancestors.Add(element);
        }
        internal void Record(IDrawingElement element)
        {
            _changed ??= new();
            // Current ancestry cannot prove coverage of pre-reparenting pixels.
            // A topology change retains the original scope's old and final ink.
            if (_treeVersion != scene.VisualTreeVersion)
            { _changed.Clear(); _changed.Add(Source); return; }
            // Drop only descendants of a source that really invalidated. Do not
            // widen unrelated caret/selection changes to their ancestor's ink.
            for (var index = _changed.Count - 1; index >= 0; index--)
            {
                var recorded = _changed[index];
                if (Within(element, recorded)) return;
                if (Within(recorded, element)) _changed.RemoveAt(index);
            }
            _changed.Add(element);
        }
        private static bool Within(IDrawingElement element, IDrawingElement ancestor)
        {
            for (var current = element; current is not null; current = current.VisualParent)
                if (ReferenceEquals(current, ancestor)) return true;
            return false;
        }
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            if (!ReferenceEquals(owner._mutation, this)) throw new InvalidOperationException("Damage scopes must be disposed in reverse order.");
            _disposed = true; owner._mutation = Previous;
            Publish();
        }
        internal void Publish()
        {
            var changed = _changed; _changed = null;
            var ancestors = _ancestors; _ancestors = null;
            if (changed is not null)
                foreach (var element in changed) owner.Record(scene, element);
            if (ancestors is not null)
                foreach (var element in ancestors) owner.Record(scene, element);
        }
    }
    public long Version { get; private set; }
    public Rect? Pending => _full ? null : _partial;
    internal bool HasPending => _full || _partial is not null;

    public void Record(DrawingScene scene, IDrawingElement source)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Damage.Record", nameof(DrawingDamageTracker));
        Version++;
        if (ReferenceEquals(scene, source))
        {
            scene.RecordGlassDamage(source);
            if (!_full) TraceFallback("Scene root invalidated", source);
            _full = true;
            _partial = null; _region = null;
            return;
        }
        var origin = source;
        // A descendant mutation can change the composited output of an enclosing effect.
        // 每个被命中的效果承载者同时推进自己的效果纪元 —— 键控栅格效果缓存
        // （EffectLayerKey）据此判断"子树像素没变，直接复用上次的滤波结果"。
        for (var ancestor = source; ancestor is not null && !ReferenceEquals(ancestor, scene);
             ancestor = ancestor.VisualParent)
        {
            // A hidden recycled ancestor is represented by its own empty bound,
            // not by entries for each former descendant. Preserve its old pixels.
            // Full repaint needs no bound promotion; effect epochs below still
            // advance for every enclosing effect, even while the frame is full.
            if (!_full && (!ancestor.IsVisible || ancestor.IsDisposed)) source = ancestor;
            // A projected (3D) ancestor maps its whole subtree through one homography: damage it as a unit.
            // A cached (CacheMode) ancestor retains its subtree as a layer: damage it as a unit and advance its epoch.
            if (ancestor is IDrawingEffectState effectState && AffectsDescendantDamage(effectState.Effects, scene.EffectHandlers) ||
                DrawingPresentation.HasProjection(ancestor) || ancestor is DrawingElement { CacheMode: not null })
            {
                source = ancestor;
                // A cached element's own transform / opacity / projection change keeps its retained layer (and epoch).
                if (!(ReferenceEquals(ancestor, origin) && ancestor is DrawingElement { CacheMode: not null, IsPresentationInvalidation: true } &&
                      !(ancestor is IDrawingEffectState carrier && AffectsDescendantDamage(carrier.Effects, scene.EffectHandlers))))
                {
                    (ancestor as IDrawingRenderRevision)?.AdvanceEffectEpoch();
                    if (ancestor is DrawingElement { CacheMode: not null } && RenderPerformanceDiagnostics.IsEnabled)
                    {
                        static string Identity(IDrawingElement value) => value.GetType().FullName +
                            (value is IStyleable { StyleId: { } id } ? " #" + id : "");
                        RenderPerformanceDiagnostics.Count(ReferenceEquals(ancestor, origin) ? "Scene.Cache.Invalidate.Self" : "Scene.Cache.Invalidate.Descendant",
                            Identity(ancestor) + " <- " + Identity(origin));
                    }
                }
            }
        }
        scene.RecordGlassDamage(source);
        if (_full) return;
        // Preserve every mutation's version and effect epochs, but only capture a
        // virtualizer's old/final subtree, not its transient recycled templates.
        if (_mutation is not null)
        {
            for (var ancestor = source; ancestor is not null; ancestor = ancestor.VisualParent)
                for (var scope = _mutation; scope is not null; scope = scope.Previous)
                    if (ReferenceEquals(ancestor, scope.Source)) { scope.Record(source); return; }
            // A subtree update also propagates layout invalidation to its
            // ancestors. Their notifications and effect epochs remain live,
            // but bounds need only be captured once after this update settles.
            // Unrelated branches keep the immediate path below.
            for (var scope = _mutation; scope is not null; scope = scope.Previous)
                for (var ancestor = scope.Source.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
                    if (ReferenceEquals(ancestor, source)) { scope.RecordAncestor(source); return; }
        }
        // Pure appearance changes (Background/BorderBrush/CornerRadius/Cursor/Foreground)
        // cannot alter layout, transforms, clips, effects, or ink bounds. Reuse presented
        // bounds directly in O(1) when neither tree nor geometry changed since last capture.
        if (DrawingElement.IsBoundsInvariantInvalidation && _presented is not null &&
            _presentedTreeVersion == scene.VisualTreeVersion && _presentedGeometryVersion == scene.GeometryVersion &&
            _presented.TryGetValue(source, out var invariantBounds))
        {
            if (invariantBounds is null) return;
            RecordPartial(scene, source, invariantBounds.Value);
            return;
        }
        // A newly realized node has no previously presented pixels of its own.
        // Its nearest retained ancestor supplies the old subtree bounds; capture
        // that same subtree live to include any new overflow. Unknown ink still
        // fails CaptureSource and retains the full-paint fallback.
        if (_presented is not null)
            while (!_presented.ContainsKey(source) && source.VisualParent is { } parent && !ReferenceEquals(parent, scene))
                source = parent;
        var current = CaptureSource(scene, source);
        if (_presented is null || !_presented.TryGetValue(source, out var oldBounds) ||
            current is null || !current.TryGetValue(source, out var newBounds))
        { TraceFallback("Missing previous or current bounds", source); _full = true; _partial = null; _region = null; return; }
        var changed = Union(oldBounds, newBounds);
        if (changed is null) return;
        RecordPartial(scene, source, changed.Value);
    }

    private void RecordPartial(DrawingScene scene, IDrawingElement source, Rect change)
    {
        var union = Union(_partial, change);
        if (union is null) { TraceFallback("Partial union became null", source); _full = true; return; }
        var viewport = new Rect(0, 0, scene.LayoutRect.Width, scene.LayoutRect.Height);
        var expanded = scene.ExpandGlassDamage(union.Value);
        var prior = _partial;
        _partial = Intersect(expanded, viewport);
        if (_partial is not Rect bounds)
        {
            TraceFallback("Clipped partial became null", source);
            _full = true;
            return;
        }
        if (!TracksRegions) return;
        if (expanded != union.Value)
        {
            // An effect can read nearby pixels from several different sources.
            _region = new(bounds);
        }
        else if (Intersect(change, viewport) is Rect visible)
        {
            _region = prior is Rect previous
                ? (_region ?? new(previous)).Add(visible)
                : new(visible);
        }
    }

    public void Capture(DrawingScene scene, long version, bool retainPendingDamage = false)
    {
        if (_presented is not null && version == Version &&
            _presentedTreeVersion == scene.VisualTreeVersion &&
            _presentedGeometryVersion == scene.GeometryVersion)
        {
            if (_batch is not null) { _batch.Clear(); _batchBuffer = _batch; _batch = null; }
            _chain.Clear();
            if (!retainPendingDamage) { _full = false; _partial = null; _region = null; }
            return;
        }
        var bounds = _captureBuffer ?? new Dictionary<IDrawingElement, Rect?>(ReferenceComparer.Instance);
        _captureBuffer = null;
        var previous = _presented;
        if (TryCapture(scene, bounds))
        {
            _presented = bounds;
            _presentedTreeVersion = scene.VisualTreeVersion;
            _presentedGeometryVersion = scene.GeometryVersion;
        }
        else { bounds.Clear(); _presented = null; _presentedTreeVersion = -1; _presentedGeometryVersion = -1; _full = true; _partial = null; _region = null; }
        // Reuse storage, not geometry: every capture still reads live transforms,
        // effects and bounds. Never retain retired nodes in a spare dictionary.
        previous?.Clear(); _captureBuffer = previous ?? (_presented is null ? bounds : null);
        if (_batch is not null) { _batch.Clear(); _batchBuffer = _batch; _batch = null; }
        _chain.Clear();
        if (_presented is null) return;
        if (version == Version)
        {
            if (!retainPendingDamage) { _full = false; _partial = null; _region = null; }
        }
        else { TraceFallback($"Mid-paint mutation v{version}->{Version}", scene); _full = true; _partial = null; _region = null; } // A mid-paint mutation may not be in the presented pixels.
    }

    internal void Reset()
    {
        _presented?.Clear(); _captureBuffer?.Clear(); _batch?.Clear(); _batchBuffer?.Clear(); _chain.Clear();
        _presentedTreeVersion = -1; _presentedGeometryVersion = -1;
        _full = true; _partial = null; _region = null;
    }

    /// <summary>source 的当前边界表：批内首个失效做全树采集（含全局无界校验），
    /// 后续失效仅对 source 的祖先链 + 子树新鲜重算。失败语义与 TryCapture 一致。</summary>
    private Dictionary<IDrawingElement, Rect?>? CaptureSource(DrawingScene scene, IDrawingElement source)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Damage.CaptureSource",
            RenderPerformanceDiagnostics.IsEnabled ? source.GetType().Name : nameof(DrawingDamageTracker));
        if (_batch is null || _batchTreeVersion != scene.VisualTreeVersion)
        {
            var version = Version;
            var treeVersion = scene.VisualTreeVersion;
            var fresh = _batch ?? _batchBuffer ?? new Dictionary<IDrawingElement, Rect?>(ReferenceComparer.Instance);
            _batch = null; _batchBuffer = null;
            if (!TryCapture(scene, fresh) || Version != version || treeVersion != scene.VisualTreeVersion)
            { fresh.Clear(); _batchBuffer = fresh; return null; }
            // The full fresh capture already contains this source's current
            // subtree. Do not walk it a second time on the first invalidation.
            // A callback that invalidates during capture makes the result unsafe.
            _batch = fresh;
            _batchTreeVersion = treeVersion;
            return fresh;
        }
        // scene→source 祖先链（source 在链首；树根语义：scene 无布局平移）。
        _chain.Clear();
        IDrawingElement? walk;
        for (walk = source; walk is not null && !ReferenceEquals(walk, scene); walk = walk.VisualParent)
            _chain.Add(walk);
        if (walk is null) { _chain.Clear(); return null; } // source 不在本场景树下：字典必缺 → 整帧。
        try
        {
            var transform = AppendTransform(DrawingTransform.Identity, scene, root: true);
            var local = new Rect(0, 0, scene.LayoutRect.Width, scene.LayoutRect.Height);
            var clip = (Rect?)local;
            clip = Intersect(clip, TransformBounds(transform, local));
            var hasAncestorClip = false;
            if (scene.Clip is { } rootGeometry)
                Constrain(ref clip, ref hasAncestorClip, transform, rootGeometry.Bounds ?? Rect.Zero);
            foreach (var effect in scene.Effects)
                if (effect is DrawingClipEffect mask)
                    Constrain(ref clip, ref hasAncestorClip, transform, mask.Bounds);
            // 除 source 外的链元素只累计变换与裁剪；各类守卫与 Visit 对齐 ——
            // 任一命中即"该子级不在全量字典里" → 整帧（与原全树遍历行为一致）。
            for (var i = _chain.Count - 1; i >= 1; i--)
            {
                var element = _chain[i];
                if (element.IsDisposed || !element.IsVisible) return null;
                transform = AppendTransform(transform, element);
                var elementLocal = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
                var geometryBounds = (element as IDrawingGeometryClip)?.Clip is { } geometry ? geometry.Bounds ?? Rect.Zero : (Rect?)null;
                if (element.ClipToBounds)
                    Constrain(ref clip, ref hasAncestorClip, transform, elementLocal);
                if (geometryBounds is { } localGeometryBounds)
                    Constrain(ref clip, ref hasAncestorClip, transform, localGeometryBounds);
                if (element is IDrawingEffectState effects)
                    foreach (var effect in effects.Effects)
                        if (effect is DrawingClipEffect mask)
                            Constrain(ref clip, ref hasAncestorClip, transform, mask.Bounds);
                if (!hasAncestorClip && !element.ClipToBounds && (element as IDrawingInkBounds)?.LocalInkBounds is not Rect && geometryBounds is null)
                    return null;
                var opacity = DrawingPresentation.GetOpacity(element);
                if (opacity == 0 || element is IDrawingEffectState effectState &&
                    SuppressesDrawing(effectState.Effects, scene.EffectHandlers))
                    return null;
            }
            // Capture the live source union. A clipped source needs only its own
            // bounds; unbounded/expanded output retains descendant traversal.
            var version = Version; var treeVersion = scene.VisualTreeVersion;
            // The ancestor clip is already scheduled for repaint. Recomputing
            // every descendant's transformed bounds cannot add pixels to it.
            // Keep the ordinary path for foreign nodes, projections, expanding
            // effects and dirty regions that leave any gap inside the clip:
            // their conservative guards still need the original traversal.
            if (!source.ClipToBounds && hasAncestorClip && clip is { IsEmpty: false } covered &&
                _partial is { } dirty &&
                dirty.Left <= covered.Left && dirty.Top <= covered.Top &&
                dirty.Right >= covered.Right && dirty.Bottom >= covered.Bottom &&
                (_region is not { Count: > 1 } || RenderDamageRegion.Covers(_region.Rectangles, covered)) &&
                CanUseCoveredClip(source, scene.EffectHandlers))
            {
                if (version != Version || treeVersion != scene.VisualTreeVersion) return null;
                _batch[source] = covered;
                return _batch;
            }
            if (!TryVisit(source, transform, clip, hasAncestorClip, false, _batch, scene.EffectHandlers, out _, subtreeBoundsOnly: true) ||
                version != Version || treeVersion != scene.VisualTreeVersion) return null;
            return _batch;
        }
        catch (Exception)
        {
            return null; // 与 TryCapture 的兜底一致：不确定的边界 ⇒ 整帧。
        }
        finally { _chain.Clear(); }
    }

    private static bool CanUseCoveredClip(IDrawingElement element, DrawingEffectRegistry handlers)
    {
        if (element is not DrawingElement || DrawingPresentation.HasProjection(element)) return false;
        if (element is IDrawingEffectState effects)
            foreach (var effect in effects.Effects)
                if (!handlers.TryGet(effect, out var handler) || handler.NeedsExpandedDamageBounds) return false;
        if (element is IDrawingContainer container)
            foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
                if (ReferenceEquals(child.VisualParent, element) && !CanUseCoveredClip(child, handlers)) return false;
        return true;
    }

    private static DrawingTransform TransformOf(IDrawingElement element)
        => DrawingPresentation.GetTransform(element);

    private static DrawingTransform AppendTransform(DrawingTransform parent, IDrawingElement element, bool root = false)
    {
        var layout = element.LayoutRect;
        if (!root && (layout.X != 0 || layout.Y != 0))
            // Concatenating a layout translation leaves the linear part intact.
            // The constructor still rejects overflow/non-finite transformed offsets.
            parent = new DrawingTransform(parent.M11, parent.M12, parent.M21, parent.M22,
                parent.M11 * layout.X + parent.M21 * layout.Y + parent.OffsetX,
                parent.M12 * layout.X + parent.M22 * layout.Y + parent.OffsetY);
        var transform = TransformOf(element);
        return transform.IsIdentity ? parent : parent.Concat(transform);
    }

    private static bool TryCapture(DrawingScene scene, Dictionary<IDrawingElement, Rect?> bounds)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Damage.CaptureTree", nameof(DrawingDamageTracker));
        bounds.Clear();
        try
        {
            var surface = new Rect(0, 0, scene.LayoutRect.Width, scene.LayoutRect.Height);
            return TryVisit(scene, DrawingTransform.Identity, surface, false, true, bounds, scene.EffectHandlers, out _);
        }
        catch (Exception) { return false; } // Damage is an optimization; uncertain bounds force full paint.
    }

    private static bool TryVisit(IDrawingElement element, DrawingTransform parent,
        Rect? inheritedClip, bool hasAncestorClip, bool root, Dictionary<IDrawingElement, Rect?> bounds,
        DrawingEffectRegistry handlers, out Rect? result, bool subtreeBoundsOnly = false)
    {
        result = null;
        if (element.IsDisposed || !element.IsVisible) { bounds[element] = null; return true; }
        var transform = AppendTransform(parent, element, root);
        var local = new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height);
        // A projected element is one unit: its projected subtree bounds (descendant changes are promoted to it).
        if (!root && DrawingPresentation.HasProjection(element))
        {
            if (!DrawingEffectBounds.TryCalculate(element, handlers, out var projected)) { TraceFallback("Unbounded projection", element); return false; }
            result = DrawingPresentation.GetOpacity(element) == 0 ? null : Intersect(TransformBounds(transform, projected), inheritedClip);
            bounds[element] = result; return true;
        }
        // An actual ancestor clip bounds unknown ink. The surface rectangle alone
        // still means full repaint for unbounded elements. This is an ordinary
        // fallback, so avoid throwing on the common lookless-control path.
        var clips = element.ClipToBounds;
        var localInk = clips ? null : (element as IDrawingInkBounds)?.LocalInkBounds;
        var geometryBounds = (element as IDrawingGeometryClip)?.Clip is { } geometry ? geometry.Bounds ?? Rect.Zero : (Rect?)null;
        var unbounded = !clips && localInk is null && geometryBounds is null;
        var clip = inheritedClip;
        if (root) clip = Intersect(clip, TransformBounds(transform, local));
        else if (clips) Constrain(ref clip, ref hasAncestorClip, transform, local);
        if (geometryBounds is { } localGeometryBounds)
            Constrain(ref clip, ref hasAncestorClip, transform, localGeometryBounds);
        var suppresses = false; var expanded = false;
        if (element is IDrawingEffectState effects)
        {
            var chain = effects.Effects;
            for (var index = 0; index < chain.Count; index++)
            {
                var effect = chain[index];
                if (effect is DrawingClipEffect mask)
                    Constrain(ref clip, ref hasAncestorClip, transform, mask.Bounds);
                if (!handlers.TryGet(effect, out var handler)) expanded = true;
                else
                {
                    suppresses |= handler.SuppressesDrawing(effect);
                    expanded |= handler.NeedsExpandedDamageBounds;
                }
            }
        }
        if (unbounded && !hasAncestorClip)
        { TraceFallback("Unbounded element", element); return false; }
        var opacity = DrawingPresentation.GetOpacity(element);
        if (opacity == 0 || suppresses) { bounds[element] = null; return true; }
        result = unbounded || clips ? clip : Intersect(TransformBounds(transform, (localInk ?? geometryBounds)!.Value), clip);
        // Record reads only this source's subtree union. Its own clipped rectangle
        // already contains every descendant pixel, irrespective of child overflow.
        // Full captures still visit all children to retain their individual bounds;
        // effects that expand this source's output keep the original traversal.
        if (subtreeBoundsOnly && clips && !expanded) { bounds[element] = result; return true; }
        if (element is IDrawingContainer panel)
            // Framework collections retain an immutable snapshot. Enumerating
            // it avoids boxing a collection enumerator for every cell/row and
            // is safe when a foreign bounds callback changes a sibling list.
            foreach (var child in DrawingElementCollection.SnapshotOf(panel.Children))
                if (ReferenceEquals(child.VisualParent, panel))
                {
                    if (!TryVisit(child, transform, clip, hasAncestorClip, false, bounds, handlers, out var childBounds)) return false;
                    result = Union(result, childBounds);
                }
        if (expanded)
        {
            if (!DrawingEffectBounds.TryCalculate(element, handlers, out var visualBounds)) { TraceFallback("Unbounded expanded effect", element); return false; }
            result = Intersect(TransformBounds(transform, visualBounds), inheritedClip);
        }
        bounds[element] = result;
        return true;
    }

    private static void TraceFallback(string reason, IDrawingElement source)
    {
        if (RenderPerformanceDiagnostics.Sink is null) return;
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Damage.Full", $"{reason}: {source.GetType().Name}; bounds={source.LayoutRect}");
    }

    private static bool AffectsDescendantDamage(IDrawingEffectChain effects, DrawingEffectRegistry handlers)
    {
        if (ReferenceEquals(effects, DrawingEffectChain.Empty)) return false;
        for (var index = 0; index < effects.Count; index++)
            if (!handlers.TryGet(effects[index], out var handler) || handler.AffectsDescendantDamage) return true;
        return false;
    }

    private static bool SuppressesDrawing(IDrawingEffectChain effects, DrawingEffectRegistry handlers)
    {
        for (var index = 0; index < effects.Count; index++)
            if (handlers.TryGet(effects[index], out var handler) && handler.SuppressesDrawing(effects[index])) return true;
        return false;
    }

    private static Rect TransformBounds(DrawingTransform transform, Rect rectangle)
    {
        if (transform.M12 == 0 && transform.M21 == 0)
        {
            var x1 = transform.M11 * rectangle.Left + transform.OffsetX;
            var x2 = transform.M11 * rectangle.Right + transform.OffsetX;
            var y1 = transform.M22 * rectangle.Top + transform.OffsetY;
            var y2 = transform.M22 * rectangle.Bottom + transform.OffsetY;
            if (!Finite(x1) || !Finite(x2) || !Finite(y1) || !Finite(y2)) throw new ArgumentOutOfRangeException(nameof(rectangle));
            return new Rect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
        }
        var a = transform.TransformPoint(new Point(rectangle.Left, rectangle.Top));
        var b = transform.TransformPoint(new Point(rectangle.Right, rectangle.Top));
        var c = transform.TransformPoint(new Point(rectangle.Left, rectangle.Bottom));
        var d = transform.TransformPoint(new Point(rectangle.Right, rectangle.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        if (!Finite(left) || !Finite(top) || !Finite(right) || !Finite(bottom))
            throw new ArgumentOutOfRangeException(nameof(rectangle));
        return new Rect(left, top, right - left, bottom - top);
    }
    private static void Constrain(ref Rect? clip, ref bool hasAncestorClip, DrawingTransform transform, Rect localBounds)
    {
        var constrained = Intersect(clip, TransformBounds(transform, localBounds));
        hasAncestorClip |= constrained != clip;
        clip = constrained;
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static Rect? Intersect(Rect? a, Rect? b)
    {
        if (a is null || b is null || a.Value.IsEmpty || b.Value.IsEmpty) return null;
        var left = Math.Max(a.Value.Left, b.Value.Left);
        var top = Math.Max(a.Value.Top, b.Value.Top);
        var right = Math.Min(a.Value.Right, b.Value.Right);
        var bottom = Math.Min(a.Value.Bottom, b.Value.Bottom);
        return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : null;
    }
    private static Rect? Union(Rect? a, Rect? b)
    {
        if (a is null || a.Value.IsEmpty) return b;
        if (b is null || b.Value.IsEmpty) return a;
        var left = Math.Min(a.Value.Left, b.Value.Left);
        var top = Math.Min(a.Value.Top, b.Value.Top);
        var right = Math.Max(a.Value.Right, b.Value.Right);
        var bottom = Math.Max(a.Value.Bottom, b.Value.Bottom);
        return new Rect(left, top, right - left, bottom - top);
    }
    private sealed class ReferenceComparer : IEqualityComparer<IDrawingElement>
    {
        public static readonly ReferenceComparer Instance = new();
        public bool Equals(IDrawingElement? x, IDrawingElement? y) => ReferenceEquals(x, y);
        public int GetHashCode(IDrawingElement value) => RuntimeHelpers.GetHashCode(value);
    }
}
