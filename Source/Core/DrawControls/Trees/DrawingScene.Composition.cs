using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingCompositionHost
{
    private MxuiCompositor? _compositor;
    private IRenderSurface? _compositionSurface;
    internal IDeferredCompositionSurface? DeferredSurface => _compositionSurface as IDeferredCompositionSurface;
    public event EventHandler? CompositionSurfaceChanging;
    private bool _compositionSurfaceChanging;
    internal bool IsCompositionSurfaceChanging => _compositionSurfaceChanging;
    private DrawingDecorationScheduler? _decorations;
    public DrawingDecorationScheduler Decorations => _decorations ??= new(this);
    internal bool CanPublishIndependentComposition => !_compositionSurfaceChanging && !IsDisposed && _compositionSurface is { IsAvailable: true };
    internal bool HasLiveCompositionSurface => _compositionSurface is { IsAvailable: true };
    private readonly Dictionary<IDrawingElement, CompositionEntry> _compositionElements = new(DrawingElementIdentityComparer.Instance);
    private readonly Dictionary<IDrawingElement, CompositionContentEntry> _compositionContent = new(DrawingElementIdentityComparer.Instance);
    private long _compositionCacheBytes;
    private Exception? _compositionCallbackError;
    /// <summary>Optional dispatcher for directly mounted scenes without an application.</summary>
    public IMxuiDispatcher? CompositionDispatcher { get; set; }
    private long _compositionCacheBudget = 16 * 1024 * 1024;
    /// <summary>Null when detached. A replacement surface generation creates a fresh session.</summary>
    public MxuiCompositor? Compositor => _compositor;
    /// <summary>Current borrowed surface metrics; null while detached. Not a second surface owner.</summary>
    public RenderSurfaceInfo? SurfaceInfo => _compositionSurface?.Info;
    /// <summary>Borrowed host frame during drawing only. Leaf producers share the host clock.</summary>
    public RenderFrame? CurrentRenderFrame { get; private set; }
    /// <summary>Borrowed feature of the currently selected renderer (native or optional Skia).</summary>
    public TFeature? GetRenderFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
        => _compositionSurface?.GetFeature<TFeature>();
    public long CompositionCacheBudgetBytes
    {
        get => _compositionCacheBudget;
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            _compositionCacheBudget = value;
            ClearCompositionContent();
            InvalidateVisual();
        }
    }
    public long CompositionContentRecordCount { get; private set; }
    public long CompositionContentReplayCount { get; private set; }
    public long CompositionCacheBytes => _compositionCacheBytes;
    private sealed class CompositionEntry(CompositionContainerVisual visual)
    {
        public CompositionContainerVisual Visual { get; } = visual;
        public IDisposable? Lifetime { get; set; }
    }
    private sealed class CompositionContentEntry
    {
        public IDisposable? Lifetime { get; set; }
        public long ContentVersion { get; set; } = -1;
        public IDrawingRenderRevision? PresenterOwner { get; set; }
        public long PresenterOwnerVersion { get; set; } = -1;
        public IDrawingRenderRevision? TemplateOwner { get; set; }
        public long TemplateOwnerVersion { get; set; } = -1;
        public CompositionCommandList? Content { get; set; }
        public DrawingPath? RoundedContentClip { get; set; }
    }
    public CompositionContainerVisual? GetCompositionVisual(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (_compositionSurfaceChanging || _compositor is null || _compositor.IsDisposed || !Owns(element) ||
            element is not IDrawingCompositionParticipant participant) return null;
        _compositor.CheckAccess();
        if (_compositionElements.TryGetValue(element, out var entry) && !entry.Visual.IsDisposed) return entry.Visual;
        using var update = _compositor.BeginUpdate();
        var visual = _compositor.CreateContainerVisual();
        visual.PublishBounds(element.LayoutRect); _compositor.Root.Children.Add(visual);
        var created = new CompositionEntry(visual); _compositionElements[element] = created;
        try
        {
            created.Lifetime = new ElementLifetime(this, element, () => RemoveCompositionElement(element));
            participant.CompositionVisual = visual;
            // A newly created handle is observable content ownership, even when the compositor
            // already has a pending frame and therefore coalesces its FrameRequested event.
            // Revoke fixed subtree captures before callers can mutate that live handle.
            element.InvalidateVisual();
            if (!Owns(element) || !_compositionElements.ContainsKey(element)) { RemoveCompositionElement(element); return null; }
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(() => RemoveCompositionElement(element)); cleanup.ThrowIfAny(); throw;
        }
        return visual;
    }
    private void AttachComposition(IRenderSurface surface)
    {
        _compositionSurface = surface;
        _compositor = surface.GetFeature<IRenderSurfaceCompositionFeature>()?.CreateCompositor() ?? new(surface.Info.Generation);
        _compositor.AnimationsEnabled = IsMotionEnabled;
        _compositor.CompletionDispatcher = CompositionDispatcher ?? _templateApplication?.Dispatcher ??
            (System.Threading.SynchronizationContext.Current is { } context ? new SynchronizationContextDispatcher(context) : null);
        Animations.CompletionDispatcher = _compositor.CompletionDispatcher;
        _compositor.FrameRequested += CompositionChanged;
        _compositor.CallbackFailed += CompositionCallbackFailed;
    }
    private void CompositionCallbackFailed(object? sender, CompositionCallbackErrorEventArgs args)
    {
        if (IsDisposed || !ReferenceEquals(sender, _compositor)) return;
        _compositionCallbackError = args.Error; CompositionChanged(sender, EventArgs.Empty);
    }
    private void CompositionChanged(object? sender, EventArgs args)
    {
        if (IsDisposed) return;
        // Whole-scene damage is deliberately conservative, but does not change content revisions
        // or run Measure. Old and new presentation bounds cannot leave stale pixels behind.
        _damage.Record(this, this);
        var effects = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        foreach (var owner in _compositionElements.Keys.ToArray())
            for (IDrawingElement? current = owner; current is not null; current = current.VisualParent)
                if (current is IDrawingRenderRevision revision && current is IDrawingEffectState { Effects.Count: > 0 } && effects.Add(current)) revision.AdvanceEffectEpoch();
        InvalidateVisualFromDescendant();
    }
    private void NotifyCompositionSurfaceChanging()
    {
        var cleanup = new DrawingNotificationBatch();
        if (CompositionSurfaceChanging is { } changed)
            foreach (EventHandler handler in changed.GetInvocationList()) cleanup.Run(() => handler(this, EventArgs.Empty));
        cleanup.ThrowIfAny();
    }
    private void DetachComposition()
    {
        var changing = _compositionSurfaceChanging; _compositionSurfaceChanging = true;
        try
        {
            var hadSurface = _compositionSurface is not null;
            var compositor = _compositor; _compositor = null; _compositionSurface = null;
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => _decorations?.StopAll());
            if (hadSurface || compositor is not null) cleanup.Run(NotifyCompositionSurfaceChanging);
            foreach (var owner in _compositionElements.Keys.ToArray()) cleanup.Run(() => RemoveCompositionElement(owner));
            cleanup.Run(ClearCompositionContent); _compositionCallbackError = null;
            if (compositor is not null)
            {
                compositor.FrameRequested -= CompositionChanged; compositor.CallbackFailed -= CompositionCallbackFailed;
                cleanup.Run(compositor.Dispose);
            }
            cleanup.ThrowIfAny();
        }
        finally { _compositionSurfaceChanging = changing; }
    }
    private bool Owns(IDrawingElement element) => !IsDisposed && !element.IsDisposed &&
        ReferenceEquals(DrawingTree.GetVisualTreeRoot(element), this);
    private void RemoveCompositionElement(IDrawingElement owner)
    {
        if (!_compositionElements.TryGetValue(owner, out var entry)) return;
        _compositionElements.Remove(owner);
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(entry.Lifetime);
        if (owner is IDrawingCompositionParticipant participant)
            cleanup.Run(() =>
            {
                if (ReferenceEquals(participant.CompositionVisual, entry.Visual)) participant.CompositionVisual = null;
            });
        foreach (var pair in _compositionContent.ToArray())
            if (!Owns(pair.Key) || !HasCompositionAncestor(pair.Key)) cleanup.Run(() => RemoveContent(pair.Key));
        cleanup.Run(entry.Visual.Dispose); cleanup.ThrowIfAny();
    }
    private void RemoveContent(IDrawingElement owner)
    {
        if (!_compositionContent.TryGetValue(owner, out var entry)) return;
        _compositionContent.Remove(owner); ClearContent(entry); entry.Lifetime?.Dispose(); entry.Lifetime = null;
    }
    private sealed class ElementLifetime : IDisposable
    {
        private DrawingScene? _scene;
        private IDrawingElement? _owner;
        private Action? _removed;
        internal ElementLifetime(DrawingScene scene, IDrawingElement owner, Action removed)
        {
            _scene = scene; _owner = owner; _removed = removed;
            try
            {
                owner.Disposed += Changed; owner.AncestryChanged += Changed; owner.Unloaded += Unloaded;
                if (owner is IDrawingRootAware aware) aware.VisualRootChanged += RootChanged;
            }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(Dispose); cleanup.ThrowIfAny(); throw;
            }
        }
        private void Changed(object? sender, EventArgs args)
        { if (_scene is { } scene && _owner is { } owner && !scene.Owns(owner)) _removed?.Invoke(); }
        private void RootChanged(object? sender, DrawingRootChangedEventArgs args) => Changed(sender, EventArgs.Empty);
        private void Unloaded(object? sender, EventArgs args) => _removed?.Invoke();
        public void Dispose()
        {
            var owner = _owner; _owner = null; _scene = null; _removed = null;
            if (owner is null) return;
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => owner.Disposed -= Changed); cleanup.Run(() => owner.AncestryChanged -= Changed);
            cleanup.Run(() => owner.Unloaded -= Unloaded);
            if (owner is IDrawingRootAware aware) cleanup.Run(() => aware.VisualRootChanged -= RootChanged);
            cleanup.ThrowIfAny();
        }
    }
    /// <summary>Device pixels per layout unit of this scene's surface (UseLayoutRounding).</summary>
    internal Point LayoutScale { get; private set; } = new(1, 1);
    private void UpdateLayoutScale(RenderSurfaceInfo info) => UpdateLayoutScale(info.ScaleX, info.ScaleY);
    private void UpdateLayoutScale(double scaleX, double scaleY)
    {
        var scale = new Point(scaleX, scaleY);
        if (LayoutScale.Equals(scale)) return;
        LayoutScale = scale;
        AdvanceLayoutScaleEpoch();
        InvalidateMeasure();
    }
    private void ResizeComposition(RenderSurfaceInfo info)
    {
        if (_compositor is not null && _compositor.Generation != info.Generation && _compositionSurface is { } surface)
        { DetachComposition(); AttachComposition(surface); }
        // DPI and dimensions affect text layout resources even when generation is unchanged.
        ClearCompositionContent();
    }
    private void AdvanceComposition(TimeSpan delta)
    {
        var compositor = _compositor;
        if (compositor is null || compositor.IsDisposed) return;
        using (compositor.BeginUpdate())
        {
            foreach (var pair in _compositionElements.ToArray())
            {
                if (compositor.IsDisposed || !ReferenceEquals(compositor, _compositor)) break;
                var mounted = false;
                for (IDrawingElement? node = pair.Key; node is not null; node = node.VisualParent)
                    if (ReferenceEquals(node, this)) { mounted = true; break; }
                if (pair.Key.IsDisposed || !mounted || pair.Value.Visual.IsDisposed)
                {
                    RemoveCompositionElement(pair.Key);
                }
                else pair.Value.Visual.PublishBounds(pair.Key.LayoutRect);
            }
            if (!compositor.IsDisposed && ReferenceEquals(compositor, _compositor)) compositor.Tick(delta);
        }
        if (compositor.IsDisposed || !ReferenceEquals(compositor, _compositor)) return;
        foreach (var pair in _compositionContent.ToArray())
            if (pair.Key.IsDisposed || !HasCompositionAncestor(pair.Key))
            { RemoveContent(pair.Key); }
    }
    private void CommitComposition()
    {
        var compositor = _compositor;
        if (compositor is null || compositor.IsDisposed) return;
        using (compositor.BeginUpdate())
            foreach (var pair in _compositionElements.ToArray())
                if (Owns(pair.Key) && !pair.Value.Visual.IsDisposed) pair.Value.Visual.PublishBounds(pair.Key.LayoutRect);
        if (!compositor.IsDisposed && ReferenceEquals(compositor, _compositor)) compositor.Commit();
    }
    private bool HasCompositionAncestor(IDrawingElement element)
    {
        for (IDrawingElement? current = element; current is not null; current = current.VisualParent)
        {
            if (current is IDrawingCompositionParticipant { CacheDrawingCommands: false }) return false;
            if (_compositionElements.TryGetValue(current, out var entry) && !entry.Visual.IsDisposed) return true;
        }
        return false;
    }
    private void ClearCompositionContent()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var owner in _compositionContent.Keys.ToArray()) cleanup.Run(() => RemoveContent(owner));
        _compositionCacheBytes = 0; cleanup.ThrowIfAny();
    }
    private void ClearContent(CompositionContentEntry entry)
    {
        _compositionCacheBytes -= entry.Content?.EstimatedBytes ?? 0;
        entry.Content = null; entry.ContentVersion = -1;
        entry.PresenterOwner = null; entry.PresenterOwnerVersion = -1;
        entry.TemplateOwner = null; entry.TemplateOwnerVersion = -1;
        entry.RoundedContentClip = null;
    }
    private void DrawElementContent(IDrawingContext context, IDrawingElement element, DrawingPath? roundedClip)
    {
        // Glass, composition and recording targets each paint through their own context.
        using var text = EnterTextContext(context);
        if (roundedClip is not null && element is DrawingElement drawing) drawing.DrawWithRoundedContentClip(context, roundedClip);
        else element.Draw(context);
    }
    private CompositionCommandList? RecordElementContent(IDrawingContext context, IDrawingElement element, DrawingPath? roundedClip)
        => CompositionCommandList.Record(context, drawing => DrawElementContent(drawing, element, roundedClip));
    private void DrawCompositionContent(IDrawingContext context, IDrawingElement element, DrawingPath? roundedClip = null)
    {
        // Ordinary 2D trees have no registered composition visuals. In that case
        // no ancestor can own cached commands: do not walk to the root twice for
        // every template part, or query a third-party composition cache policy.
        // Live native/retained presentation contexts own their own host peers and must not be wrapped by command recording.
        if (_compositionElements.Count == 0 || _compositionCacheBudget == 0 ||
            context is IDrawingNativeTextPresentationContext or IDrawingRichTextBlockPresentationContext or IDrawingDataTemplateLayoutDrawingContext or IDrawingRetainedContentPresentationContext ||
            element is not IDrawingRenderRevision revisionOwner || !Owns(element) || !HasCompositionAncestor(element))
        { DrawElementContent(context, element, roundedClip); return; }
        if (!_compositionContent.TryGetValue(element, out var entry))
        {
            if (_compositionContent.Count >= 16384) { DrawElementContent(context, element, roundedClip); return; }
            _compositionContent.Add(element, entry = new());
            try { entry.Lifetime = new ElementLifetime(this, element, () => RemoveContent(element)); }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(() => RemoveContent(element)); cleanup.ThrowIfAny(); throw;
            }
        }
        IDrawingRenderRevision? presenterOwner = DrawingTree.GetPresenterOwner(element);
        IDrawingRenderRevision? templateOwner = DrawingTree.GetTemplateOwner(element);
        var presenterVersion = presenterOwner?.DrawingContentVersion ?? -1;
        var templateVersion = templateOwner?.DrawingContentVersion ?? -1;
        if (entry.Content is { IsValid: true } cached && entry.ContentVersion == revisionOwner.DrawingContentVersion &&
            ReferenceEquals(entry.PresenterOwner, presenterOwner) && entry.PresenterOwnerVersion == presenterVersion &&
            ReferenceEquals(entry.TemplateOwner, templateOwner) && entry.TemplateOwnerVersion == templateVersion &&
            ReferenceEquals(entry.RoundedContentClip, roundedClip))
        {
            if (cached.ReplayWithPendingShaders(context)) RequestShaderFrame(element);
            CompositionContentReplayCount++;
            return;
        }
        ClearContent(entry);
        var revision = revisionOwner.DrawingContentVersion;
        var content = RecordElementContent(context, element, roundedClip);
        CompositionContentRecordCount++;
        if (content is not null && content.IsValid && Owns(element) && HasCompositionAncestor(element) &&
            _compositionContent.TryGetValue(element, out var currentEntry) && ReferenceEquals(entry, currentEntry) &&
            revision == revisionOwner.DrawingContentVersion &&
            ReferenceEquals(DrawingTree.GetPresenterOwner(element), presenterOwner) && (presenterOwner?.DrawingContentVersion ?? -1) == presenterVersion &&
            ReferenceEquals(DrawingTree.GetTemplateOwner(element), templateOwner) && (templateOwner?.DrawingContentVersion ?? -1) == templateVersion &&
            content.EstimatedBytes <= _compositionCacheBudget - _compositionCacheBytes)
        {
            entry.Content = content; entry.ContentVersion = revision;
            entry.PresenterOwner = presenterOwner; entry.PresenterOwnerVersion = presenterVersion;
            entry.TemplateOwner = templateOwner; entry.TemplateOwnerVersion = templateVersion;
            entry.RoundedContentClip = roundedClip; _compositionCacheBytes += content.EstimatedBytes;
        }
    }
    private void DrawChildComposition(IDrawingContext context, IDrawingElement element, RenderSurfaceInfo info, int activeLayers)
    {
        if (element is IDrawingCompositionParticipant { CompositionVisual: { IsDisposed: false } visual })
            foreach (var child in visual.Children)
                if (CompositionVisualPainter.Draw(context, child, info, LayerBudgetBytes, activeLayers, 0))
                    RequestShaderFrame(element);
    }

    private void RequestShaderFrame(IDrawingElement element)
    {
        RecordDamage(element);
        RequestContinuationFrame();
    }
    private void RequestCompositionFrames()
    { if (_compositor is { IsDisposed: false, HasActiveAnimations: true }) CompositionChanged(this, EventArgs.Empty); }
}
