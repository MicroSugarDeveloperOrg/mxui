using System.Diagnostics;
using System.Threading;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.NativeWindows;

/// <summary>Optional HWND DirectComposition target. Native playback does not depend on
/// scene frames or the HWND message pump; optional input observers sample submission metadata.</summary>
public sealed class WindowsIndependentCompositionFeature : IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature, IIndependentCompositionContentCapabilitiesProvider, IIndependentCompositionPresentedInputCapabilities, IIndependentCompositionPresentedProjectionCapabilities, IRenderSurfacePresentationObserverFeature,
    IRenderSurfaceIndependentCompositionActivationFeature, IDisposable
{
    public bool SupportsContentUpdates => true;
    public bool SupportsPresentedTransforms => true;
    public bool SupportsPresentedProjections => true;
    private CompositionPresentationObserver? _presentationObserver;
    public IDisposable ObservePresentation(Action changed)
    {
        Check();
        return (_presentationObserver ??= new(_host, _post, () => _layers.Any(layer => layer.IsMoving) || _layers.Count != 0 && _native.LastFrameTimestamp() < _native.CommitTimestamp)).Observe(changed);
    }
    private void PresentationChanged() => _presentationObserver?.Invalidate();
    public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
    {
        Check();
        IndependentCompositionContentTransaction.Run(updates,
            layer => NativeLayers.Resolve(layer) is Layer owned && ReferenceEquals(owned.Owner, this) ? owned : throw new ArgumentException("Foreign content layer."),
            (layer, update) => layer.PrepareContent(update), action => { action(); _native.Commit(); }, Dispose);
    }
    IIndependentCompositionAnimation IRenderSurfaceIndependentCompositionActivationFeature.StartAnimationGroup(IIndependentCompositionLayer root,
        IndependentCompositionAnimationGroup animation, IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        if (animation is null) throw new ArgumentNullException(nameof(animation));
        return Activate(root, values, animation.Baselines.Select(value => value.Property), layer => layer.StartAnimationGroup(animation));
    }
    IIndependentSpringAnimation IRenderSurfaceIndependentCompositionActivationFeature.StartSpring(IIndependentCompositionLayer root,
        IndependentSpringAnimation animation, IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        if (animation is null) throw new ArgumentNullException(nameof(animation));
        var scale = animation.Property == CompositionVisual.OffsetXProperty ? _host.Surface.Info.ScaleX : _host.Surface.Info.ScaleY;
        var track = MotionTracks.Spring(animation, scale) ?? throw new NotSupportedException("Spring exceeds the key frame budget.");
        return Activate<IIndependentSpringAnimation>(root, values, new[] { animation.Property }, layer => new ClockSpring(layer, animation, scale, track));
    }
    /// <summary>Validate everything, then publish the initial values of all layers and the root clock in ONE native commit.</summary>
    private T Activate<T>(IIndependentCompositionLayer root, IReadOnlyList<IndependentCompositionInitialValue> values,
        IEnumerable<CompositionProperty<double>> animated, Func<Layer, T> start) where T : class, IIndependentCompositionAnimation
    {
        Check(); if (values is null) throw new ArgumentNullException(nameof(values));
        if (values.Count > 96 || NativeLayers.Resolve(root) is not Layer target || !ReferenceEquals(target.Owner, this))
            throw new ArgumentException("Invalid activation root or value budget.");
        var seen = new HashSet<(Layer, CompositionProperty<double>)>();
        var changes = values.Select(value => value is not null && NativeLayers.Resolve(value.Layer) is Layer layer && ReferenceEquals(layer.Owner, this) &&
            seen.Add((layer, value.Property)) ? (Layer: layer, value.Property, value.Value, Previous: layer.ReadInitial(value.Property))
            : throw new ArgumentException("Foreign or duplicate activation value.")).ToArray();
        var model = animated.Select(property => (Property: property, Previous: target.ReadInitial(property))).ToArray();
        T? handle = null;
        try
        {
            _native.Batch(() =>
            {
                foreach (var change in changes) change.Layer.WriteInitial(change.Property, change.Value);
                handle = start(target);
            });
            return handle!;
        }
        catch
        {
            // Uncommitted native writes stay pending. Put every value back before anything else commits, or retire the target.
            try
            {
                _native.Batch(() =>
                {
                    handle?.Dispose();
                    foreach (var value in model) target.WriteInitial(value.Property, value.Previous);
                    foreach (var change in changes) change.Layer.WriteInitial(change.Property, change.Previous);
                    _native.Commit();
                });
            }
            catch { try { Dispose(); } catch { /* Preserve the activation failure. */ } }
            throw;
        }
    }
    private readonly IRenderSurfaceHost _host;
    private readonly DirectCompositionInterop _native;
    private readonly Func<RenderSurfaceInfo, Action<IDrawingContext>, byte[]> _paint;
    private readonly Action<Action> _post;
    private readonly Action<WindowsIndependentCompositionFeature>? _idle;
    private readonly HashSet<Layer> _layers = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private long _bytes;
    private bool _disposed;
    private bool _idleQueued;
    private (Layer Layer, Layer? Parent, Rect? Clip)[] _tree = [];
    public static bool IsAvailable => DirectCompositionInterop.IsAvailable;
    public string Backend => "HWND / D3D11 + DirectComposition (DWM independent animation)";
    // 2D scalars plus 3D projection (Transform3DGroup effect: rotate X / Y and a perspective matrix about CenterPoint).
    private static readonly IndependentCompositionCapabilities Capabilities = new(IndependentCompositionExecution.PlatformClock,
        IndependentCompositionProperties.All | IndependentCompositionProperties.Projection, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames);
    public IndependentCompositionCapabilities IndependentCapabilities => Capabilities;
    // Transaction/time/coordinate guarantees do not prove shared/native raster equivalence of translated pixels. Projection
    // is the exact homography with bilinear sampling (WindowsCompositionProjectionTests reads the DWM output back).
    public IndependentCompositionGroupGuarantees GroupGuarantees =>
        IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels | IndependentCompositionGroupGuarantees.ExactProjectionPixels;
    internal Func<long>? PresentationTimestampOverride { get; set; }
    private long PresentationTimestamp() => PresentationTimestampOverride?.Invoke() ?? _native.LastFrameTimestamp();
    internal long NativeCommitCount => _native.CommitCount;
    internal Action? BeforeNativeCommit { get => _native.BeforeCommit; set => _native.BeforeCommit = value; }
    public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(_host);
    public WindowsIndependentCompositionFeature(IRenderSurfaceHost host, nint hwnd,
        Func<RenderSurfaceInfo, Action<IDrawingContext>, byte[]> paint, Action<Action> post)
        : this(host, hwnd, paint, post, null) { }
    public WindowsIndependentCompositionFeature(IRenderSurfaceHost host, nint hwnd,
        Func<RenderSurfaceInfo, Action<IDrawingContext>, byte[]> paint, Action<Action> post,
        Action<WindowsIndependentCompositionFeature>? idle)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _paint = paint ?? throw new ArgumentNullException(nameof(paint)); _post = post ?? throw new ArgumentNullException(nameof(post));
        _idle = idle;
        if (!IsAvailable || hwnd == 0) throw new NotSupportedException("A live Windows HWND and DWM composition are required.");
        _native = new DirectCompositionInterop(hwnd);
        try { _native.Committed += PresentationChanged; Refresh(); host.StateChanged += Changed; }
        catch { _native.Dispose(); throw; }
    }
    private void Thread() { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Native composition belongs to its host thread."); }
    private void Check()
    { Thread(); if (_disposed) throw new ObjectDisposedException(nameof(WindowsIndependentCompositionFeature)); if (!_host.Surface.IsAvailable || !_host.IsVisible) throw new InvalidOperationException("A visible surface is required."); _native.CheckDevice(); }
    private void Refresh()
    { var info = _host.Surface.Info; _native.ScaleRoot((float)info.ScaleX, (float)info.ScaleY); _native.Clip((float)info.LogicalSize.Width, (float)info.LogicalSize.Height); _native.Commit(); }
    private void Changed(object? sender, EventArgs args)
    {
        if (!_host.Surface.IsAvailable) { Dispose(); return; }
        Exception? failure = null;
        foreach (var layer in _layers.ToArray())
            try { if (!_host.IsVisible || !layer.Matches(_host.Surface.Info)) layer.Dispose(); } catch (Exception e) { failure ??= e; }
        try { Refresh(); } catch (Exception e) { failure ??= e; }
        if (!_host.IsVisible) QueueIdle();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        => NativeLayers.Publish(hidden => CreateTrackedLayer(bounds, painter, hidden));
    private IIndependentCompositionLayer CreateTrackedLayer(Rect bounds, Action<IDrawingContext> painter, bool hidden)
    {
        Check(); if (_layers.Count >= 16) throw new InvalidOperationException("Independent layer count budget exceeded.");
        var layer = new Layer(this); _layers.Add(layer);
        _tree = _tree.Concat(new[] { (layer, (Layer?)null, (Rect?)null) }).ToArray();
        try { if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0); layer.Update(bounds, painter); return layer; } catch { layer.Dispose(); throw; }
    }
    public bool IsDisposed => _disposed;
    public void SetTree(IndependentCompositionTree tree)
    {
        Check(); if (tree is null) throw new ArgumentNullException(nameof(tree));
        if (tree.Nodes.Count != _layers.Count) throw new ArgumentException("A tree must describe every live layer of this feature.", nameof(tree));
        var nodes = new (Layer Layer, Layer? Parent, Rect? Clip)[tree.Nodes.Count];
        var resolved = new Dictionary<IIndependentCompositionLayer, Layer>();
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = tree.Nodes[i];
            if (NativeLayers.Resolve(node.Layer) is not Layer layer || !ReferenceEquals(layer.Owner, this))
                throw new ArgumentException("A tree contains a foreign layer.", nameof(tree));
            resolved.Add(node.Layer, layer);
            nodes[i] = (layer, node.Parent is null ? null : resolved[node.Parent], node.Clip);
        }
        var previous = _tree;
        try { ApplyTree(nodes); _native.Commit(); _tree = nodes; }
        catch (Exception original)
        {
            try { ApplyTree(previous); _native.Commit(); }
            catch (Exception rollback)
            {
                try { Dispose(); } catch { /* Preserve publication and rollback diagnostics. */ }
                throw new AggregateException("Native tree publication and rollback failed; target retired.", original, rollback);
            }
            throw;
        }
    }
    private void ApplyTree((Layer Layer, Layer? Parent, Rect? Clip)[] nodes)
    {
        foreach (var layer in _layers) layer.Detach();
        foreach (var node in nodes) node.Layer.Attach(node.Parent, node.Clip);
    }
    public long AllocatedPixelBytes => _bytes;
    // Optional host policy: retire the cached device once its host is hidden and no layer is left. A visible host keeps
    // it: a new device needs several display frames before its first pixels appear, and animations repeat.
    // Defer until publication/unload has unwound, and recheck in case a new layer started or the host came back.
    private void QueueIdle()
    {
        if (_disposed || _idle is null || _idleQueued || _layers.Count != 0 || _host.Surface.IsAvailable && _host.IsVisible) return;
        _idleQueued = true;
        try { _post(() =>
        {
            _idleQueued = false;
            if (!_disposed && _layers.Count == 0 && !(_host.Surface.IsAvailable && _host.IsVisible))
                try { _idle(this); } catch (Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
        }); }
        catch { _idleQueued = false; throw; }
    }
    public void Dispose()
    {
        Thread(); if (_disposed) return; _disposed = true; _host.StateChanged -= Changed; _presentationObserver?.Dispose(); _native.Committed -= PresentationChanged;
        Exception? failure = null;
        foreach (var layer in _layers.ToArray()) try { layer.Dispose(); } catch (Exception e) { failure ??= e; }
        _native.Dispose(); if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    internal sealed class Layer : IIndependentCompositionTransactionLayer, IIndependentCompositionVisibilityLayer, IIndependentCompositionGroupLayer, IIndependentCompositionRasterizationLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        public bool SupportsPresentedTransforms => true;
        public bool SupportsPresentedProjections => true;
        public long ContentVersion { get; private set; }
        public bool ConfirmsVisibility => true;
        public void InOneCommit(Action action)
        {
            Check();
            // As without a batch: what was written before a failure is published, not left for an unrelated commit.
            try { _owner._native.Batch(action); }
            catch { try { _owner._native.Commit(); } catch { /* Preserve the original failure. */ } throw; }
        }
        public bool IsShown { get { Check(); return _owner._native.IsShown(); } }
        public void MarkSharedFrame() { Check(); _owner._native.MarkSharedFrame(); }
        public long LastWrite { get { Check(); return _owner._native.LastWrite; } }
        public bool IsOnScreen(long write) { Check(); return _owner._native.IsShown(write); }
        private IndependentCompositionPresentation? _presentation;
        internal bool IsMoving => _group is { IsCanceled: false, IsPaused: false, IsCompleted: false } || _animations.Values.Any(a => !a.IsCanceled && !a.IsPaused && !a.IsCompleted);
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        {
            Check(); presentation = default;
            // Nested layers report surface coordinates through their parents. A projection inside a tree has no affine answer.
            for (var node = this; node is not null; node = node._parent)
                if (node._projection != 0 && _parent is not null) return false;
            var stamp = _owner.PresentationTimestamp();
            // Never promote a new content version before the native engine has processed its batch.
            if (stamp > 0 && stamp >= _owner._native.CommitTimestamp)
            {
                if (_projection == 0)
                {
                    var transform = AffineAt(stamp);
                    for (var node = _parent; node is not null; node = node._parent) transform = node.AffineAt(stamp).Concat(transform);
                    _presentation = new(stamp, Generation, transform, ContentVersion, IndependentCompositionSampleSource.NativeFrameStatistics);
                }
                // A projected layer presents T(Bounds + Offset) · projection · rotation · scale (the same samples, same stamp).
                else _presentation = new(stamp, Generation, DrawingProjectiveTransform.FromAffine(TranslationAt(stamp))
                        .Concat(IndependentCompositionProjection.Compute(ValueAt(CompositionVisual.RotationAngleXProperty, stamp), ValueAt(CompositionVisual.RotationAngleYProperty, stamp),
                            ValueAt(CompositionVisual.PerspectiveDepthProperty, stamp), new Point(ValueAt(CompositionVisual.CenterPointXProperty, stamp), ValueAt(CompositionVisual.CenterPointYProperty, stamp))))
                        .Concat(RotationAndScaleAt(stamp)),
                        ContentVersion, IndependentCompositionSampleSource.NativeFrameStatistics);
            }
            if (_presentation is not { } shown) return false;
            presentation = shown; return true;
        }
        private double ValueAt(CompositionProperty<double> property, long stamp)
        {
            if (_group is { IsCanceled: false } group && group.Contains(property)) return group.Sample(property, group.PositionAt(stamp));
            return _animations.TryGetValue(property, out var animation) ? animation.ValueAt(stamp) : Baseline(property);
        }
        private DrawingTransform TranslationAt(long stamp)
            => DrawingTransform.Translation(Bounds.X + ValueAt(CompositionVisual.OffsetXProperty, stamp), Bounds.Y + ValueAt(CompositionVisual.OffsetYProperty, stamp));
        private DrawingTransform RotationAndScaleAt(long stamp)
            => DrawingTransform.Rotation(ValueAt(CompositionVisual.RotationAngleProperty, stamp)).Concat(DrawingTransform.Scaling(ValueAt(CompositionVisual.ScaleXProperty, stamp), ValueAt(CompositionVisual.ScaleYProperty, stamp)));
        private DrawingTransform AffineAt(long stamp) => TranslationAt(stamp).Concat(RotationAndScaleAt(stamp));
        private readonly WindowsIndependentCompositionFeature _owner;
        internal WindowsIndependentCompositionFeature Owner => _owner;
        private Layer? _parent;
        private bool _attached;
        internal void Detach()
        {
            if (!_attached) return;
            if (_parent is null) _owner._native.RemoveRoot(_position);
            else DirectCompositionInterop.SetObject(_parent._scaled, 17, _position);
            _attached = false; _parent = null;
        }
        internal void Attach(Layer? parent, Rect? clip)
        {
            DirectCompositionInterop.SetClip(_scaled, clip);
            if (parent is null) _owner._native.AddRoot(_position);
            else DirectCompositionInterop.Add(parent._scaled, _position);
            _parent = parent; _attached = true;
        }
        private nint _position, _translation, _projected, _rotated, _scaled, _image, _scale, _rotation, _opacity, _surface;
        // 3D projection (created on first use): one Transform3DGroup effect on _projected — rotate X, rotate Y, then the
        // perspective about CenterPoint. D3D row vectors: w = 1 + z · M34 with M34 = −1 / depth (viewer on +z).
        private nint _rotateX, _rotateY, _perspective, _projection;
        private double _centerX, _centerY, _depth;
        internal const double ProjectionAngleSign = 1;
        private void EnsureProjection()
        {
            if (_projection != 0) return;
            var d = _owner._native;
            _rotateX = d.Create(20); _rotateY = d.Create(20); _perspective = d.Create(21);
            // IDCompositionRotateTransform3D (reversed overloads): SetAngle 3/4, SetAxisX 5/6, SetAxisY 7/8, SetAxisZ 9/10,
            // SetCenterX 11/12, SetCenterY 13/14, SetCenterZ 15/16.
            DirectCompositionInterop.SetScalar(_rotateX, 6, 1); DirectCompositionInterop.SetScalar(_rotateX, 8, 0); DirectCompositionInterop.SetScalar(_rotateX, 10, 0);
            DirectCompositionInterop.SetScalar(_rotateY, 6, 0); DirectCompositionInterop.SetScalar(_rotateY, 8, 1); DirectCompositionInterop.SetScalar(_rotateY, 10, 0);
            ApplyProjectionFrame();
            _projection = d.CreateTransform3DGroup(stackalloc nint[] { _rotateX, _rotateY, _perspective });
            DirectCompositionInterop.SetObject(_projected, 10, _projection);
            DirectCompositionInterop.SetInt(_projected, 11, 1); // Linear (bilinear) bitmap interpolation, as the shared projection.
        }
        private void ApplyProjectionFrame()
        {
            foreach (var rotate in new[] { _rotateX, _rotateY })
            { DirectCompositionInterop.SetScalar(rotate, 12, (float)_centerX); DirectCompositionInterop.SetScalar(rotate, 14, (float)_centerY); }
            var perspective = System.Numerics.Matrix4x4.Identity;
            if (_depth > 0) perspective.M34 = (float)(-1 / _depth);
            DirectCompositionInterop.SetMatrix3D(_perspective, System.Numerics.Matrix4x4.CreateTranslation((float)-_centerX, (float)-_centerY, 0) *
                perspective * System.Numerics.Matrix4x4.CreateTranslation((float)_centerX, (float)_centerY, 0));
        }
        /// <summary>Fixed projection parameters (depth and center) are written, never animated natively.</summary>
        internal static bool IsFixedProjectionProperty(CompositionProperty<double> p)
            => p == CompositionVisual.PerspectiveDepthProperty || p == CompositionVisual.CenterPointXProperty || p == CompositionVisual.CenterPointYProperty;
        private readonly Dictionary<CompositionProperty<double>, double> _values = new();
        private readonly Dictionary<CompositionProperty<double>, Animation> _animations = new();
        private Group? _group;
        private readonly double _sx, _sy;
        private long _bytes;
        private bool _updating;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true, scale);
        public bool IsDisposed { get; private set; }
        public long Generation { get; }
        public Rect Bounds { get; private set; }
        public Exception? LastCallbackError { get; private set; }
        internal Layer(WindowsIndependentCompositionFeature owner)
        {
            _owner = owner; var info = owner._host.Surface.Info; Generation = info.Generation; _sx = info.ScaleX; _sy = info.ScaleY;
            var d = owner._native;
            try
            {
                _position = d.Create(7); _translation = d.Create(7); _projected = d.Create(7); _rotated = d.Create(7); _scaled = d.Create(7); _image = d.Create(7);
                _scale = d.Create(13); _rotation = d.Create(14); _opacity = d.Create(23);
                // MSVC groups overloaded methods in reversed declaration order in the COM ABI:
                // animation/object first, scalar/matrix second (not dcomp.h textual order).
                DirectCompositionInterop.SetScalar(_scale, 4, 1); DirectCompositionInterop.SetScalar(_scale, 6, 1);
                DirectCompositionInterop.SetScalar(_opacity, 4, 1);
                DirectCompositionInterop.SetObject(_scaled, 7, _scale); DirectCompositionInterop.SetObject(_rotated, 7, _rotation);
                DirectCompositionInterop.SetObject(_translation, 10, _opacity);
                DirectCompositionInterop.Add(_scaled, _image); DirectCompositionInterop.Add(_rotated, _scaled);
                DirectCompositionInterop.Add(_projected, _rotated); DirectCompositionInterop.Add(_translation, _projected);
                DirectCompositionInterop.Add(_position, _translation); d.AddRoot(_position); _attached = true;
            }
            catch { Dispose(); throw; }
        }
        internal bool Matches(RenderSurfaceInfo info) => Generation == info.Generation && _sx == info.ScaleX && _sy == info.ScaleY;
        private void Check() { _owner.Check(); if (IsDisposed) throw new ObjectDisposedException(nameof(Layer)); if (!Matches(_owner._host.Surface.Info)) throw new InvalidOperationException("Stale native layer."); }
        private double Baseline(CompositionProperty<double> p) => _values.TryGetValue(p, out var v) ? v : p == CompositionVisual.OpacityProperty || p == CompositionVisual.ScaleXProperty || p == CompositionVisual.ScaleYProperty ? 1 : 0;
        private (nint Object, int Method, double Factor) Target(CompositionProperty<double> p) => p.Name switch
        {
            "Opacity" => (_opacity, 4, 1),
            "OffsetX" => (_translation, 4, 1),
            "OffsetY" => (_translation, 6, 1),
            "ScaleX" => (_scale, 4, 1),
            "ScaleY" => (_scale, 6, 1),
            "RotationAngle" => (_rotation, 4, 180 / Math.PI),
            "RotationAngleX" => ProjectionTarget(x: true),
            "RotationAngleY" => ProjectionTarget(x: false),
            _ => throw new NotSupportedException("Unsupported independent property.")
        };
        private (nint Object, int Method, double Factor) ProjectionTarget(bool x)
        { EnsureProjection(); return (x ? _rotateX : _rotateY, 4, ProjectionAngleSign); }
        private void Write(CompositionProperty<double> p, double value)
        {
            if (IsFixedProjectionProperty(p))
            {
                if (p == CompositionVisual.PerspectiveDepthProperty) _depth = value;
                else if (p == CompositionVisual.CenterPointXProperty) _centerX = value; else _centerY = value;
                // A 2D layer that never projects keeps no 3D effect: fixed values only matter once projected.
                if (_projection != 0 || value != 0) { EnsureProjection(); ApplyProjectionFrame(); }
                return;
            }
            var t = Target(p); DirectCompositionInterop.SetScalar(t.Object, t.Method, (float)(value * t.Factor));
        }
        public void Update(Rect bounds, Action<IDrawingContext> painter)
            => UpdateCore(bounds, painter, false);
        public void UpdateContent(Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true);
        internal PreparedCompositionContent PrepareContent(IndependentCompositionContentUpdate update)
        {
            Check(); if (_updating) throw new InvalidOperationException("Nested content transaction.");
            var density = update.RasterScale ?? RasterScale; var oldDensity = RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(Bounds, _owner._host.Surface.Info, density);
            var oldInfo = IndependentCompositionRasterization.CaptureInfo(Bounds, _owner._host.Surface.Info, oldDensity);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4); var previous = _surface;
            if (_owner._bytes + 2 * bytes > 64L * 1024 * 1024) throw new InvalidOperationException("Independent pixel budget exceeded.");
            nint next = 0; _owner._bytes += 2 * bytes; _updating = true;
            void Assign(nint surface, RenderSurfaceInfo capture)
            {
                DirectCompositionInterop.SetObject(_image, 15, surface);
                DirectCompositionInterop.SetMatrix(_image, (float)(Bounds.Width / capture.PixelWidth), (float)(Bounds.Height / capture.PixelHeight));
            }
            return new(() => { var pixels = _owner._paint(info, update.Painter); Check(); next = _owner._native.Upload(info.PixelWidth, info.PixelHeight, pixels); },
                () => { Check(); if (_surface != previous) throw new InvalidOperationException("Content changed while staging."); },
                () => Assign(next, info), () => Assign(previous, oldInfo),
                () => { _surface = next; next = 0; ContentVersion++; RasterScale = density; _owner._bytes += bytes - _bytes; _bytes = bytes; DirectCompositionInterop.Release(ref previous); },
                () => { DirectCompositionInterop.Release(ref next); _owner._bytes -= 2 * bytes; _updating = false; });
        }
        private void UpdateCore(Rect bounds, Action<IDrawingContext> painter, bool contentOnly, Point? rasterScale = null)
        {
            Check(); if (painter is null) throw new ArgumentNullException(nameof(painter)); if (_updating) throw new InvalidOperationException("Nested layer updates are not supported.");
            if (!contentOnly && _group is not null) throw new InvalidOperationException("Cancel the group before changing its bounds; use UpdateContent to preserve playback.");
            var density = rasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(bounds, _owner._host.Surface.Info, density);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            // Old GPU pixels + new GPU pixels + one CPU staging array, bounded before painting.
            if (_owner._bytes + 2 * bytes > 64L * 1024 * 1024) throw new InvalidOperationException("Independent pixel budget exceeded.");
            _owner._bytes += 2 * bytes; var reserved = true; _updating = true; nint next = 0;
            try
            {
                var pixels = _owner._paint(info, painter); Check(); next = _owner._native.Upload(info.PixelWidth, info.PixelHeight, pixels);
                DirectCompositionInterop.SetObject(_image, 15, next);
                DirectCompositionInterop.SetMatrix(_image, (float)(bounds.Width / info.PixelWidth), (float)(bounds.Height / info.PixelHeight));
                DirectCompositionInterop.SetScalar(_position, 4, (float)bounds.X); DirectCompositionInterop.SetScalar(_position, 6, (float)bounds.Y);
                _owner._native.Commit(); DirectCompositionInterop.Release(ref _surface); _surface = next; next = 0;
                _owner._bytes -= bytes + _bytes; _bytes = bytes; reserved = false; Bounds = bounds; ContentVersion++; RasterScale = density;
            }
            catch
            {
                try
                {
                    if (!IsDisposed)
                    {
                        DirectCompositionInterop.SetObject(_image, 15, _surface);
                        if (_surface != 0)
                        {
                            var oldInfo = IndependentCompositionRasterization.CaptureInfo(Bounds, _owner._host.Surface.Info, RasterScale);
                            DirectCompositionInterop.SetMatrix(_image, (float)(Bounds.Width / oldInfo.PixelWidth), (float)(Bounds.Height / oldInfo.PixelHeight));
                            DirectCompositionInterop.SetScalar(_position, 4, (float)Bounds.X); DirectCompositionInterop.SetScalar(_position, 6, (float)Bounds.Y);
                        }
                        _owner._native.Commit();
                    }
                }
                catch { /* Preserve the original failure. */ }
                throw;
            }
            finally { DirectCompositionInterop.Release(ref next); if (reserved) _owner._bytes -= 2 * bytes; _updating = false; }
        }
        internal double ReadInitial(CompositionProperty<double> property)
        {
            Check(); if (!IsFixedProjectionProperty(property)) _ = Target(property);
            if (_updating || _group is not null || _animations.ContainsKey(property)) throw new InvalidOperationException("Initial values require idle slots.");
            return Baseline(property);
        }
        internal void WriteInitial(CompositionProperty<double> property, double value) { Write(property, value); _values[property] = value; }
        public void SetValue(CompositionProperty<double> property, double value)
        { Check(); IndependentDoubleAnimation.ValidateValue(property, value); _group?.Cancel(true, false); if (_animations.TryGetValue(property, out var old)) old.Cancel(false); Write(property, value); _owner._native.Commit(); _values[property] = value; }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request)
        {
            Check(); if (request is null) throw new ArgumentNullException(nameof(request));
            _group?.Cancel(true, false);
            var baseline = Baseline(request.Property); if (_animations.TryGetValue(request.Property, out var old)) old.Cancel(true);
            var animation = new Animation(this, request, baseline); _animations.Add(request.Property, animation);
            try { animation.Install(); return animation; } catch { animation.Dispose(); throw; }
        }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup request)
        {
            Check(); if (request is null) throw new ArgumentNullException(nameof(request));
            if (_updating || _group is not null || _animations.Count != 0)
                throw new InvalidOperationException("A group requires an idle layer; existing publishers must be canceled explicitly.");
            var group = new Group(this, request);
            group.Install(request.StartsPaused);
            foreach (var baseline in request.Baselines) _values[baseline.Property] = baseline.Value;
            _group = group; return group;
        }
        public void Dispose()
        {
            _owner.Thread(); if (IsDisposed) return; IsDisposed = true; _owner._layers.Remove(this); _owner._bytes -= _bytes; _bytes = 0;
            Exception? failure = null;
            foreach (var child in _owner._layers.Where(layer => ReferenceEquals(layer._parent, this)).ToArray())
                try { child.Dispose(); } catch (Exception e) { failure ??= e; }
            _owner._tree = _owner._tree.Where(node => !node.Layer.IsDisposed).ToArray();
            try { _group?.Cancel(false, false); } catch (Exception e) { failure ??= e; }
            foreach (var a in _animations.Values.ToArray()) try { a.Cancel(false); } catch (Exception e) { failure ??= e; }
            try { if (_position != 0) { Detach(); _owner._native.Commit(); } } catch (Exception e) { failure ??= e; }
            DirectCompositionInterop.Release(ref _surface); DirectCompositionInterop.Release(ref _image); DirectCompositionInterop.Release(ref _scaled);
            DirectCompositionInterop.Release(ref _rotated); DirectCompositionInterop.Release(ref _projected); DirectCompositionInterop.Release(ref _translation); DirectCompositionInterop.Release(ref _position);
            DirectCompositionInterop.Release(ref _projection); DirectCompositionInterop.Release(ref _perspective);
            DirectCompositionInterop.Release(ref _rotateX); DirectCompositionInterop.Release(ref _rotateY);
            DirectCompositionInterop.Release(ref _scale); DirectCompositionInterop.Release(ref _rotation); DirectCompositionInterop.Release(ref _opacity);
            try { _owner.QueueIdle(); } catch (Exception error) { failure ??= error; }
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
        internal sealed class Group : IIndependentCompositionAnimation
        {
            private readonly Layer _layer;
            private readonly Animation[] _members;
            private readonly IndependentCompositionBaseline[] _previous;
            private bool _installed;
            private Timer? _completion;
            private long _started;
            private double _elapsed;
            private int _version;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            internal bool Contains(CompositionProperty<double> property) => _members.Any(member => member._request.Property == property);
            internal double PositionAt(long stamp) => IsPaused || IsCompleted ? _elapsed : _elapsed + Math.Max(0, (double)(stamp - _started) / Stopwatch.Frequency);
            internal long BeginTimestamp => _started;
            internal double Position => IsPaused || IsCompleted ? _elapsed : _elapsed + (double)(Stopwatch.GetTimestamp() - _started) / Stopwatch.Frequency;
            internal double Sample(CompositionProperty<double> property, double position)
                => _members.First(member => member._request.Property == property).PresentationValue(position);
            private double Total => _members.Max(member => member.Total);
            internal Group(Layer layer, IndependentCompositionAnimationGroup request)
            {
                _layer = layer;
                _members = request.Animations.Select(curve => new Animation(layer, curve,
                    request.Baselines.First(value => value.Property == curve.Property).Value)).ToArray();
                _previous = request.Animations.Select(curve => new IndependentCompositionBaseline(curve.Property, layer.Baseline(curve.Property))).ToArray();
            }
            internal void Install(bool paused)
            {
                // Prepare ALL detached curves before changing any visual property. No painter,
                // callback or intermediate Commit can expose an individual axis.
                try
                {
                    if (!paused) foreach (var member in _members) if (_elapsed < member.Total) member.Prepare(_elapsed);
                    _started = Stopwatch.GetTimestamp();
                    foreach (var member in _members)
                    {
                        if (!paused && _elapsed < member.Total) member.Attach(_started);
                        else _layer.Write(member._request.Property, member.PresentationValue(_elapsed));
                    }
                    _layer._owner._native.Commit();
                    _installed = true;
                    IsPaused = paused;
                    if (!paused && !IsCompleted) ArmCompletion(++_version, Total - _elapsed);
                }
                catch
                {
                    // DComp retains uncommitted property changes. Overwrite every member before
                    // any later Commit; if rollback fails, retire the entire native feature.
                    AbandonFailedPublication(); throw;
                }
            }
            private void AbandonFailedPublication()
            {
                try
                {
                    if (_installed) Cancel(true, true);
                    else
                    {
                        // Initial failure must preserve the PREVIOUS model (including initial
                        // hidden opacity), not expose the new request's cancellation baselines.
                        foreach (var value in _previous) _layer.Write(value.Property, value.Value);
                        _layer._owner._native.Commit(); Cancel(false, false);
                    }
                }
                catch { try { _layer._owner.Dispose(); } catch { /* Preserve the original publication error. */ } }
                finally { foreach (var member in _members) member.ReleaseCurve(); }
            }
            private void ArmCompletion(int version, double seconds)
            {
                _completion = new Timer(_ =>
                {
                    try { _layer._owner._post(() => Finish(version)); }
                    catch (Exception error) { _layer.LastCallbackError = error; }
                }, null, TimeSpan.FromMilliseconds(Math.Max(1, Math.Min(seconds * 1000, int.MaxValue - 1d))), Timeout.InfiniteTimeSpan);
            }
            private void Finish(int version)
            {
                if (version != _version || IsCanceled || IsCompleted || IsPaused || _layer.IsDisposed) return;
                _layer._owner.Thread();
                var remaining = Total - Position;
                _completion?.Dispose(); _completion = null;
                if (remaining > .001) { ArmCompletion(version, remaining); return; }
                _elapsed = Total;
                try
                {
                    // SetObject retains another COM reference. Replace all completed curves
                    // with their terminal scalars in ONE commit, preserving fill/baselines.
                    foreach (var member in _members) _layer.Write(member._request.Property, member.PresentationValue(Total));
                    _layer._owner._native.Commit();
                }
                catch (Exception error) { _layer.LastCallbackError = error; AbandonFailedPublication(); return; }
                finally { foreach (var member in _members) member.ReleaseCurve(); }
                IsCompleted = true;
                try { Completed?.Invoke(this, EventArgs.Empty); }
                catch (Exception error) { _layer.LastCallbackError = error; }
                finally { Completed = null; }
            }
            public void Pause()
            {
                _layer.Check(); if (IsCanceled || IsPaused) return;
                var elapsed = Math.Min(Total, PositionAt(_layer._owner.PresentationTimestamp()));
                try
                {
                    foreach (var member in _members) _layer.Write(member._request.Property, member.PresentationValue(elapsed));
                    _layer._owner._native.Commit();
                }
                catch { AbandonFailedPublication(); throw; }
                _elapsed = elapsed; IsPaused = true; _version++;
                _completion?.Dispose(); _completion = null;
                foreach (var member in _members) member.ReleaseCurve();
            }
            public void Resume()
            {
                _layer.Check(); if (IsCanceled || !IsPaused) return;
                Install(false);
            }
            internal void Cancel(bool restore, bool commit)
            {
                _layer._owner.Thread(); if (IsCanceled) return;
                IsCanceled = true; IsPaused = false; _version++; Completed = null;
                _completion?.Dispose(); _completion = null;
                if (ReferenceEquals(_layer._group, this)) _layer._group = null;
                try
                {
                    if (restore && !_layer.IsDisposed)
                    {
                        foreach (var member in _members) _layer.Write(member._request.Property, member._baseline);
                        if (commit) _layer._owner._native.Commit();
                    }
                }
                catch { try { _layer._owner.Dispose(); } catch { } throw; }
                finally { foreach (var member in _members) member.ReleaseCurve(); }
            }
            public void Dispose() => Cancel(true, true);
        }
        private sealed class Animation : IIndependentCompositionAnimation
        {
            private readonly Layer _layer;
            internal readonly IndependentDoubleAnimation _request;
            internal readonly double _baseline;
            private nint _native;
            private Timer? _completion;
            private long _started;
            private double _elapsed;
            private int _version;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            internal Animation(Layer layer, IndependentDoubleAnimation request, double baseline) { _layer = layer; _request = request; _baseline = baseline; }
            internal double Total => WindowsCompositionCurve.Total(_request);
            private double Elapsed => IsPaused ? _elapsed : _elapsed + (double)(Stopwatch.GetTimestamp() - _started) / Stopwatch.Frequency;
            private double Value(double time) => WindowsCompositionCurve.Value(_request, time);
            internal double ValueAt(long stamp) => PresentationValue(IsCompleted ? Total : IsPaused ? _elapsed : _elapsed + Math.Max(0, (double)(stamp - _started) / Stopwatch.Frequency));
            internal double PresentationValue(double time) => time >= Total ? _request.HoldFinalValue ? _request.AutoReverse ? _request.From : _request.To : _baseline : Value(time);
            internal void ReleaseCurve() => DirectCompositionInterop.Release(ref _native);
            internal void Attach(long timestamp)
            {
                // Depth / center are constant group members: write the value instead of attaching a curve.
                if (IsFixedProjectionProperty(_request.Property)) { _layer.Write(_request.Property, PresentationValue(_elapsed)); return; }
                var target = _layer.Target(_request.Property);
                DirectCompositionInterop.BeginTime(_native, timestamp);
                DirectCompositionInterop.SetObject(target.Object, target.Method - 1, _native);
            }
            internal void Install()
            {
                var version = ++_version; _completion?.Dispose(); Prepare(_elapsed);
                _started = Stopwatch.GetTimestamp(); Attach(_started); _layer._owner._native.Commit();
                // One completion wake-up; never drives frames or retains native pointers on a worker.
                ArmCompletion(version, Math.Max(0, Total - _elapsed));
            }
            internal void Prepare(double elapsed)
            {
                if (IsFixedProjectionProperty(_request.Property)) { _elapsed = elapsed; ReleaseCurve(); return; }
                var owner = _layer._owner; var target = _layer.Target(_request.Property);
                _elapsed = elapsed; ReleaseCurve(); _native = owner._native.Create(25);
                var remaining = Math.Max(0, Total - _elapsed); var delay = Math.Max(0, _request.Delay.TotalSeconds - _elapsed);
                if (delay > 0) DirectCompositionInterop.Cubic(_native, 0, (float)(_request.From * target.Factor), 0);
                var period = _request.Duration.TotalSeconds * (_request.AutoReverse ? 2 : 1);
                var phase = Math.Max(0, _elapsed - _request.Delay.TotalSeconds) % period;
                var lead = Math.Min(remaining - delay, period - phase);
                Segments(delay, lead, phase, target.Factor);
                var repeatStart = delay + lead;
                if (remaining > repeatStart + 1e-9)
                {
                    Segments(repeatStart, Math.Min(period, remaining - repeatStart), 0, target.Factor);
                    if (remaining > repeatStart + period + 1e-9) DirectCompositionInterop.Repeat(_native, repeatStart + period, period);
                }
                // Baseline restoration/fill is part of the native curve, not delayed by UI callbacks.
                DirectCompositionInterop.End(_native, remaining, (float)((_request.HoldFinalValue ? _request.AutoReverse ? _request.From : _request.To : _baseline) * target.Factor));
            }
            private void Segments(double offset, double duration, double phase, double factor)
                => WindowsCompositionCurve.EmitSegments(_request, offset, duration, phase, factor,
                    (time, value, slope) => DirectCompositionInterop.Cubic(_native, time, value, slope));
            private void ArmCompletion(int version, double seconds)
            {
                var wait = Math.Min(seconds * 1000, int.MaxValue - 1d);
                _completion = new Timer(_ =>
                {
                    try { _layer._owner._post(() => Finish(version)); } catch (Exception e) { _layer.LastCallbackError = e; }
                }, null, TimeSpan.FromMilliseconds(Math.Max(1, wait)), Timeout.InfiniteTimeSpan);
            }
            private void Finish(int version)
            {
                if (version != _version || IsCanceled || IsCompleted || IsPaused || _layer.IsDisposed) return;
                var remaining = Total - Elapsed; if (remaining > .001) { _completion?.Dispose(); ArmCompletion(version, remaining); return; }
                _completion?.Dispose(); _completion = null;
                try { _layer.Write(_request.Property, PresentationValue(Total)); _layer._owner._native.Commit(); }
                catch (Exception error)
                {
                    _layer.LastCallbackError = error;
                    try { _layer.Dispose(); } catch { }
                    return;
                }
                finally { ReleaseCurve(); }
                IsCompleted = true;
                try { Completed?.Invoke(this, EventArgs.Empty); } catch (Exception e) { _layer.LastCallbackError = e; } finally { Completed = null; }
            }
            public void Pause()
            {
                _layer.Check(); if (IsCanceled || IsCompleted || IsPaused) return;
                if (Elapsed >= Total) { Finish(_version); return; }
                _elapsed = Elapsed; IsPaused = true; _version++; _completion?.Dispose(); _completion = null;
                _layer.Write(_request.Property, Value(_elapsed)); _layer._owner._native.Commit(); DirectCompositionInterop.Release(ref _native);
            }
            public void Resume() { _layer.Check(); if (IsCanceled || IsCompleted || !IsPaused) return; IsPaused = false; Install(); }
            internal void Cancel(bool restore)
            {
                _layer._owner.Thread(); if (IsCanceled) return; IsCanceled = true; IsPaused = false; _version++; _completion?.Dispose(); _completion = null;
                _layer._animations.Remove(_request.Property); Completed = null;
                try { if (restore && !_layer.IsDisposed) { _layer.Write(_request.Property, _baseline); _layer._owner._native.Commit(); } }
                finally { DirectCompositionInterop.Release(ref _native); }
            }
            public void Dispose() => Cancel(true);
        }
    }
}
