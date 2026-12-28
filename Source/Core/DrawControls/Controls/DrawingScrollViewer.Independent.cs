using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using LayerProperties = MicroSugar.Mxui.Rendering.Composition.CompositionVisual;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer
{
    private IndependentScrollSession? _independentScroll;
    private bool _preparingIndependentScroll;
    public bool IsIndependentScrollActive => _independentScroll is not null;
    public string? IndependentScrollReason { get; private set; }
    private bool TryStartIndependentInertia()
    {
        if (DrawingComposition.GetRasterization(this) != DrawingAnimationRasterization.CachedPixels)
        { IndependentScrollReason = "Independent viewport motion requires explicit CachedPixels; Exact preserves shared rerasterization."; return false; }
        if (VisualRoot is DrawingScene root && root.IndependentAnimationBlock(this) is { } blocked)
        { IndependentScrollReason = blocked; return false; }
        IndependentScrollReason = "The selected renderer or content cannot publish an independent prepared viewport.";
        if (SnapInterval.X != 0 || SnapInterval.Y != 0 || IsSnapping || VisualRoot is not DrawingScene scene ||
            scene.IsRendering || scene.IsCompositionSurfaceChanging || !scene.CanPublishIndependentComposition ||
            (scene.GetRenderFeature<IRenderSurfaceIndependentScrollFeature>() ?? ClockScrollFeature.For(scene)) is not { } scroll ||
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is not INativeCompositionLayerRegistryProvider registry ||
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionTreeFeature>() is not IRenderSurfaceIndependentCompositionContentFeature ||
            scene.GetRenderFeature<IRenderSurfacePresentationObserverFeature>() is not { } observer ||
            (_content ?? _items) is not DrawingElement content || content.IndependentDisplayTransform is not null || !DrawingPresentation.GetTransform(content).IsIdentity ||
            !ClipToBounds || !CornerRadius.IsZero || Clip is not null || Effects.Count != 0 || ViewportWidth <= 0 || ViewportHeight <= 0 ||
            _presenter is { } presenter && (!presenter.ClipToBounds || !presenter.CornerRadius.IsZero || presenter.Clip is not null ||
                presenter.Effects.Count != 0 || !DrawingPresentation.GetTransform(presenter).IsIdentity) ||
            DrawingVisualGeometry.GetBounds(scene, Viewport, new Rect(0, 0, ViewportWidth, ViewportHeight)) is not { } bounds ||
            !DrawingEffectBounds.TryCalculate(this, scene.EffectHandlers, out var localInk)) return false;
        var aligned = DrawingSubtreeSnapshot.AlignPixels(new Rect(bounds.X + localInk.X, bounds.Y + localInk.Y, localInk.Width, localInk.Height), scene.SurfaceInfo!);
        var publication = DrawingCompositionPublication.ForSubtree(aligned, new Rect(aligned.X - bounds.X, aligned.Y - bounds.Y, aligned.Width, aligned.Height), liveOpacity: true).WithNativeExclusivity();
        var qualification = publication.Analyze(this, scene.SurfaceInfo);
        if (!qualification.IsEligible) { IndependentScrollReason = qualification.Explanation; return false; }
        var foreground = DrawingInterleavedSnapshotPlan.Analyze(scene, content, value => IndependentScrollReason = value);
        if (foreground is null) return false;
        // A completed fling may still own the tree until the shared handoff frame.
        if (scene.Decorations.HasUnpaintedRetirement)
        {
            IndependentScrollReason = "The previous layer is waiting for its first shared paint.";
            return false;
        }
        scene.Decorations.ReleaseRetired();
        if (!registry.NativeLayers.TryReserveTree(out var reservation, out var reason)) { IndependentScrollReason = reason; return false; }
        var session = new IndependentScrollSession(this, scene, content, bounds, Viewport, foreground, reservation!, scroll, observer);
        try
        {
            _preparingIndependentScroll = true;
            if (!session.TryPrepare())
            {
                IndependentScrollReason = "The minimum prepared window exceeds the available layer budget.";
                reservation!.Dispose();
                return false;
            }
            _independentScroll = session;
            IndependentScrollReason = "Independent free inertia; virtualization waits at the prepared window boundary.";
            return true;
        }
        catch (Exception error) { IndependentScrollReason = error.Message; session.Dispose(); RestoreIndependentViewport(session.Offset); return false; }
        finally { _preparingIndependentScroll = false; }
    }
    private void PrepareIndependentViewport(Rect window)
    {
        if (_items is { IsHorizontal: true } horizontalItems && horizontalItems.HorizontalViewport is { } horizontal)
        {
            // A horizontal list prepares its window like two-dimensional content.
            horizontal.SetViewport(window);
            horizontalItems.Measure(window.Width, window.Height); horizontalItems.Arrange(new Rect(0, 0, window.Width, window.Height));
        }
        else if (_items is { } items)
        {
            if (_itemExtentProvider is not null) items.SetVariableViewport(window.Y, window.Height, _itemExtentProvider, _overscan);
            else if (_sparseItemExtents is not null) items.SetSparseViewport(window.Y, window.Height, _itemExtent, _sparseItemExtents, _overscan);
            else items.SetViewport(window.Y, window.Height, _itemExtent, _overscan);
            items.Measure(window.Width, window.Height); items.Arrange(new Rect(0, 0, window.Width, window.Height));
        }
        else if (_content is IDrawingSpatialViewport spatial)
        { spatial.SetViewport(window); _content.Measure(window.Width, window.Height); _content.Arrange(new Rect(0, 0, window.Width, window.Height)); }
    }
    private void RestoreIndependentViewport(Point offset)
    {
        _horizontalOffset = offset.X; _verticalOffset = _requestedOffset = offset.Y;
        if (IsDisposed) return;
        var previous = _preparingIndependentScroll; _preparingIndependentScroll = true;
        try { SyncViewport(); SynchronizeScrollBars(); InvalidateVisual(); RaiseScrollChanged(); }
        finally { _preparingIndependentScroll = previous; }
    }
    private void StopIndependentScroll(bool completed = false, Point? presented = null)
    {
        if (_independentScroll is not { } session) return;
        var offset = presented ?? session.Offset; _independentScroll = null;
        try { session.Withdraw(completed); } finally { RestoreIndependentViewport(offset); }
    }
    private void IndependentEnded(IndependentScrollSession session, string reason, bool continueShared, bool completed = false)
    {
        if (!ReferenceEquals(_independentScroll, session)) return;
        var sample = session.CurrentSample; StopIndependentScroll(completed, sample.Offset); IndependentScrollReason = reason;
        if (continueShared && !IsDisposed && VisualRoot is DrawingScene { IsDisposed: false } && IsMotionEnabled && DrawingComposition.GetAnimationMode(this) != DrawingAnimationMode.IndependentRequired)
        { _velocity = sample.Velocity; StartInertia(continuing: true); }
    }

    private sealed class IndependentScrollSession(DrawingScrollViewer owner, DrawingScene scene, DrawingElement content, Rect bounds, DrawingElement viewport,
        DrawingInterleavedSnapshotPlan.Slot[] foreground, NativeCompositionLayerReservation reservation,
        IRenderSurfaceIndependentScrollFeature scrollFeature, IRenderSurfacePresentationObserverFeature observer) : IDisposable, IDrawingLayerReplacement
    {
        private readonly Point _initial = new(owner.HorizontalOffset, owner.VerticalOffset);
        private readonly List<IIndependentCompositionLayer> _layers = new();
        private readonly List<DrawingElement> _suppressed = new();
        private IIndependentScrollAnimation? _motion;
        private IDisposable? _observation;
        private IDisposable? _foregroundWork;
        private Rect _window;
        private Func<DrawingTransform?>? _display;
        private Func<IDrawingElement, Rect?>? _caretReader;
        private readonly Dictionary<long, (IDrawingElement? Editor, Rect? Bounds)> _carets = new();
        private (IDrawingElement? Editor, Rect? Bounds) _preparedCaret;
        private bool _active, _disposed;
        private DrawingLayerHandover? _handover;
        // The layers stand still in front of the shared pixels before those go. Translucent content must not blend with
        // itself then, so the scene behind the list, and around each foreground slot, is part of the layers' pixels.
        // A host that publishes the scene and its layers together never shows both.
        private readonly bool _covers = scene.GetRenderFeature<AtomicScenePresentation>() is null;
        private readonly Rect _area = DrawingSubtreeSnapshot.AlignPixels(bounds, scene.SurfaceInfo!);
        private IIndependentCompositionLayer? _backdrop;
        // Known opaque pixels behind the list hide the shared list under them. Then nothing has to wait for its removal.
        private bool _movesAtOnce;
        // From the frame without the list until that frame is on screen.
        private int _framesSinceRemoval; private long _removal;
        private bool _removed, _slotsShown;
        private bool _preactivationDirty;
        private readonly List<Action> _contentSubscriptions = new();
        private readonly List<Action> _lifetimeSubscriptions = new();
        private long _contentRevision;
        private bool _painting;
        private Func<IndependentScrollPresentation?>? _readPresented;
        // A stopped presenter can no longer be queried. Keep position and velocity
        // together so a failed final read cannot rewind a partially presented fling.
        private IndependentScrollSample _last = new(new(owner.HorizontalOffset, owner.VerticalOffset), owner._velocity, false, false);
        private IndependentScrollPresentation? ReadPresentation()
        {
            try
            {
                if (_motion?.TryGetPresentation(out var shown) == true)
                {
                    _last = shown.Sample;
                    return shown;
                }
            }
            catch (ObjectDisposedException) { }
            catch (NotSupportedException) { } // A failed GPU target rejects even presentation reads.
            catch (InvalidOperationException) { }
            return null;
        }
        private IndependentScrollPresentation? Presentation => DrawingPresentationScope.SampleValue(this, _readPresented ??= ReadPresentation);
        internal IndependentScrollSample CurrentSample => Presentation?.Sample ?? _last;
        internal Point Offset => CurrentSample.Offset;
        private Rect Window(Point at, Point velocity) => IndependentScrollWindow.Plan(at, velocity, new(owner.ViewportWidth, owner.ViewportHeight),
            new(owner.ExtentWidth, owner.ExtentHeight), owner.InertiaFriction, owner.VerticalItems is not null,
            scene.SurfaceInfo!.ScaleX, scene.SurfaceInfo.ScaleY, _otherBytes, scene.LayerBudgetBytes, observer as IIndependentScrollBudget, _motion != null);
        private long _otherBytes;
        private IndependentScrollAnimation Request(Point offset, Point velocity, Rect window)
            => new(offset, velocity, new(owner.ScrollableWidth, owner.ScrollableExtent), window, new(owner.ViewportWidth, owner.ViewportHeight), owner.InertiaFriction);
        private void Paint(IDrawingContext context)
        {
            var local = content is IDrawingSpatialViewport || owner._items is not null ? new Rect(0, 0, _window.Width, _window.Height) : _window;
            for (var pass = 0; pass < 3 && scene.PrepareSubtreeSnapshot(context, content); pass++) owner.PrepareIndependentViewport(_window);
            var revision = _contentRevision; var tree = scene.VisualTreeVersion; _painting = true;
            try
            {
                scene.PaintSubtreeSnapshot(context, content, local, excludeRootTransform: true);
                _preparedCaret = scene.CaptureCaretInSubtree(content);
                if (revision != _contentRevision || tree != scene.VisualTreeVersion) throw new InvalidOperationException("Content changed during prepared viewport capture.");
            }
            finally { _painting = false; }
        }
        internal bool TryPrepare()
        {
            foreach (var rectangle in foreground.Select(slot => slot.Surface).Concat(new[] { bounds }))
            { var info = IndependentDoubleAnimation.ValidateBounds(rectangle, scene.SurfaceInfo!); _otherBytes = checked(_otherBytes + (long)info.PixelWidth * info.PixelHeight * 8); }
            _window = Window(_initial, owner._velocity);
            if (_window == default) return false;
            var pixels = checked((long)Math.Ceiling(_window.Width * scene.SurfaceInfo!.ScaleX) * (long)Math.Ceiling(_window.Height * scene.SurfaceInfo.ScaleY) * 8 + _otherBytes);
            if (foreground.Length > (_covers ? 13 : 14)) throw new InvalidOperationException("Prepared scrolling exceeds the native layer count budget.");
            if (pixels > scene.LayerBudgetBytes) throw new InvalidOperationException("Prepared scrolling window exceeds the scene layer budget.");
            owner.PrepareIndependentViewport(_window);
            // Warm preparation is owned by the renderer. Unknown frame-dependent content
            // is rejected instead of being frozen by this static pixel lease.
            ObserveContent();
            var feature = scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>()!;
            _display = () =>
            {
                var offset = Offset;
                return content is IDrawingSpatialViewport || owner._items is not null ? DrawingTransform.Translation(_window.X - offset.X, _window.Y - offset.Y)
                    : DrawingTransform.Translation(owner._horizontalOffset - offset.X, owner._verticalOffset - offset.Y);
            };
            content.IndependentDisplayTransform = _display;
            if (_covers)
            {
                Rect? opaque = null; var moving = foreground.Select(slot => slot.Element).Append(content).ToArray();
                _backdrop = reservation.PublishHidden(() => feature.CreateLayer(_area, context => opaque = scene.PaintBackdrop(context, _area, content, moving)));
                _movesAtOnce = opaque is { } known && foreground.All(slot => IsCovered(slot, known));
            }
            // This layer only clips. The backdrop is a layer of its own: it covers whole pixels, the list may end between two.
            var surface = scene.SurfaceInfo!;
            _layers.Add(reservation.PublishHidden(() => feature.CreateLayer(_covers ? new Rect(bounds.X, bounds.Y, 1 / surface.ScaleX, 1 / surface.ScaleY) : bounds, _ => { })));
            _layers.Add(reservation.PublishHidden(() => feature.CreateLayer(new Rect(0, 0, _window.Width, _window.Height), Paint)));
            RecordCaretVersion();
            foreach (var slot in foreground)
                _layers.Add(reservation.PublishHidden(() => feature.CreateLayer(slot.Surface, context =>
                { if (_covers && !_movesAtOnce) scene.PaintRegion(context, slot.Surface); else PaintSlot(context, slot); })));
            var nodes = new List<IndependentCompositionTreeNode> { new(_layers[0], clip: new Rect(0, 0, bounds.Width, bounds.Height)), new(_layers[1], _layers[0]) };
            for (var i = 0; i < foreground.Length; i++) nodes.Add(new(_layers[i + 2], clip: foreground[i].Clip));
            if (_backdrop is not null) nodes.Insert(0, new(_backdrop));
            scene.GetRenderFeature<IRenderSurfaceIndependentCompositionTreeFeature>()!.SetTree(new(nodes));
            _caretReader = ReadCaret;
            content.IndependentCaretGeometry = _caretReader;
            scene.CompositionSurfaceChanging += End;
            owner.SizeChanged += End; viewport.SizeChanged += End; owner.Unloaded += Unloaded; owner.AncestryChanged += End; reservation.Revoked += End;
            _observation = observer.ObservePresentation(Presented);
            for (IDrawingElement? ancestor = viewport.VisualParent; ancestor is DrawingElement element; ancestor = ancestor.VisualParent)
            {
                element.Invalidated += ValidateGeometry; _lifetimeSubscriptions.Add(() => element.Invalidated -= ValidateGeometry);
                element.AncestryChanged += End; _lifetimeSubscriptions.Add(() => element.AncestryChanged -= End);
            }
            foreach (var slot in foreground)
            { slot.Element.Invalidated += ForegroundChanged; _lifetimeSubscriptions.Add(() => slot.Element.Invalidated -= ForegroundChanged); }
            if (scene.GetRenderFeature<IRenderSurfacePresentedTextInputFeature>() is { } bridge)
            {
                void BridgeChanged(object? sender, EventArgs args)
                {
                    // A caret can be rebound without replacing the presenter.
                    if (!bridge.IsBound && !ReferenceEquals(observer, scene.GetRenderFeature<IRenderSurfacePresentationObserverFeature>()))
                        End(sender, args);
                }
                bridge.Changed += BridgeChanged; _lifetimeSubscriptions.Add(() => bridge.Changed -= BridgeChanged);
            }
            _handover = scene.Decorations.BeginHandover(this);
            return true;
        }
        IIndependentCompositionLayer IDrawingLayerReplacement.Layer => _backdrop ?? _layers[0];
        bool IDrawingLayerReplacement.MovesAtOnce => _movesAtOnce;
        bool IDrawingLayerReplacement.IsMotionPresented => _motion?.TryGetPresentation(out _) == true;
        void IDrawingLayerReplacement.SharedRemoved()
        {
            if (_backdrop is null || _disposed) return;
            _removed = true;
            if (_backdrop is not IIndependentCompositionVisibilityLayer visibility) return;
            visibility.MarkSharedFrame(); _removal = visibility.LastWrite;
        }
        private bool IsRemovalOnScreen() => _backdrop is { } layer && _removed && ++_framesSinceRemoval >= 2 &&
            (!DrawingLayerHandover.Confirms(layer) || DrawingLayerHandover.OnScreen(layer, _removal));
        /// <summary>The parts of a slot that lie apart from the backdrop. Nothing scrolls there.</summary>
        private IEnumerable<Rect> Outside(Rect slot)
        {
            var inner = DrawingEffectBounds.Intersect(slot, _area);
            if (inner.IsEmpty) { yield return slot; yield break; }
            if (inner.Top > slot.Top) yield return new(slot.X, slot.Y, slot.Width, inner.Top - slot.Top);
            if (inner.Bottom < slot.Bottom) yield return new(slot.X, inner.Bottom, slot.Width, slot.Bottom - inner.Bottom);
            if (inner.Left > slot.Left) yield return new(slot.X, inner.Top, inner.Left - slot.Left, inner.Height);
            if (inner.Right < slot.Right) yield return new(inner.Right, inner.Top, slot.Right - inner.Right, inner.Height);
        }
        // Those parts carry the scene behind them too, which must be opaque there. One layer has only one opacity.
        private bool IsCovered(DrawingInterleavedSnapshotPlan.Slot slot, Rect opaque)
        {
            var visible = DrawingEffectBounds.Intersect(slot.Surface, slot.Clip.Offset(slot.Surface.X, slot.Surface.Y));
            var outside = visible.IsEmpty ? [] : Outside(visible).ToArray();
            return outside.Length == 0 || slot.Opacity == 1 && outside.All(part => DrawingOpaqueFill.Contains(opaque, part));
        }
        bool IDrawingLayerReplacement.CanReveal => _covers;
        void IDrawingLayerReplacement.Reveal() => _layers[0].InOneCommit(() =>
        {
            _backdrop!.SetValue(LayerProperties.OpacityProperty, 1);
            for (var i = 0; i < foreground.Length; i++) _layers[i + 2].SetValue(LayerProperties.OpacityProperty, 1);
            _layers[1].SetValue(LayerProperties.OffsetXProperty, _window.X - _initial.X);
            _layers[1].SetValue(LayerProperties.OffsetYProperty, _window.Y - _initial.Y);
            _layers[1].SetValue(LayerProperties.OpacityProperty, content.Opacity);
            _layers[0].SetValue(LayerProperties.OpacityProperty, 1);
        });
        void IDrawingLayerReplacement.RemoveShared()
        {
            _suppressed.Add(content); _suppressed.AddRange(foreground.Select(slot => slot.Element));
            foreach (var element in _suppressed) scene.Decorations.SuppressSnapshot(element);
        }
        void IDrawingLayerReplacement.Fail(Exception error) => owner.IndependentEnded(this, error.Message, true);
        private void PaintSlot(IDrawingContext context, DrawingInterleavedSnapshotPlan.Slot slot)
        {
            if (_backdrop is null || !_movesAtOnce) { scene.PaintSubtreeSnapshot(context, slot.Element, slot.Local, excludeRootTransform: true); return; }
            // The shared slot may still be on screen. Over the backdrop only the slot itself is painted, because the list moves
            // under it; elsewhere the scene comes with it, or a translucent slot would show twice.
            foreach (var part in Outside(slot.Surface))
            {
                using var state = context.Save();
                context.ConcatTransform(DrawingTransform.Translation(part.X - slot.Surface.X, part.Y - slot.Surface.Y));
                context.ClipRectangle(new Rect(0, 0, part.Width, part.Height));
                scene.PaintRegion(context, part);
            }
            var inner = DrawingEffectBounds.Intersect(slot.Surface, _area); if (inner.IsEmpty) return;
            using var inside = context.Save();
            context.ClipRectangle(inner.Offset(-slot.Surface.X, -slot.Surface.Y));
            scene.PaintSubtreeSnapshot(context, slot.Element, slot.Local, excludeRootTransform: true);
        }
        private IndependentCompositionContentUpdate[] ForegroundUpdates()
            => foreground.Select((slot, index) => new IndependentCompositionContentUpdate(_layers[index + 2], context => PaintSlot(context, slot))).ToArray();
        private void ValidateGeometry(object? sender, EventArgs args)
        {
            if (_disposed || owner._preparingIndependentScroll) return;
            var current = DrawingVisualGeometry.GetBounds(scene, viewport, new Rect(0, 0, owner.ViewportWidth, owner.ViewportHeight));
            var slots = DrawingInterleavedSnapshotPlan.Analyze(scene, content);
            if (current != bounds || !ReferenceEquals(content.VisualParent, viewport) || slots is null || !slots.SequenceEqual(foreground)) End(sender, args);
        }
        private void ForegroundChanged(object? sender, EventArgs args)
        {
            if (_disposed || owner._preparingIndependentScroll) return;
            if (!_active) { _preactivationDirty = true; return; }
            _foregroundWork ??= scene.ScheduleBeforeRender(owner, () => { _foregroundWork = null; RefreshForeground(); }, () => End(null, EventArgs.Empty));
        }
        private void RefreshForeground()
        {
            if (_disposed || foreground.Length == 0) return;
            var previous = owner._preparingIndependentScroll; owner._preparingIndependentScroll = true;
            try
            {
                var current = DrawingInterleavedSnapshotPlan.Analyze(scene, content);
                if (current is null || !current.SequenceEqual(foreground)) throw new InvalidOperationException("Foreground geometry changed during scrolling.");
                _layers[0].InOneCommit(() =>
                {
                    scene.GetRenderFeature<IRenderSurfaceIndependentCompositionContentFeature>()!.UpdateContents(ForegroundUpdates());
                    if (!_covers || _movesAtOnce || _slotsShown) return;
                    _slotsShown = true;
                    for (var i = 0; i < foreground.Length; i++) if (foreground[i].Opacity != 1) _layers[i + 2].SetValue(LayerProperties.OpacityProperty, foreground[i].Opacity);
                });
            }
            catch (Exception error) { owner.IndependentEnded(this, error.Message, true); }
            finally { owner._preparingIndependentScroll = previous; }
        }
        private void RecordCaretVersion()
        {
            var version = (_layers[1] as IIndependentCompositionContentVersionLayer)?.ContentVersion ?? 0;
            _carets[version] = _preparedCaret;
            if (_carets.Count > 16)
            { var shown = Presentation?.ContentVersion ?? -1; foreach (var key in _carets.Keys.OrderBy(value => value).Where(value => value != shown).Take(_carets.Count - 16).ToArray()) _carets.Remove(key); }
        }
        private Rect? ReadCaret(IDrawingElement editor)
        {
            if (Presentation is not { } shown) return ReferenceEquals(_preparedCaret.Editor, editor) ? _preparedCaret.Bounds : null;
            if (_carets.TryGetValue(shown.ContentVersion, out var caret) && ReferenceEquals(editor, caret.Editor))
                return caret.Bounds?.Offset(shown.Window.X - _window.X, shown.Window.Y - _window.Y);
            return null;
        }
        private void ObserveContent()
        {
            foreach (var unsubscribe in _contentSubscriptions) unsubscribe(); _contentSubscriptions.Clear();
            var pending = new Stack<IDrawingElement>(); pending.Push(content); var seen = new HashSet<IDrawingElement>();
            while (pending.Count != 0)
            {
                var node = pending.Pop();
                if (!seen.Add(node) || seen.Count > 1024 || node is not DrawingElement element || scene.Animations.HasWorkFor(element) ||
                    element.CompositionVisual is { IsDisposed: false } || node is ICompositionContentRequirementsProvider { CompositionRequirements: not CompositionContentRequirements.None } ||
                    node is ITextCaretSource && scene.GetRenderFeature<IRenderSurfacePresentedTextInputFeature>() is not { IsBound: true })
                    throw new NotSupportedException("This scrolling content needs shared or IME-coordinated rendering.");
                element.Invalidated += ContentChanged; _contentSubscriptions.Add(() => element.Invalidated -= ContentChanged);
                void ContributorsChanged(MicroSugar.Mxui.Data.BindableProperty property) { _contentRevision++; }
                element.BindableContributorsChanged += ContributorsChanged; _contentSubscriptions.Add(() => element.BindableContributorsChanged -= ContributorsChanged);
                void SizeChanged(object? sender, EventArgs args) { if (_painting) _contentRevision++; ContentChanged(sender, args); }
                element.SizeChanged += SizeChanged; _contentSubscriptions.Add(() => element.SizeChanged -= SizeChanged);
                if (node is IDrawingContainer container) foreach (var child in container.Children) pending.Push(child);
            }
        }
        void IDrawingLayerReplacement.Activate()
        {
            if (_disposed || _active) return;
            try
            {
                if (_preactivationDirty)
                {
                    owner._preparingIndependentScroll = true;
                    try
                    {
                        owner.PrepareIndependentViewport(_window); ObserveContent();
                        scene.GetRenderFeature<IRenderSurfaceIndependentCompositionContentFeature>()!.UpdateContents(new[] { new IndependentCompositionContentUpdate(_layers[1], Paint) });
                        RecordCaretVersion(); _preactivationDirty = false;
                    }
                    finally { owner._preparingIndependentScroll = false; }
                }
                var visibility = new List<IndependentScrollVisibility> { new(_layers[0], 1), new(_layers[1], content.Opacity) };
                for (var i = 0; i < foreground.Length; i++) visibility.Add(new(_layers[i + 2], _covers && !_movesAtOnce ? 1 : foreground[i].Opacity));
                if (_backdrop is not null) visibility.Add(new(_backdrop, 1));
                _motion = scrollFeature.StartScroll(_layers[1], Request(_initial, owner._velocity, _window), visibility);
                _active = true;
            }
            catch (Exception error) when (ReferenceEquals(owner._independentScroll, this)) { owner.IndependentEnded(this, error.Message, true); }
        }
        private void Presented()
        {
            try
            {
                if (_disposed || !_active || _motion?.TryGetPresentation(out var shown) != true) return;
                if (!shown.Window.Equals(_window)) return; // Previous submitted window while the atomic handoff is in flight.
                _last = shown.Sample;
                owner._preparingIndependentScroll = true;
                owner.RaiseScrollChanged();
                // The shared frame without the list is on screen: show the live scene behind it again.
                if (IsRemovalOnScreen()) { _backdrop!.SetValue(LayerProperties.OpacityProperty, 0); _backdrop = null; }
                if (foreground.Length != 0)
                {
                    RefreshForeground(); if (_disposed) return;
                }
                if (shown.Sample.IsCompleted) { owner.IndependentEnded(this, "Independent inertia completed.", false, completed: true); return; }
                if (!shown.Sample.NeedsContent) return;
                var next = Window(shown.Sample.Offset, shown.Sample.Velocity);
                if (next == default)
                {
                    owner.IndependentEnded(this, "The replacement window exceeds the available layer budget.", true);
                    return;
                }
                if (next.Equals(_window)) throw new InvalidOperationException("No further virtualized window can be prepared.");
                var previous = _window; _window = next;
                try { owner.PrepareIndependentViewport(next); ObserveContent(); _motion.UpdateWindow(Request(shown.Sample.Offset, shown.Sample.Velocity, next), Paint); RecordCaretVersion(); }
                catch { _window = previous; throw; }
            }
            catch (Exception error) { owner.IndependentEnded(this, error.Message, true); }
            finally { owner._preparingIndependentScroll = false; }
        }
        private void ContentChanged(object? sender, EventArgs args)
        {
            if (_disposed || owner._preparingIndependentScroll) return;
            if (!_active) { _preactivationDirty = true; return; }
            owner.IndependentEnded(this, $"Scrolling content changed ({sender?.GetType().Name}, rendering={scene.IsRendering}); continuing from the submitted offset.", true);
        }
        private void Unloaded(object? sender, EventArgs args) => owner.IndependentEnded(this, "Scroll viewer unloaded.", false);
        private void End(object? sender, EventArgs args)
        {
            var attached = ReferenceEquals(owner.VisualRoot, scene) && ReferenceEquals(owner._content ?? owner._items, content)
                && ReferenceEquals(content.VisualParent, viewport) && !scene.IsCompositionSurfaceChanging;
            owner.IndependentEnded(this, "Scroll host, layout or reservation changed.", attached);
        }
        private sealed class Finished(NativeCompositionLayerReservation reservation, IDisposable motion) : IDisposable
        { public void Dispose() { try { reservation.Dispose(); } finally { motion.Dispose(); } } }
        public void Dispose() => Withdraw(false);
        internal void Withdraw(bool completed)
        {
            if (_disposed) return; _disposed = true;
            if (_handover is { } handover) { _handover = null; scene.Decorations.CancelHandover(handover); }
            scene.CompositionSurfaceChanging -= End;
            owner.SizeChanged -= End; viewport.SizeChanged -= End; owner.Unloaded -= Unloaded; owner.AncestryChanged -= End; reservation.Revoked -= End;
            foreach (var unsubscribe in _contentSubscriptions) unsubscribe(); _contentSubscriptions.Clear();
            foreach (var unsubscribe in _lifetimeSubscriptions) unsubscribe(); _lifetimeSubscriptions.Clear();
            if (ReferenceEquals(content.IndependentDisplayTransform, _display)) content.IndependentDisplayTransform = null;
            if (ReferenceEquals(content.IndependentCaretGeometry, _caretReader)) content.IndependentCaretGeometry = null;
            _carets.Clear(); _preparedCaret = default;
            var cleanup = new DrawingNotificationBatch();
            var foregroundWork = _foregroundWork; _foregroundWork = null;
            if (foregroundWork is not null) cleanup.Run(foregroundWork.Dispose);
            if (_observation is { } observation) cleanup.Run(observation.Dispose);
            // Keep the final clock-driven pixels until the restored shared viewport has painted.
            // Cancellation and host teardown still release the reservation immediately.
            if (completed && scrollFeature is ClockScrollFeature && _motion is not null)
                scene.Decorations.Retire(owner, new Finished(reservation, _motion), reservation);
            else
            {
                // Cancelling a clock writes its first offset back. Its layers go first, so that offset never appears.
                if (scrollFeature is ClockScrollFeature) cleanup.Run(reservation.Dispose);
                if (_motion is { } motion) cleanup.Run(motion.Dispose);
                cleanup.Run(reservation.Dispose);
            }
            foreach (var element in _suppressed) cleanup.Run(() => scene.Decorations.RestoreSnapshot(element));
            _suppressed.Clear(); _layers.Clear(); cleanup.ThrowIfAny();
        }
    }
}
