using CoreAnimation;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Apple;
using MicroSugar.Mxui.Rendering.Composition;
#if IOS
namespace MicroSugar.Mxui.iOS.Rendering;
#else
namespace MicroSugar.Mxui.macOS.Rendering;
#endif

// CALayer drives playback independently; optional display callbacks observe metadata only.
internal sealed class AppleIndependentComposition : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature, IIndependentCompositionContentCapabilitiesProvider, IIndependentCompositionPresentedInputCapabilities, IIndependentCompositionPresentedProjectionCapabilities, IRenderSurfacePresentationObserverFeature, IRenderSurfaceIndependentCompositionActivationFeature, IDisposable
{
    public bool SupportsContentUpdates => true;
    public bool SupportsPresentedTransforms => true;
    public bool SupportsPresentedProjections => true;
    private CompositionPresentationObserver? _presentationObserver;
    public IDisposable ObservePresentation(Action changed)
    { Check(); return (_presentationObserver ??= new(_host, _post, () => _layers.Any(layer => layer.IsMoving))).Observe(changed); }
    private void PresentationChanged() => _presentationObserver?.Invalidate();
    public IIndependentCompositionAnimation StartAnimationGroup(IIndependentCompositionLayer root,
        IndependentCompositionAnimationGroup animation, IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        ArgumentNullException.ThrowIfNull(animation);
        return Activate<IIndependentCompositionAnimation>(root, values, (target, baseline) =>
        {
            var plan = target.Plan(animation, baseline);
            return () => target.StartGroup(plan);
        });
    }

    public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer root,
        IndependentSpringAnimation animation, IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        ArgumentNullException.ThrowIfNull(animation);
        return Activate<IIndependentSpringAnimation>(root, values, (target, _) =>
        {
            target.ReadInitial(animation.Property);
            var scale = animation.Property == CompositionVisual.OffsetXProperty ? _surface.Info.ScaleX : _surface.Info.ScaleY;
            var track = MotionTracks.Spring(animation, scale) ?? throw new NotSupportedException("Spring exceeds the key frame budget.");
            return () => new ClockSpring(target, animation, scale, track);
        });
    }

    private T Activate<T>(IIndependentCompositionLayer root, IReadOnlyList<IndependentCompositionInitialValue> values,
        Func<Layer, Func<CompositionProperty<double>, double>, Func<T>> prepare) where T : class, IIndependentCompositionAnimation
    {
        Check();
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count > 96 || NativeLayers.Resolve(root) is not Layer target || !ReferenceEquals(target.Owner, this))
            throw new ArgumentException("Invalid activation root or value budget.");
        var pending = new Dictionary<(Layer, CompositionProperty<double>), double>();
        var changes = values.Select(value =>
        {
            if (value is null || NativeLayers.Resolve(value.Layer) is not Layer layer || !ReferenceEquals(layer.Owner, this) ||
                !pending.TryAdd((layer, value.Property), value.Value))
                throw new ArgumentException("Foreign or duplicate activation value.");
            var previous = layer.ReadInitial(value.Property);
            var otherAxis = value.Property == CompositionVisual.RotationAngleXProperty ? CompositionVisual.RotationAngleYProperty
                : value.Property == CompositionVisual.RotationAngleYProperty ? CompositionVisual.RotationAngleXProperty : null;
            if (otherAxis is not null && value.Value != 0 &&
                (pending.TryGetValue((layer, otherAxis), out var angle) ? angle : layer.ReadInitial(otherAxis)) != 0)
                throw new NotSupportedException("Core Animation projects one non-zero axis at a time.");
            return (Layer: layer, value.Property, value.Value, Previous: previous);
        }).ToArray();
        // Plan against the pending model without making any layer visible yet.
        var start = prepare(target, property => pending.TryGetValue((target, property), out var value)
            ? value : target.ReadInitial(property));
        // Queue observation before publishing. A failed host post must not strand a running clock.
        PresentationChanged();
        T? handle = null;
        Layer.Change(() =>
        {
            int written = 0;
            try
            {
                foreach (var change in changes)
                {
                    written++;
                    change.Layer.WriteInitial(change.Property, change.Value);
                }
                handle = start();
            }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error, changes.Take(written).Reverse()
                    .Select(change => (Action)(() => change.Layer.WriteInitial(change.Property, change.Previous))).ToArray());
                throw;
            }
        });
        return handle!;
    }

    public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
    {
        Check();
        IndependentCompositionContentTransaction.Run(updates,
            layer => NativeLayers.Resolve(layer) is Layer owned && ReferenceEquals(owned.Owner, this) ? owned : throw new ArgumentException("Foreign content layer."),
            (layer, update) => layer.PrepareContent(update), Layer.Change, Dispose);
    }
    private readonly IRenderSurfaceHost _host;
    private IRenderSurface _surface => _host.Surface;
    private readonly CALayer _parent;
    internal bool HasLayers => _layers.Count != 0;
    private readonly Func<RenderSurfaceInfo, Action<IDrawingContext>, (IOSurface.IOSurface Image, bool Pending)>? _capture;
    private readonly NSString? _contentsKey;
    internal AppleIndependentComposition(IRenderSurfaceHost host, CALayer parent,
        Func<RenderSurfaceInfo, Action<IDrawingContext>, (IOSurface.IOSurface Image, bool Pending)> capture, Action<Action> post)
        : this(host, parent, (Func<RenderSurfaceInfo, Action<CGImage>, IDrawingSession>)((_, _) => throw new NotSupportedException()), post)
    { _capture = capture; _contentsKey = new NSString("contents"); }

    internal void RefreshPendingShaders()
    {
        if (_disposed) return;
        foreach (var layer in _layers.ToArray()) layer.RefreshPendingShader();
    }

    private readonly Func<RenderSurfaceInfo, Action<CGImage>, IDrawingSession> _draw;
    private readonly Action<Action> _post;
    private readonly HashSet<Layer> _layers = new();
    private (Layer Layer, Layer? Parent, Rect? Clip)[] _tree = [];
    private long _bytes;
    private bool _disposed;
    private const long Budget = 64L * 1024 * 1024;
    public string Backend => "Core Animation / independent decorative CALayers";
    // 2D scalars plus 3D projection: transform.rotation.x / .y about the projection center, perspective in the clip's
    // sublayerTransform. Both angles non-zero at once is refused (Core Animation's key-path rotation order is not X-then-Y).
    private static readonly IndependentCompositionCapabilities Capabilities = new(IndependentCompositionExecution.PlatformClock,
        IndependentCompositionProperties.All | IndependentCompositionProperties.Projection,
        IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames);
    public IndependentCompositionCapabilities IndependentCapabilities => Capabilities;
    public IndependentCompositionGroupGuarantees GroupGuarantees => AppleCompositionGroupPlan.Guarantees | IndependentCompositionGroupGuarantees.ExactProjectionPixels;
    public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(_host);
    public AppleIndependentComposition(IRenderSurfaceHost host, CALayer parent,
        Func<RenderSurfaceInfo, Action<CGImage>, IDrawingSession> draw, Action<Action> post)
    { _host = host; _parent = parent; _draw = draw; _post = post; host.StateChanged += Changed; }
    private static void Thread()
    { if (!NSThread.IsMain) throw new InvalidOperationException("Composition belongs to the Apple main thread."); }
    private void Check()
    {
        Thread();
        if (_disposed) throw new ObjectDisposedException(nameof(AppleIndependentComposition));
        if (!_surface.IsAvailable || !_host.IsVisible) throw new InvalidOperationException("A visible surface is required.");
    }
    public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        => NativeLayers.Publish(hidden => CreateTrackedLayer(bounds, painter, hidden));
    private IIndependentCompositionLayer CreateTrackedLayer(Rect bounds, Action<IDrawingContext> painter, bool hidden)
    {
        Check();
        if (_layers.Count >= 16) throw new InvalidOperationException("Independent layer count budget exceeded.");
        var layer = new Layer(this); _layers.Add(layer);
        _tree = _tree.Concat(new[] { (layer, (Layer?)null, (Rect?)null) }).ToArray();
        try { if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0); layer.Update(bounds, painter); return layer; }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, layer.Dispose); throw; }
    }
    public void SetTree(IndependentCompositionTree tree)
    {
        Check(); ArgumentNullException.ThrowIfNull(tree);
        if (tree.Nodes.Count != _layers.Count) throw new ArgumentException("A tree must describe every live layer of this host.", nameof(tree));
        var nodes = new (Layer Layer, Layer? Parent, Rect? Clip)[tree.Nodes.Count];
        var resolved = new Dictionary<IIndependentCompositionLayer, Layer>();
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = tree.Nodes[i];
            if (NativeLayers.Resolve(node.Layer) is not Layer layer || !ReferenceEquals(layer.Owner, this)) throw new ArgumentException("Foreign native layer.", nameof(tree));
            resolved.Add(node.Layer, layer); nodes[i] = (layer, node.Parent is null ? null : resolved[node.Parent], node.Clip);
        }
        var now = CAAnimation.CurrentMediaTime();
        var localTimes = _layers.ToDictionary(layer => layer, layer => layer.LocalTime(now));
        var previousTiming = _layers.ToDictionary(layer => layer, layer => layer.CaptureTiming());
        var previous = _tree;
        try
        {
            Layer.Change(() =>
            {
                foreach (var node in nodes) node.Layer.Attach(node.Parent, node.Clip);
                // Preserve each local timeline across reparenting; parent-first order is
                // essential when an ancestor has a paused or rate-adjusted native clock.
                foreach (var node in nodes) node.Layer.PreserveTime(now, localTimes[node.Layer]);
            });
            _tree = nodes; PresentationChanged();
        }
        catch (Exception original)
        {
            try { Layer.Change(() => { foreach (var node in previous) node.Layer.Attach(node.Parent, node.Clip); foreach (var pair in previousTiming) pair.Key.RestoreTiming(pair.Value); }); }
            catch (Exception rollback) { try { Dispose(); } catch { } throw new AggregateException("Native tree rollback failed; target retired.", original, rollback); }
            throw;
        }
    }
    private void Changed(object? sender, EventArgs args)
    {
        DrawingSessionCleanup.Run(_layers.ToArray().Select<Layer, Action>(layer => () =>
        {
            if (!_surface.IsAvailable || !_host.IsVisible || !layer.Matches(_surface.Info)) layer.Dispose();
            else layer.RefreshClip();
        }).ToArray());
    }
    internal void ReleaseLayers() =>
        DrawingSessionCleanup.Run(_layers.ToArray().Select<Layer, Action>(l => l.Dispose).ToArray());
    public void Dispose()
    {
        Thread(); if (_disposed) return; _disposed = true; _presentationObserver?.Dispose();
        _host.StateChanged -= Changed;
        DrawingSessionCleanup.Run(ReleaseLayers, () => _contentsKey?.Dispose());
    }
    private sealed class Layer : IIndependentCompositionVisibilityLayer, IIndependentCompositionGroupLayer, IIndependentCompositionRasterizationLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        public bool SupportsPresentedTransforms => true;
        public bool SupportsPresentedProjections => true;
        public long ContentVersion { get; private set; }
        private const string VersionName = "mxui.content-version";
        private readonly CALayer _versionMarker = new() { Name = VersionName };
        private long _sampleFrame, _presentedContentVersion;
        internal bool IsMoving => _presentedContentVersion < ContentVersion || _group is { IsCanceled: false, IsPaused: false, IsCompleted: false } || _animations.Values.Any(animation => !animation.IsCanceled && !animation.IsPaused && !animation.IsCompleted);
        private long NextVersion => ContentVersion < 9007199254740991L ? ContentVersion + 1 : throw new InvalidOperationException("Native content version exhausted its exact numeric domain.");
        private void RecordContent() { ContentVersion = NextVersion; _owner.PresentationChanged(); }
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        {
            Check(); presentation = default;
            // ConvertPointToLayer below includes every affine ancestor. The manual
            // projection path only knows the pivot and depth of a standalone root.
            for (var ancestor = _parentLayer; ancestor is not null; ancestor = ancestor._parentLayer)
                if (_projected || ancestor._projected) return false;
            using var shown = _pixels.PresentationLayer;
            using var parent = _owner._parent.PresentationLayer;
            // The zero-size marker is committed with Contents in the SAME transaction.
            // Read it from this presentation-tree copy; CGImage pointer identity is not
            // a cross-process content-version protocol and is deliberately not used.
            using var marker = shown?.Sublayers?.FirstOrDefault(layer => layer.Name == VersionName);
            if (shown is null || parent is null || marker is null) return false;
            var version = (double)marker.ZPosition;
            if (!double.IsFinite(version) || version < 1 || version > ContentVersion || version != Math.Truncate(version)) return false;
            if (_projected)
            {
                // Presented key paths of the projected layer (radians), composed with its fixed depth and center.
                double Read(string key) { using var path = new NSString(key); return shown.ValueForKeyPath(path) is NSNumber number ? number.DoubleValue : 0; }
                var degrees = 180 / Math.PI;
                var homography = DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(Bounds.X + Read("transform.translation.x"), Bounds.Y + Read("transform.translation.y")))
                    .Concat(IndependentCompositionProjection.Compute(Read("transform.rotation.x") * degrees, Read("transform.rotation.y") * degrees, _depth, new Point(_centerX, _centerY)))
                    .Concat(DrawingTransform.Rotation(Read("transform.rotation.z")).Concat(DrawingTransform.Scaling(Read("transform.scale.x"), Read("transform.scale.y"))));
                _presentedContentVersion = (long)version;
                presentation = new(++_sampleFrame, Generation, homography, (long)version, IndependentCompositionSampleSource.NativePresentationTree);
                return true;
            }
            var origin = shown.ConvertPointToLayer(new CGPoint(0, 0), parent);
            var x = shown.ConvertPointToLayer(new CGPoint(1, 0), parent);
            var y = shown.ConvertPointToLayer(new CGPoint(0, 1), parent);
            var transform = new DrawingTransform(x.X - origin.X, x.Y - origin.Y, y.X - origin.X, y.Y - origin.Y, origin.X, origin.Y);
            _presentedContentVersion = (long)version;
            presentation = new(++_sampleFrame, Generation, transform, (long)version, IndependentCompositionSampleSource.NativePresentationTree);
            return true;
        }
        private readonly AppleIndependentComposition _owner;
        internal AppleIndependentComposition Owner => _owner;
        private Layer? _parentLayer;
        private readonly CAShapeLayer _mask = new();
        private readonly CALayer _clip = new() { MasksToBounds = true, AnchorPoint = new CGPoint(0, 0) };
        private readonly CALayer _pixels = new() { AnchorPoint = new CGPoint(0, 0), AllowsGroupOpacity = true };
        private readonly Dictionary<CompositionProperty<double>, double> _values = new();
        private readonly Dictionary<CompositionProperty<double>, Animation> _animations = new();
        private AppleCompositionGroupSession? _group;
        private readonly double _scaleX, _scaleY;
        private long _bytes;
        private bool _updating;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true, scale);
        public bool IsDisposed { get; private set; }
        public long Generation { get; }
        public Rect Bounds { get; private set; }
        public Exception? LastCallbackError { get; private set; }
        // Both the shared bitmap and the overlay belong to the same Core Animation tree.
        // Hide the retiring overlay in the replacement frame's transaction. The scheduler
        // retains its resources until the next frame, even if no display tick intervenes.
        public void MarkSharedFrame() => Change(() => _clip.Hidden = true);
        public long LastWrite => 0;
        public bool IsOnScreen(long write) => IsShown;

        // IsShown compares the retired overlay only; it does not read the opacity back.
        public bool ConfirmsVisibility => false;
        public bool IsShown
        {
            get
            {
                using var shown = _clip.PresentationLayer;
                return shown is not null && shown.Hidden == _clip.Hidden;
            }
        }

        public Layer(AppleIndependentComposition owner)
        {
            _owner = owner; var info = owner._surface.Info;
            Generation = info.Generation; _scaleX = info.ScaleX; _scaleY = info.ScaleY;
            // Adding a layer can itself implicitly fade the old and new content.
            try
            {
                Change(() =>
                {
                    _pixels.AddSublayer(_versionMarker);
                    _clip.AddSublayer(_pixels);
                    owner._parent.AddSublayer(_clip);
                    RefreshClip();
                });
            }
            catch(Exception error) { DrawingSessionCleanup.Rollback(error,_pixels.RemoveFromSuperLayer,_clip.RemoveFromSuperLayer,_mask.Dispose,_versionMarker.Dispose,_pixels.Dispose,_clip.Dispose); throw; }
        }
        public bool Matches(RenderSurfaceInfo info) => Generation == info.Generation && _scaleX == info.ScaleX && _scaleY == info.ScaleY;
        private void Check()
        { _owner.Check(); if (IsDisposed) throw new ObjectDisposedException(nameof(Layer)); if (!Matches(_owner._surface.Info)) throw new InvalidOperationException("Stale layer generation/DPI."); }
        internal static void Change(Action action)
        { CATransaction.Begin(); DrawingSessionCleanup.Run(() => { CATransaction.DisableActions = true; action(); }, CATransaction.Commit); }
        public void RefreshClip() => Change(() => { _clip.Frame = new CGRect(0, 0, _owner._surface.Info.LogicalSize.Width, _owner._surface.Info.LogicalSize.Height); _clip.MasksToBounds = _parentLayer is null; });
        internal double LocalTime(double hostTime) => _clip.ConvertTimeFromLayer(hostTime, null);
        internal (double Begin, double Offset, float Speed) CaptureTiming() => (_clip.BeginTime, _clip.TimeOffset, _clip.Speed);
        internal void RestoreTiming((double Begin, double Offset, float Speed) timing)
        { _clip.BeginTime = timing.Begin; _clip.TimeOffset = timing.Offset; _clip.Speed = timing.Speed; }
        internal void PreserveTime(double hostTime, double localTime)
        {
            _clip.BeginTime = (_parentLayer?._pixels ?? _owner._parent).ConvertTimeFromLayer(hostTime, null);
            _clip.TimeOffset = localTime; _clip.Speed = 1;
        }
        internal void Attach(Layer? parent, Rect? clip)
        {
            _clip.RemoveFromSuperLayer(); (parent?._pixels ?? _owner._parent).AddSublayer(_clip);
            _parentLayer = parent; _clip.MasksToBounds = parent is null;
            if (clip is { } bounds)
            {
                using var path = CGPath.FromRect(new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                _mask.Frame = _pixels.Bounds; _mask.Path = path; _pixels.Mask = _mask;
            }
            else _pixels.Mask = null;
        }
        private static string Key(CompositionProperty<double> property) => property.Name switch
        {
            "Opacity" => "opacity", "OffsetX" => "transform.translation.x", "OffsetY" => "transform.translation.y",
            "ScaleX" => "transform.scale.x", "ScaleY" => "transform.scale.y", "RotationAngle" => "transform.rotation.z",
            "RotationAngleX" => "transform.rotation.x", "RotationAngleY" => "transform.rotation.y",
            "PerspectiveDepth" or "CenterPoint.X" or "CenterPoint.Y" => string.Empty,
            _ => throw new NotSupportedException("Unsupported independent property.")
        };
        // 3D projection: the pixel layer pivots about the center (anchor), the clip carries the perspective about the same
        // surface point. Entered on first use; a projected layer keeps this placement until disposal.
        private double _depth, _centerX, _centerY, _angleX, _angleY;
        private bool _projected;
        private void PlacePixels(Rect bounds)
            => _pixels.Position = _projected ? new CGPoint(bounds.X + _centerX, bounds.Y + _centerY) : new CGPoint(bounds.X, bounds.Y);
        private static bool IsFlip(IndependentDoubleAnimation request) =>
            (request.Property == CompositionVisual.RotationAngleXProperty || request.Property == CompositionVisual.RotationAngleYProperty)
            && (request.From != 0 || request.To != 0 || request.KeyFrames.Any(frame => frame.Value != 0));

        private void ApplyProjection(bool startingFlip = false)
        {
            if (!startingFlip && !_projected && _angleX == 0 && _angleY == 0) return;
            if (_angleX != 0 && _angleY != 0) throw new NotSupportedException("Core Animation projects one non-zero axis at a time; keep this flip shared.");
            _projected = true;
            var size = _owner._surface.Info.LogicalSize;
            _pixels.AnchorPoint = Bounds.Width > 0 && Bounds.Height > 0 ? new CGPoint(_centerX / Bounds.Width, _centerY / Bounds.Height) : new CGPoint(0, 0);
            PlacePixels(Bounds);
            var center = new CGPoint(Bounds.X + Baseline(CompositionVisual.OffsetXProperty) + _centerX, Bounds.Y + Baseline(CompositionVisual.OffsetYProperty) + _centerY);
            if (size.Width > 0 && size.Height > 0) _clip.AnchorPoint = new CGPoint(center.X / size.Width, center.Y / size.Height);
            _clip.Frame = new CGRect(0, 0, size.Width, size.Height);
            var perspective = CATransform3D.Identity;
            if (_depth > 0) perspective.M34 = (System.Runtime.InteropServices.NFloat)(-1 / _depth);
            _clip.SublayerTransform = perspective;
        }
        private double Baseline(CompositionProperty<double> property) => _values.TryGetValue(property, out var v) ? v :
            property == CompositionVisual.OpacityProperty || property == CompositionVisual.ScaleXProperty || property == CompositionVisual.ScaleYProperty ? 1 : 0;
        private void Write(CompositionProperty<double> property, double value)
        { Change(() => WriteCore(property, value)); _owner.PresentationChanged(); }
        private void WriteCore(CompositionProperty<double> property, double value)
        {
            if (property == CompositionVisual.PerspectiveDepthProperty) { _depth = value; ApplyProjection(); return; }
            if (property == CompositionVisual.CenterPointXProperty) { _centerX = value; ApplyProjection(); return; }
            if (property == CompositionVisual.CenterPointYProperty) { _centerY = value; ApplyProjection(); return; }
            var factor = 1d;
            if (property == CompositionVisual.RotationAngleXProperty) { _angleX = value; factor = Math.PI / 180; ApplyProjection(); }
            else if (property == CompositionVisual.RotationAngleYProperty) { _angleY = value; factor = Math.PI / 180; ApplyProjection(); }
            using var key = new NSString(Key(property)); using var number = NSNumber.FromDouble(value * factor); _pixels.SetValueForKeyPath(number, key);
        }
        // Only a committed snapshot may be retried. Replacing its contents also
        // replaces this callback, without restarting its Core Animation timeline.
        private Action<IDrawingContext>? _pendingShaderPainter;
        internal void RefreshPendingShader()
        {
            if (IsDisposed || _pendingShaderPainter is not { } painter) return;
            _pendingShaderPainter = null;
            try { UpdateContent(painter); }
            catch (Exception error) { Console.Error.WriteLine($"Metal snapshot refresh: {error.Message}"); }
        }

        public void Update(Rect bounds, Action<IDrawingContext> painter)
            => UpdateCore(bounds, painter, false);
        public void UpdateContent(Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true);
        internal PreparedCompositionContent PrepareContent(IndependentCompositionContentUpdate update)
        {
            Check(); if (_updating) throw new InvalidOperationException("Nested content transaction.");
            var density = update.RasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(Bounds, _owner._surface.Info, density);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            if (_owner._bytes + 2 * bytes > Budget) throw new InvalidOperationException("Independent pixel budget exceeded.");
            CGImage? next = null;
            var pending = false;
            IOSurface.IOSurface? surface = null;
            var previous = _owner._capture == null ? _pixels.Contents?.Clone() : null;
            var oldSurface = _owner._capture == null ? null : _pixels.ValueForKey(_owner._contentsKey!); var previousScale = _pixels.ContentsScale;
            _owner._bytes += 2 * bytes; _updating = true;
            return new(() =>
                {
                    if (_owner._capture is { } capture) { (surface, pending) = capture(info, update.Painter); return; }
                    var painted = false;
                    using var session = _owner._draw(info, image => { if (painted) next = image.Clone(); });
                    update.Painter(session.Context); Check(); painted = true;
                },
                () => { Check(); if (next is null && surface is null) throw new InvalidOperationException("Painter produced no image."); },
                () => { if (surface != null) _pixels.SetValueForKey(surface, _owner._contentsKey!); else _pixels.Contents = next; _pixels.ContentsScale = (System.Runtime.InteropServices.NFloat)info.ScaleX; _versionMarker.ZPosition = (System.Runtime.InteropServices.NFloat)(double)NextVersion; },
                () => { if (oldSurface != null) _pixels.SetValueForKey(oldSurface, _owner._contentsKey!); else _pixels.Contents = previous; _pixels.ContentsScale = previousScale; _versionMarker.ZPosition = (System.Runtime.InteropServices.NFloat)(double)ContentVersion; },
                () => { _owner._bytes += bytes - _bytes; _bytes = bytes; RasterScale = density; _pendingShaderPainter = pending ? update.Painter : null; RecordContent(); },
                () => DrawingSessionCleanup.Run(() => next?.Dispose(), () => previous?.Dispose(), () => surface?.Dispose(),
                    () => { _owner._bytes -= 2 * bytes; _updating = false; }));
        }
        private void UpdateCore(Rect bounds, Action<IDrawingContext> painter, bool contentOnly, Point? rasterScale = null)
        {
            Check(); if (painter is null) throw new ArgumentNullException(nameof(painter));
            if (_updating) throw new InvalidOperationException("Nested layer updates are not supported.");
            if (!contentOnly && _group is not null) throw new InvalidOperationException("Cancel the group before changing its bounds; use UpdateContent to preserve playback.");
            var density = rasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(bounds, _owner._surface.Info, density);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            if (_owner._bytes + 2 * bytes > Budget) throw new InvalidOperationException("Independent pixel budget exceeded.");
            _owner._bytes += 2 * bytes; _updating = true;
            var reserved = true;
            CGImage? next = null;
            try
            {
                var painted = false;
                var result = _owner._capture?.Invoke(info, painter);
                using var surface = result?.Image;
                if (surface == null)
                using (var session = _owner._draw(info, image => { if (painted) next = image.Clone(); }))
                { painter(session.Context); Check(); painted = true; }
                if (next is null && surface is null) throw new InvalidOperationException("Painter produced no image.");
                Change(() =>
                {
                    _pixels.Bounds = new CGRect(0, 0, bounds.Width, bounds.Height);
                    PlacePixels(bounds);
                    _pixels.ContentsScale = (System.Runtime.InteropServices.NFloat)info.ScaleX; if (surface != null) _pixels.SetValueForKey(surface, _owner._contentsKey!); else _pixels.Contents = next; _versionMarker.ZPosition = (System.Runtime.InteropServices.NFloat)(double)NextVersion;
                });
                _owner._bytes -= bytes + _bytes; reserved = false; _bytes = bytes; Bounds = bounds; RasterScale = density;
                _pendingShaderPainter = result?.Pending == true ? painter : null;
                RecordContent();
            }
            finally { if (reserved) _owner._bytes -= 2 * bytes; next?.Dispose(); _updating = false; }
        }
        internal double ReadInitial(CompositionProperty<double> property)
        {
            Check();
            _ = Key(property);
            if (_updating || _group is not null || _animations.ContainsKey(property))
                throw new InvalidOperationException("Initial values require idle slots.");
            return Baseline(property);
        }
        internal void WriteInitial(CompositionProperty<double> property, double value)
        {
            _values[property] = value;
            WriteCore(property, value);
        }
        public void SetValue(CompositionProperty<double> property, double value)
        {
            Check(); IndependentDoubleAnimation.ValidateValue(property, value); _ = Key(property);
            Change(() =>
            {
                _group?.Dispose();
                if (_animations.TryGetValue(property, out var old)) old.Cancel(false);
                _values[property] = value; WriteCore(property, value);
            });
        }
        private static CAAnimation CreateAnimation(IndependentDoubleAnimation request, string key, double factor)
        {
            if (request.KeyFrames.Count == 0)
            {
                var basic = CABasicAnimation.FromKeyPath(key);
                using var from = NSNumber.FromDouble(request.From * factor);
                using var to = NSNumber.FromDouble(request.To * factor);
                basic.From = from;
                basic.To = to;
                return basic;
            }

            // The compositor interpolates the sampled curve in its own clock domain.
            var curve = CAKeyFrameAnimation.FromKeyPath(key);
            var values = new NSNumber[request.KeyFrames.Count];
            var times = new NSNumber[values.Length];
            try
            {
                for (int i = 0; i < values.Length; i++)
                {
                    var frame = request.KeyFrames[i];
                    values[i] = NSNumber.FromDouble(frame.Value * factor);
                    times[i] = NSNumber.FromDouble(frame.Progress);
                }
                curve.Values = values;
                curve.KeyTimes = times;
                return curve;
            }
            catch { curve.Dispose(); throw; }
            finally
            {
                foreach (var value in values) value?.Dispose();
                foreach (var time in times) time?.Dispose();
            }
        }

        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request)
        {
            Check(); if (request is null) throw new ArgumentNullException(nameof(request)); if (Key(request.Property).Length == 0) throw new NotSupportedException("Perspective depth and the projection center are fixed: set them, or pass them as constant group members.");
            Animation? animation = null;
            Change(() =>
            {
                _group?.Dispose();
                var baseline = Baseline(request.Property);
                if (_animations.TryGetValue(request.Property, out var old)) old.Cancel(true);
                animation = new Animation(this, request, baseline); _animations.Add(request.Property, animation);
                try { animation.Start(); }
                catch (Exception error) { DrawingSessionCleanup.Rollback(error, () => animation.Cancel(true)); throw; }
            });
            _owner.PresentationChanged(); return animation!;
        }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
            => StartGroup(Plan(group, Baseline));

        internal AppleCompositionGroupPlan Plan(IndependentCompositionAnimationGroup group, Func<CompositionProperty<double>, double> baseline)
        {
            Check(); ArgumentNullException.ThrowIfNull(group);
            if (_updating || _group is not null || _animations.Count != 0)
                throw new InvalidOperationException("A group requires an idle, immutable layer.");
            var plan = new AppleCompositionGroupPlan(group, baseline);
            bool Turns(string name) => plan.Members.Any(member => member.Property.Name == name &&
                (member.Request.From != 0 || member.Request.To != 0 || member.Request.KeyFrames.Any(frame => frame.Value != 0) || member.Baseline != 0 || member.Previous != 0));
            if (Turns("RotationAngleX") && Turns("RotationAngleY"))
                throw new NotSupportedException("Core Animation projects one non-zero axis at a time; keep this flip shared.");
            return plan;
        }

        internal IIndependentCompositionAnimation StartGroup(AppleCompositionGroupPlan plan)
        {
            var native = new NativeGroup(this); var session = new AppleCompositionGroupSession(plan, native);
            native.Session = session; _group = session;
            session.Start(); _owner.PresentationChanged(); return session;
        }
        public void Dispose()
        {
            Thread(); if (IsDisposed) return; IsDisposed = true;
            _pendingShaderPainter = null;
            _owner._layers.Remove(this); _owner._bytes -= _bytes; _bytes = 0;
            var children = _owner._layers.Where(layer => ReferenceEquals(layer._parentLayer, this)).ToArray();
            _owner._tree = _owner._tree.Where(node => !node.Layer.IsDisposed).ToArray();
            DrawingSessionCleanup.Run(() => DrawingSessionCleanup.DisposeAll(children), () => _group?.Dispose(),
                () => DrawingSessionCleanup.Run(_animations.Values.ToArray().Select<Animation, Action>(a => () => a.Cancel(false)).ToArray()),
                () => Change(() => DrawingSessionCleanup.Run(_pixels.RemoveAllAnimations, () => _pixels.Contents = null,
                    () => _pixels.Mask = null, _pixels.RemoveFromSuperLayer, _clip.RemoveFromSuperLayer)), _mask.Dispose, _versionMarker.Dispose, _pixels.Dispose, _clip.Dispose);
        }
        private sealed class NativeGroup(Layer layer) : IAppleCompositionGroupNative
        {
            private const string GroupKey = "mxui.independent.group";
            internal AppleCompositionGroupSession? Session;
            private AppleCompositionGroupPlan? _plan;
            private AppleCompositionLayerTiming? _previousTiming;
            private CAAnimationGroup? _native;
            private readonly List<CAAnimation> _children = new();
            private CompletionDelegate? _listener;
            private volatile bool _released;

            public void Check(bool threadOnly = false) { if (threadOnly) Thread(); else layer.Check(); }
            public double ParentTime() => layer._clip.ConvertTimeFromLayer(CAAnimation.CurrentMediaTime(), null);
            public void Prepare(AppleCompositionGroupPlan plan, Action completed)
            {
                _plan = plan;
                _previousTiming = new(layer._pixels.BeginTime, layer._pixels.TimeOffset, layer._pixels.Speed);
                _native = new CAAnimationGroup { BeginTime = AppleCompositionGroupPlan.Origin, Duration = plan.Duration,
                    FillMode = CAFillMode.Both, RemovedOnCompletion = false };
                // A group timing function must not distort its children's shared time domain.
                using (var linear = CAMediaTimingFunction.FromControlPoints(0, 0, 1, 1)) _native.TimingFunction = linear;
                foreach (var member in plan.Members)
                {
                    var request = member.Request;
                    if (member.IsFixed) continue; // Written with the group baselines; constant for the whole group.
                    var child = CreateAnimation(request, member.KeyPath, member.Factor);
                    _children.Add(child);
                    child.BeginTime = request.Delay.TotalSeconds; child.Duration = request.Duration.TotalSeconds;
                    child.RepeatCount = request.IterationCount; child.AutoReverses = request.AutoReverse;
                    // Child delegates/removal are ignored by CAAnimationGroup. Fill is native:
                    // backwards covers delay only; after no-fill ends, the model baseline shows.
                    child.FillMode = request.HoldFinalValue ? CAFillMode.Both : CAFillMode.Backwards;
                    child.RemovedOnCompletion = false;
                    using var easing = request.Easing switch
                    {
                        CompositionEasing.EaseIn => CAMediaTimingFunction.FromControlPoints(.55f, .085f, .68f, .53f),
                        CompositionEasing.EaseOut => CAMediaTimingFunction.FromControlPoints(.25f, .46f, .45f, .94f),
                        CompositionEasing.EaseInOut => CAMediaTimingFunction.FromControlPoints(.455f, .03f, .515f, .955f),
                        _ => CAMediaTimingFunction.FromControlPoints(0, 0, 1, 1)
                    };
                    child.TimingFunction = easing;
                }
                _native.Animations = _children.Cast<CAAnimation>().ToArray();
                _listener = new CompletionDelegate(finished =>
                {
                    if (!finished || _released) return;
                    try
                    {
                        layer._owner._post(() =>
                        {
                            if (_released || layer.IsDisposed) return;
                            if (!layer._owner._surface.IsAvailable || !layer._owner._host.IsVisible || !layer.Matches(layer._owner._surface.Info))
                            { try { layer.Dispose(); } catch (Exception error) { Report(error); } return; }
                            completed();
                        });
                    }
                    catch (Exception error) { Report(error); }
                });
                _native.Delegate = _listener;
            }
            public void Transaction(Action changes)
            {
                if (layer.IsDisposed) { changes(); return; }
                CATransaction.Begin();
                DrawingSessionCleanup.Run(() => { CATransaction.DisableActions = true; changes(); }, () =>
                {
                    try { CATransaction.Commit(); }
                    catch (Exception error) { DrawingSessionCleanup.Rollback(error, Retire); }
                });
            }
            public void SetTiming(AppleCompositionLayerTiming timing)
            { layer._pixels.BeginTime = timing.BeginTime; layer._pixels.TimeOffset = timing.TimeOffset; layer._pixels.Speed = timing.Speed; }
            public void Install()
            {
                foreach (var member in _plan!.Members) layer.WriteCore(member.Property, member.Baseline);
                // CA animates the presentation layer only. A zero model angle will not trigger
                // projection, so install the pivot and depth after all fixed baselines are known.
                if (_plan.Members.Any(member => IsFlip(member.Request))) layer.ApplyProjection(startingFlip: true);
                layer._pixels.AddAnimation(_native!, GroupKey);
            }
            public void Restore(bool previous)
            {
                if (layer.IsDisposed || _plan is null) return;
                var steps = new List<Action> { () => layer._pixels.RemoveAnimation(GroupKey) };
                foreach (var member in _plan.Members) steps.Add(() =>
                {
                    var value = previous ? member.Previous : member.Baseline;
                    layer.WriteCore(member.Property, value);
                    if (!previous) layer._values[member.Property] = value;
                });
                steps.Add(() => { if (_previousTiming is { } timing) SetTiming(timing); });
                DrawingSessionCleanup.Run(steps.ToArray());
            }
            public void Release()
            {
                if (_released) return; _released = true;
                var native = _native; _native = null; var listener = _listener; _listener = null;
                var children = _children.ToArray(); _children.Clear();
                DrawingSessionCleanup.Run(() => { if (native is not null) native.Delegate = null!; },
                    () => native?.Dispose(), () => DrawingSessionCleanup.DisposeAll(children), () => listener?.Dispose());
            }
            public void Retire() => layer.Dispose();
            public void Detached() { if (ReferenceEquals(layer._group, Session)) layer._group = null; Session = null; }
            public void Report(Exception error) => layer.LastCallbackError = error;
            private sealed class CompletionDelegate(Action<bool> completed) : CAAnimationDelegate
            { public override void AnimationStopped(CAAnimation animation, bool finished) => completed(finished); }
        }
        private sealed class Animation : IIndependentCompositionAnimation
        {
            private readonly Layer _layer;
            private readonly IndependentDoubleAnimation _request;
            private readonly double _baseline;
            private CAAnimation? _native;
            private CompletionDelegate? _delegate;
            private double _started, _elapsed;
            private int _version;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            public Animation(Layer layer, IndependentDoubleAnimation request, double baseline)
            { _layer = layer; _request = request; _baseline = baseline; }
            private double Now => _layer._pixels.ConvertTimeFromLayer(CAAnimation.CurrentMediaTime(), null);
            public void Start()
            {
                if (IsFlip(_request)) _layer.ApplyProjection(startingFlip: true);
                _started = Now - _request.InitialPosition.TotalSeconds;
                Install(false);
            }
            private void Install(bool paused)
            {
                var version = ++_version; var key = Key(_request.Property);
                _layer._pixels.RemoveAnimation(key);
                _native?.Dispose(); _delegate?.Dispose();
                var factor = _request.Property == CompositionVisual.RotationAngleXProperty || _request.Property == CompositionVisual.RotationAngleYProperty ? Math.PI / 180 : 1;
                var animation = _native = CreateAnimation(_request, key, factor);
                animation.Duration = _request.Duration.TotalSeconds; animation.RepeatCount = _request.IterationCount;
                animation.AutoReverses = _request.AutoReverse;
                animation.FillMode = CAFillMode.Both; animation.RemovedOnCompletion = false;
                using var easing = _request.Easing switch
                {
                    CompositionEasing.EaseIn => CAMediaTimingFunction.FromControlPoints(.55f,.085f,.68f,.53f),
                    CompositionEasing.EaseOut => CAMediaTimingFunction.FromControlPoints(.25f,.46f,.45f,.94f),
                    CompositionEasing.EaseInOut => CAMediaTimingFunction.FromControlPoints(.455f,.03f,.515f,.955f),
                    _ => CAMediaTimingFunction.FromControlPoints(0,0,1,1)
                };
                animation.TimingFunction = easing;
                animation.Speed = paused ? 0 : 1;
                animation.BeginTime = paused ? 0 : _started + _request.Delay.TotalSeconds;
                animation.TimeOffset = paused ? Math.Max(0, _elapsed - _request.Delay.TotalSeconds) : 0;
                animation.Delegate = _delegate = new CompletionDelegate(finished =>
                {
                    if (!finished) return;
                    _layer._owner._post(() =>
                    {
                        if (IsCanceled || IsCompleted || IsPaused || _layer.IsDisposed || version != _version) return;
                        IsCompleted = true; _version++;
                        try
                        {
                            DrawingSessionCleanup.Run(() => _layer._pixels.RemoveAnimation(key),
                                () => _layer.Write(_request.Property, _request.HoldFinalValue ? _request.AutoReverse ? _request.From : _request.To : _baseline), Release);
                        }
                        catch (Exception error)
                        { _layer.LastCallbackError = error; try { _layer.Dispose(); } catch { } return; }
                        try { Completed?.Invoke(this, EventArgs.Empty); } catch (Exception error) { _layer.LastCallbackError = error; }
                        finally { Completed = null; }
                    });
                });
                _layer._pixels.AddAnimation(animation, key);
            }
            public void Pause()
            {
                _layer.Check(); if (IsCanceled || IsCompleted || IsPaused) return;
                _elapsed = Math.Max(0, Now - _started); IsPaused = true; Install(true);
            }
            public void Resume()
            {
                _layer.Check(); if (IsCanceled || IsCompleted || !IsPaused) return;
                _started = Now - _elapsed; IsPaused = false; Install(false);
            }
            public void Cancel(bool restore)
            {
                Thread(); if (IsCanceled) return; IsCanceled = true; IsPaused = false; _version++;
                _layer._animations.Remove(_request.Property); Completed = null;
                DrawingSessionCleanup.Run(() => _layer._pixels.RemoveAnimation(Key(_request.Property)),
                    () => { if (restore && !_layer.IsDisposed) _layer.Write(_request.Property, _baseline); }, Release);
            }
            private void Release()
            { var native = _native; _native = null; var listener = _delegate; _delegate = null;
                DrawingSessionCleanup.Run(() => { if (native is not null) native.Delegate = null!; }, () => native?.Dispose(), () => listener?.Dispose()); }
            public void Dispose() => Cancel(true);
            private sealed class CompletionDelegate(Action<bool> completed) : CAAnimationDelegate
            { public override void AnimationStopped(CAAnimation animation, bool finished) => completed(finished); }
        }
    }
}
