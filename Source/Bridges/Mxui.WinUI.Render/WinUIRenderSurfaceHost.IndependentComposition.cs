using System.Numerics;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Win2D;
using MicroSugar.Mxui.Rendering.Composition;
using NativeAnimation = Microsoft.UI.Composition.ScalarKeyFrameAnimation;
using CompositionDrawingSurface = Microsoft.UI.Composition.CompositionDrawingSurface;

namespace MicroSugar.Mxui.WinUI.Rendering;

public sealed partial class WinUIRenderSurfaceHost : IRenderSurfaceIndependentCompositionActivationFeature, IRenderSurfaceIndependentCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature, IIndependentCompositionContentCapabilitiesProvider, IIndependentCompositionPresentedInputCapabilities, IIndependentCompositionPresentedProjectionCapabilities, IRenderSurfacePresentationObserverFeature
{
    public bool SupportsContentUpdates => true;
    public bool SupportsPresentedTransforms => true;
    public bool SupportsPresentedProjections => true;
    private CompositionPresentationObserver? _independentObservation;
    public IDisposable ObservePresentation(Action changed)
    {
        CheckThread();
        return (_independentObservation ??= new(this, action => _panel.DispatcherQueue.TryEnqueue(() => action()),
            () => _independentLayers.Any(layer => layer.IsMoving))).Observe(changed);
    }
    public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
    {
        CheckThread();
        IndependentCompositionContentTransaction.Run(updates,
            layer => NativeLayers.Resolve(layer) is IndependentLayer owned && ReferenceEquals(owned.Owner, this) ? owned : throw new ArgumentException("Foreign content layer."),
            (layer, update) => layer.PrepareContent(update), action => action(), ClearIndependentLayers);
    }
    private void IndependentPresentationFailed()
    {
        _independentObservation?.Invalidate();
        // The registry observes host state and withdraws the whole affected reservation,
        // including decorative publications with no focused editor/geometry queries.
        foreach (EventHandler callback in StateChanged?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { callback(this, EventArgs.Empty); } catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }
    private readonly HashSet<IndependentLayer> _independentLayers = new();
    private (IndependentLayer Layer, IndependentLayer? Parent, Rect? Clip)[] _independentTree = [];
    private long _independentBytes;
    private const long IndependentBudget = 64L * 1024 * 1024;
    string IRenderSurfaceIndependentCompositionFeature.Backend => "WinUI native composition / decorative layers";
    // 2D scalars plus 3D projection (TransformMatrix expression over a projection property set).
    private static readonly IndependentCompositionCapabilities Capabilities = new(IndependentCompositionExecution.PlatformClock,
        IndependentCompositionProperties.All | IndependentCompositionProperties.Projection, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames);
    public IndependentCompositionCapabilities IndependentCapabilities => Capabilities;
    public IndependentCompositionGroupGuarantees GroupGuarantees => WinUICompositionGroupPlan.Guarantees | IndependentCompositionGroupGuarantees.ExactProjectionPixels;
    public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(this);
    public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        => NativeLayers.Publish(hidden => CreateTrackedLayer(bounds, painter, hidden));
    private IIndependentCompositionLayer CreateTrackedLayer(Rect bounds, Action<IDrawingContext> painter, bool hidden)
    {
        CheckThread();
        if (_disposed || _disposing) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
        if (!_enableDrawing || !IsAvailable || !IsVisible) throw new InvalidOperationException("A visible drawing surface is required.");
        if (_independentLayers.Count >= 16) throw new InvalidOperationException("Independent layer budget exceeded.");
        var layer = new IndependentLayer(this); _independentLayers.Add(layer);
        _independentTree = _independentTree.Concat(new[] { (layer, (IndependentLayer?)null, (Rect?)null) }).ToArray();
        try { if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0); layer.Update(bounds, painter); return layer; }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, layer.Dispose); throw; }
    }
    public void SetTree(IndependentCompositionTree tree)
    {
        CheckThread(); ArgumentNullException.ThrowIfNull(tree);
        if (_disposed || _disposing || !_enableDrawing || !IsAvailable || !IsVisible) throw new InvalidOperationException("A live drawing surface is required.");
        if (tree.Nodes.Count != _independentLayers.Count) throw new ArgumentException("A tree must describe every live layer of this host.", nameof(tree));
        var nodes = new (IndependentLayer Layer, IndependentLayer? Parent, Rect? Clip)[tree.Nodes.Count];
        var resolved = new Dictionary<IIndependentCompositionLayer, IndependentLayer>();
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = tree.Nodes[i];
            if (NativeLayers.Resolve(node.Layer) is not IndependentLayer layer || !ReferenceEquals(layer.Owner, this)) throw new ArgumentException("Foreign native layer.", nameof(tree));
            resolved.Add(node.Layer, layer); nodes[i] = (layer, node.Parent is null ? null : resolved[node.Parent], node.Clip);
        }
        var previous = _independentTree;
        try { ApplyIndependentTree(nodes); _independentTree = nodes; }
        catch (Exception original)
        {
            try { ApplyIndependentTree(previous); }
            catch (Exception rollback)
            {
                try { ClearIndependentLayers(); } catch { }
                throw new AggregateException("Native tree rollback failed; layers retired.", original, rollback);
            }
            throw;
        }
    }
    IIndependentCompositionAnimation IRenderSurfaceIndependentCompositionActivationFeature.StartAnimationGroup(IIndependentCompositionLayer root,
        IndependentCompositionAnimationGroup animation, IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        ArgumentNullException.ThrowIfNull(animation);
        return Activate(root, values, animation.Baselines.Select(value => value.Property), layer => layer.StartAnimationGroup(animation));
    }
    IIndependentSpringAnimation IRenderSurfaceIndependentCompositionActivationFeature.StartSpring(IIndependentCompositionLayer root,
        IndependentSpringAnimation animation, IReadOnlyList<IndependentCompositionInitialValue> values)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var scale = animation.Property == CompositionVisual.OffsetXProperty ? Info.ScaleX : Info.ScaleY;
        var track = MotionTracks.Spring(animation, scale) ?? throw new NotSupportedException("Spring exceeds the key frame budget.");
        return Activate<IIndependentSpringAnimation>(root, values, new[] { animation.Property }, layer => new ClockSpring(layer, animation, scale, track));
    }
    /// <summary>Everything written in this UI dispatch reaches the compositor in one commit: the values and the clock appear together.</summary>
    private T Activate<T>(IIndependentCompositionLayer root, IReadOnlyList<IndependentCompositionInitialValue> values,
        IEnumerable<CompositionProperty<double>> animated, Func<IndependentLayer, T> start) where T : class, IIndependentCompositionAnimation
    {
        CheckThread(); ArgumentNullException.ThrowIfNull(values);
        if (_disposed || _disposing || !_enableDrawing || !IsAvailable || !IsVisible) throw new InvalidOperationException("A live drawing surface is required.");
        if (values.Count > 96 || NativeLayers.Resolve(root) is not IndependentLayer target || !ReferenceEquals(target.Owner, this))
            throw new ArgumentException("Invalid activation root or value budget.");
        var seen = new HashSet<(IndependentLayer, CompositionProperty<double>)>();
        var changes = values.Select(value => value is not null && NativeLayers.Resolve(value.Layer) is IndependentLayer layer && ReferenceEquals(layer.Owner, this) &&
            seen.Add((layer, value.Property)) ? (Layer: layer, value.Property, value.Value, Previous: layer.ReadInitial(value.Property))
            : throw new ArgumentException("Foreign or duplicate activation value.")).ToArray();
        var model = animated.Select(property => (Property: property, Previous: target.ReadInitial(property))).ToArray();
        try
        {
            foreach (var change in changes) change.Layer.WriteInitial(change.Property, change.Value);
            return start(target);
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, model.Select(value => (Action)(() => target.WriteInitial(value.Property, value.Previous)))
                .Concat(changes.Select(change => (Action)(() => change.Layer.WriteInitial(change.Property, change.Previous)))).ToArray());
            throw;
        }
    }
    private void ApplyIndependentTree((IndependentLayer Layer, IndependentLayer? Parent, Rect? Clip)[] nodes)
    {
        // Changes made in this UI dispatch are consumed together by the compositor.
        // Reuse the animated visual objects: no expressions or clocks are restarted.
        foreach (var layer in _independentLayers) layer.DetachTree();
        var index = 1;
        foreach (var node in nodes) node.Layer.AttachTree(node.Parent, node.Clip, ref index);
    }
    private void RefreshIndependentLayers()
    {
        DrawingSessionCleanup.Run(_independentLayers.ToArray().Select<IndependentLayer, Action>(layer => () =>
        {
            if (!IsAvailable || !IsVisible || !layer.Matches(Info)) layer.Dispose(); else layer.RefreshClip();
        }).ToArray());
    }
    private void ClearIndependentLayers()
    { DrawingSessionCleanup.DisposeAll(_independentLayers.ToArray()); }

    /// <summary>Set by an optional renderer that draws this host's scene with its own device and text layouts.</summary>
    internal ICompositionLayerPixels? LayerPixels { get; set; }
    private PaintedLayer PaintLayer(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        if ((LayerPixels ?? _gpuDrawing as ICompositionLayerPixels)?.PaintLayer(info, painter) is { } pixels)
        {
            var bitmap = CanvasBitmap.CreateFromBytes(_drawingDevice!, pixels, info.PixelWidth, info.PixelHeight,
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, 96, CanvasAlphaMode.Premultiplied);
            return new(bitmap, bitmap);
        }
        // Text layouts of the default XAML drawing belong to this host and its device.
        var raster = new Win2DRasterDrawingSession(_drawingDevice!, info, _layoutOwner);
        try { painter(raster.Context); return new(raster.CompleteCanvas(), raster); }
        catch { raster.Dispose(); throw; }
    }
    private readonly struct PaintedLayer(CanvasBitmap pixels, IDisposable owner) : IDisposable
    { public CanvasBitmap Pixels => pixels; public void Dispose() => owner.Dispose(); }

    private sealed class IndependentLayer : IIndependentCompositionGroupLayer, IIndependentCompositionRasterizationLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        public bool SupportsPresentedTransforms => true;
        public bool SupportsPresentedProjections => true;
        public long ContentVersion { get; private set; }
        private long _publicationRevision, _submittedRevision, _submittedVersion, _sampleFrame;
        private bool _receiptPending;
        private IndependentCompositionPresentation? _presentation;
        private NativeGroup? _nativeGroup;
        internal bool IsMoving => _receiptPending || _group is { IsCanceled: false, IsPaused: false, IsCompleted: false } || _animations.Values.Any(native => native.Session is { IsCanceled: false, IsPaused: false, IsCompleted: false });
        private void PublicationChanged()
        {
            _publicationRevision++; RequestReceipt(); _owner._independentObservation?.Invalidate();
        }
        // One receipt for everything written in this dispatch. Asked for at the first write, the later ones would make it
        // stale at once and cost another composition. Writes after the request still ask for a new one.
        private void RequestReceipt()
        {
            if (_receiptPending || IsDisposed) return;
            _receiptPending = _owner._panel.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, ReadReceipt);
        }
        private async void ReadReceipt()
        {
            if (IsDisposed) { _receiptPending = false; return; }
            var revision = _publicationRevision; var version = ContentVersion;
            Exception? failure = null;
            try { await _visual.Compositor.RequestCommitAsync(); }
            catch (Exception error) { failure = error; }
            void Finish()
            {
                _receiptPending = false; if (IsDisposed) return;
                if (failure is not null)
                {
                    LastCallbackError = failure;
                    try { Dispose(); }
                    finally { _owner.IndependentPresentationFailed(); }
                    return;
                }
                if (revision == _publicationRevision) { _submittedRevision = revision; _submittedVersion = version; }
                else RequestReceipt();
                _owner._independentObservation?.Invalidate();
            }
            try
            {
                if (_owner._disposed || _owner._disposing) return;
                if (_owner._panel.DispatcherQueue.HasThreadAccess) Finish();
                else if (!_owner._panel.DispatcherQueue.TryEnqueue(Finish)) _receiptPending = false;
            }
            catch (Exception error) { LastCallbackError = error; _receiptPending = false; }
        }
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        {
            Check(); presentation = default;
            // Nested layers report surface coordinates through their parents. A projection inside a tree has no affine answer.
            for (var node = this; node is not null; node = node._treeParent)
                if (node._projection is not null && _treeParent is not null) return false;
            if (_submittedRevision == _publicationRevision && _submittedVersion != 0)
            {
                var values = SampleValues();
                double Value(CompositionProperty<double> property) => values.TryGetValue(property, out var value) ? value : Baseline(property);
                var transform = Affine(values);
                for (var node = _treeParent; node is not null; node = node._treeParent) transform = node.Affine(node.SampleValues()).Concat(transform);
                // A projected layer presents T(Bounds + Offset) · projection · rotation · scale from the same controller sample.
                _presentation = _projection is null ? new(++_sampleFrame, Generation, transform, _submittedVersion, IndependentCompositionSampleSource.NativeAnimationController)
                    : new(++_sampleFrame, Generation, DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(Bounds.X + Value(CompositionVisual.OffsetXProperty), Bounds.Y + Value(CompositionVisual.OffsetYProperty)))
                        .Concat(IndependentCompositionProjection.Compute(Value(CompositionVisual.RotationAngleXProperty), Value(CompositionVisual.RotationAngleYProperty),
                            Value(CompositionVisual.PerspectiveDepthProperty), new Point(Value(CompositionVisual.CenterPointXProperty), Value(CompositionVisual.CenterPointYProperty))))
                        .Concat(DrawingTransform.Rotation(Value(CompositionVisual.RotationAngleProperty)).Concat(DrawingTransform.Scaling(Value(CompositionVisual.ScaleXProperty), Value(CompositionVisual.ScaleYProperty)))),
                        _submittedVersion, IndependentCompositionSampleSource.NativeAnimationController);
            }
            if (_presentation is not { } shown) return false; presentation = shown; return true;
        }
        private Dictionary<CompositionProperty<double>, double> SampleValues()
        {
            var values = _nativeGroup?.SampleValues() ?? new Dictionary<CompositionProperty<double>, double>();
            foreach (var native in _animations.Values)
                if (native.SampleValues() is { } scalar) foreach (var pair in scalar) values[pair.Key] = pair.Value;
            return values;
        }
        private DrawingTransform Affine(Dictionary<CompositionProperty<double>, double> values)
        {
            double Value(CompositionProperty<double> property) => values.TryGetValue(property, out var value) ? value : Baseline(property);
            return DrawingTransform.Translation(Bounds.X + Value(CompositionVisual.OffsetXProperty), Bounds.Y + Value(CompositionVisual.OffsetYProperty))
                .Concat(DrawingTransform.Rotation(Value(CompositionVisual.RotationAngleProperty))).Concat(DrawingTransform.Scaling(Value(CompositionVisual.ScaleXProperty), Value(CompositionVisual.ScaleYProperty)));
        }
        private readonly WinUIRenderSurfaceHost _owner;
        internal WinUIRenderSurfaceHost Owner => _owner;
        private IndependentLayer? _treeParent;
        private InsetClip? _treeClip;
        private readonly Canvas _element = new() { IsHitTestVisible = false };
        private readonly Microsoft.UI.Xaml.Media.RectangleGeometry _clip = new();
        private readonly SpriteVisual _visual;
        private readonly ContainerVisual _anchor;
        private readonly CompositionGraphicsDevice _graphics;
        private readonly CompositionSurfaceBrush _brush;
        private CompositionDrawingSurface? _pixels;
        private readonly Dictionary<CompositionProperty<double>, double> _values = new();
        // 3D projection (created on first use): the visual's TransformMatrix follows one expression over these scalars.
        // System.Numerics row vectors, as Rotate3DTransform: T(-c) · Rx · Ry · perspective (M34 = -1 / depth) · T(c).
        private CompositionPropertySet? _projection;
        private ExpressionAnimation? _projectionMatrix;
        internal CompositionPropertySet EnsureProjection()
        {
            if (_projection is { } existing) return existing;
            var compositor = _visual.Compositor; var set = compositor.CreatePropertySet();
            foreach (var name in new[] { "AngleX", "AngleY", "Depth", "CX", "CY" }) set.InsertScalar(name, 0);
            var matrix = compositor.CreateExpressionAnimation(
                "Matrix4x4.CreateTranslation(Vector3(-p.CX, -p.CY, 0)) * Matrix4x4.CreateFromAxisAngle(Vector3(1, 0, 0), p.AngleX * 0.0174532925) * " +
                "Matrix4x4.CreateFromAxisAngle(Vector3(0, 1, 0), p.AngleY * 0.0174532925) * " +
                "Matrix4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, (p.Depth > 0 ? -1 / p.Depth : 0), 0, 0, 0, 1) * Matrix4x4.CreateTranslation(Vector3(p.CX, p.CY, 0))");
            matrix.SetReferenceParameter("p", set);
            try { _visual.StartAnimation("TransformMatrix", matrix); }
            catch { matrix.Dispose(); set.Dispose(); throw; }
            _projection = set; _projectionMatrix = matrix; return set;
        }
        private static string ProjectionName(CompositionProperty<double> property) => property.Name switch
        { "RotationAngleX" => "AngleX", "RotationAngleY" => "AngleY", "PerspectiveDepth" => "Depth", "CenterPoint.X" => "CX", _ => "CY" };
        private readonly Dictionary<CompositionProperty<double>, NativeGroup> _animations = new();
        private WinUICompositionGroupSession? _group;
        private readonly double _scaleX, _scaleY;
        private long _bytes;
        private bool _updating;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true, scale);
        public bool IsDisposed { get; private set; }
        public long Generation { get; }
        public Rect Bounds { get; private set; }
        public Exception? LastCallbackError { get; private set; }
        public IndependentLayer(WinUIRenderSurfaceHost owner)
        {
            _owner = owner; Generation = owner.Info.Generation; _scaleX = owner.Info.ScaleX; _scaleY = owner.Info.ScaleY;
            var compositor = ElementCompositionPreview.GetElementVisual(owner._panel).Compositor;
            _visual = compositor.CreateSpriteVisual();
            try
            {
                _anchor = compositor.CreateContainerVisual();
                _graphics = CanvasComposition.CreateCompositionGraphicsDevice(compositor, owner._drawingDevice!);
                _brush = compositor.CreateSurfaceBrush(); _brush.Stretch = CompositionStretch.Fill; _visual.Brush = _brush;
                _anchor.Children.InsertAtTop(_visual);
                ElementCompositionPreview.SetElementChildVisual(_element, _anchor);
                _element.Clip = _clip;
                owner._semanticRoot.Children.Insert(1, _element);
                owner._drawingDevice!.DeviceLost += DeviceLost;
            }
            catch (Exception error)
            {
                DrawingSessionCleanup.Rollback(error,
                    () => ElementCompositionPreview.SetElementChildVisual(_element, null),
                    () => owner._semanticRoot.Children.Remove(_element),
                    () => _brush?.Dispose(), () => _graphics?.Dispose(), _visual.Dispose, () => _anchor?.Dispose());
                throw;
            }
        }
        public bool Matches(RenderSurfaceInfo info) => Generation == info.Generation && _scaleX == info.ScaleX && _scaleY == info.ScaleY;
        public void RefreshClip()
        {
            var rect = new Windows.Foundation.Rect(0, 0, _owner.Info.LogicalSize.Width, _owner.Info.LogicalSize.Height);
            if (!_clip.Rect.Equals(rect)) _clip.Rect = rect;
        }
        internal void DetachTree()
        {
            if (_treeParent is { } parent) parent._visual.Children.Remove(_anchor);
            else ElementCompositionPreview.SetElementChildVisual(_element, null);
            _owner._semanticRoot.Children.Remove(_element); _treeParent = null;
        }
        internal void AttachTree(IndependentLayer? parent, Rect? clip, ref int index)
        {
            if (clip is { } bounds)
            {
                _treeClip ??= _visual.Compositor.CreateInsetClip();
                _treeClip.LeftInset = (float)bounds.Left; _treeClip.TopInset = (float)bounds.Top;
                _treeClip.RightInset = (float)(Bounds.Width - bounds.Right); _treeClip.BottomInset = (float)(Bounds.Height - bounds.Bottom);
                _visual.Clip = _treeClip;
            }
            else _visual.Clip = null;
            if (parent is null)
            {
                ElementCompositionPreview.SetElementChildVisual(_element, _anchor);
                _owner._semanticRoot.Children.Insert(Math.Min(index++, _owner._semanticRoot.Children.Count), _element);
            }
            else parent._visual.Children.InsertAtTop(_anchor);
            _treeParent = parent;
        }
        private void DeviceLost(CanvasDevice sender, object args)
        { _element.DispatcherQueue.TryEnqueue(() => { if (!IsDisposed) try { Dispose(); } catch (Exception error) { LastCallbackError = error; } }); }
        private void Check()
        {
            _owner.CheckThread();
            if (IsDisposed) throw new ObjectDisposedException(nameof(IndependentLayer));
            if (!_owner.IsAvailable || !_owner.IsVisible || !Matches(_owner.Info)) throw new InvalidOperationException("The layer's surface generation or DPI is no longer current.");
        }
        private double Baseline(CompositionProperty<double> property) => _values.TryGetValue(property, out var value) ? value :
            ReferenceEquals(property, CompositionVisual.OpacityProperty) || ReferenceEquals(property, CompositionVisual.ScaleXProperty) || ReferenceEquals(property, CompositionVisual.ScaleYProperty) ? 1 : 0;
        private static string Name(CompositionProperty<double> property) => property.Name switch
        {
            "Opacity" => "Opacity", "OffsetX" => "Offset.X", "OffsetY" => "Offset.Y",
            "ScaleX" => "Scale.X", "ScaleY" => "Scale.Y", "RotationAngle" => "RotationAngle",
            "RotationAngleX" or "RotationAngleY" or "PerspectiveDepth" or "CenterPoint.X" or "CenterPoint.Y" => property.Name,
            _ => throw new NotSupportedException("Unsupported independent presentation property.")
        };
        public void Update(Rect bounds, Action<IDrawingContext> painter)
            => UpdateCore(bounds, painter, false);
        public void UpdateContent(Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true);
        internal PreparedCompositionContent PrepareContent(IndependentCompositionContentUpdate update)
        {
            Check(); if (_updating) throw new InvalidOperationException("Nested content transaction.");
            var density = update.RasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(Bounds, _owner.Info, density);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            if (_owner._independentBytes + 2 * bytes > IndependentBudget) throw new InvalidOperationException("Independent pixel budget exceeded.");
            var previous = _pixels; CompositionDrawingSurface? next = null; var committed = false;
            _owner._independentBytes += 2 * bytes; _updating = true;
            return new(() =>
                {
                    using var painted = _owner.PaintLayer(info, update.Painter); Check(); var target = painted.Pixels;
                    next = _graphics.CreateDrawingSurface(new Windows.Foundation.Size(info.PixelWidth, info.PixelHeight),
                        Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied);
                    using var drawing = CanvasComposition.CreateDrawingSession(next);
                    drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0)); drawing.DrawImage(target);
                },
                () => { Check(); if (!ReferenceEquals(_pixels, previous)) throw new InvalidOperationException("Content changed while staging."); },
                () => _brush.Surface = next, () => _brush.Surface = previous,
                () => { _pixels = next; next = null; _owner._independentBytes += bytes - _bytes; _bytes = bytes; RasterScale = density; ContentVersion++; PublicationChanged(); committed = true; },
                () => DrawingSessionCleanup.Run(() => next?.Dispose(), () => { if (committed) previous?.Dispose(); },
                    () => { _owner._independentBytes -= 2 * bytes; _updating = false; }));
        }
        private void UpdateCore(Rect bounds, Action<IDrawingContext> painter, bool contentOnly, Point? rasterScale = null)
        {
            Check(); if (painter is null) throw new ArgumentNullException(nameof(painter));
            if (_updating) throw new InvalidOperationException("Nested layer updates are not supported.");
            if (!contentOnly && _group is not null) throw new InvalidOperationException("Cancel the group before changing its bounds; use UpdateContent to preserve playback.");
            if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height) ||
                Math.Abs(bounds.X) > 1e8 || Math.Abs(bounds.Y) > 1e8 || bounds.Width <= 0 || bounds.Height <= 0 || bounds.Width > 16384 || bounds.Height > 16384)
                throw new ArgumentOutOfRangeException(nameof(bounds));
            var density = rasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(bounds, _owner.Info, density);
            var width = info.PixelWidth; var height = info.PixelHeight;
            var bytes = checked((long)width * height * 4);
            // Include old and new pixels during atomic replacement, plus the staging target.
            if (bytes > IndependentBudget / 2 || _owner._independentBytes + 2 * bytes > IndependentBudget)
                throw new InvalidOperationException("Independent layer pixel budget exceeded.");
            _updating = true;
            _owner._independentBytes += 2 * bytes;
            var reserved = true;
            CompositionDrawingSurface? next = null;
            try
            {
                using var painted = _owner.PaintLayer(info, painter); Check(); var target = painted.Pixels;
                next = _graphics.CreateDrawingSurface(new Windows.Foundation.Size(width, height),
                    Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied);
                using (var drawing = CanvasComposition.CreateDrawingSession(next))
                { drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0)); drawing.DrawImage(target); }
                var previous = _pixels; _brush.Surface = next; _pixels = next; next = null;
                _owner._independentBytes += bytes - _bytes - 2 * bytes; reserved = false; _bytes = bytes; Bounds = bounds; RasterScale = density;
                _visual.Size = new((float)bounds.Width, (float)bounds.Height);
                // The empty Canvas measures to zero and stretches to the host. Native placement
                // stays out of XAML Measure/Arrange; the sprite's animated offsets remain local.
                _anchor.Offset = new((float)bounds.X, (float)bounds.Y, 0);
                RefreshClip(); ContentVersion++; PublicationChanged();
                previous?.Dispose();
            }
            finally { if (reserved) _owner._independentBytes -= 2 * bytes; next?.Dispose(); _updating = false; }
        }
        internal double ReadInitial(CompositionProperty<double> property)
        {
            Check(); _ = Name(property);
            if (_updating || _group is not null || _animations.ContainsKey(property)) throw new InvalidOperationException("Initial values require idle slots.");
            return Baseline(property);
        }
        internal void WriteInitial(CompositionProperty<double> property, double value) { Write(property, value); _values[property] = value; }
        public void SetValue(CompositionProperty<double> property, double value)
        {
            Check(); IndependentDoubleAnimation.ValidateValue(property, value); _ = Name(property);
            _group?.Dispose();
            if (_animations.TryGetValue(property, out var previous)) previous.Session?.Dispose();
            _values[property] = value; Write(property, value); PublicationChanged();
        }
        private void Write(CompositionProperty<double> property, double value)
        {
            if (property == CompositionVisual.OpacityProperty) _visual.Opacity = (float)value;
            else if (property == CompositionVisual.RotationAngleProperty) _visual.RotationAngle = (float)value;
            else if (property == CompositionVisual.OffsetXProperty) { var offset = _visual.Offset; offset.X = (float)value; _visual.Offset = offset; }
            else if (property == CompositionVisual.OffsetYProperty) { var offset = _visual.Offset; offset.Y = (float)value; _visual.Offset = offset; }
            else if (property == CompositionVisual.ScaleXProperty) { var scale = _visual.Scale; scale.X = (float)value; _visual.Scale = scale; }
            else if (property == CompositionVisual.ScaleYProperty) { var scale = _visual.Scale; scale.Y = (float)value; _visual.Scale = scale; }
            // A 2D layer that never projects keeps no TransformMatrix expression.
            else if (IndependentCompositionProjection.IsProjectionProperty(property) && (_projection is not null || value != 0))
                EnsureProjection().InsertScalar(ProjectionName(property), (float)value);
            PublicationChanged();
        }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation)
        {
            Check(); if (animation is null) throw new ArgumentNullException(nameof(animation));
            _group?.Dispose();
            _ = Name(animation.Property); var baseline = Baseline(animation.Property);
            if (_animations.TryGetValue(animation.Property, out var previous)) previous.Session?.Dispose();
            // Reuse the exact native group clock without changing the scalar API's ability
            // to animate different properties concurrently on the same layer.
            var plan = new WinUICompositionGroupPlan(new(new[] { animation }, new[] { new IndependentCompositionBaseline(animation.Property, baseline) }), Baseline);
            var native = new NativeGroup(this) { ScalarProperty = animation.Property };
            var handle = new WinUICompositionGroupSession(plan, native); native.Session = handle;
            _animations.Add(animation.Property, native);
            handle.Start(); PublicationChanged(); return handle;
        }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
        {
            Check(); ArgumentNullException.ThrowIfNull(group);
            if (_updating || _group is not null || _animations.Count != 0)
                throw new InvalidOperationException("A group requires an idle, immutable layer.");
            // Validate all members before allocating or binding any native objects.
            var plan = new WinUICompositionGroupPlan(group, Baseline);
            var native = new NativeGroup(this);
            var handle = new WinUICompositionGroupSession(plan, native);
            native.Session = handle; _group = handle; _nativeGroup = native;
            handle.Start(); PublicationChanged(); return handle;
        }
        public void Dispose()
        {
            _owner.CheckThread(); if (IsDisposed) return; IsDisposed = true;
            _owner._independentLayers.Remove(this); _owner._independentBytes -= _bytes; _bytes = 0;
            var children = _owner._independentLayers.Where(layer => ReferenceEquals(layer._treeParent, this)).ToArray();
            _owner._independentTree = _owner._independentTree.Where(node => !node.Layer.IsDisposed).ToArray();
            var pixels = _pixels; _pixels = null;
            DrawingSessionCleanup.Run(() => DrawingSessionCleanup.DisposeAll(children), () => _group?.Dispose(),
                () => DrawingSessionCleanup.Run(_animations.Values.ToArray().Select<NativeGroup, Action>(animation => () => animation.Session?.Dispose()).ToArray()),
                () => _owner._drawingDevice!.DeviceLost -= DeviceLost,
                DetachTree, () => _anchor.Children.RemoveAll(), () => _visual.Clip = null, () => _treeClip?.Dispose(),
                () => { if (_projectionMatrix is not null) _visual.StopAnimation("TransformMatrix"); }, () => _projectionMatrix?.Dispose(), () => _projection?.Dispose(),
                _visual.Dispose, _anchor.Dispose, _brush.Dispose,
                () => pixels?.Dispose(), _graphics.Dispose);
        }
        private sealed class NativeGroup(IndependentLayer layer) : IWinUICompositionGroupNative
        {
            internal WinUICompositionGroupSession? Session;
            internal CompositionProperty<double>? ScalarProperty;
            private WinUICompositionGroupPlan? _plan;
            private CompositionPropertySet? _clock;
            private CompositionAnimationGroup? _bindings;
            private readonly List<ExpressionAnimation> _expressions = new();
            private NativeAnimation? _timeline;
            private readonly List<(string Name, NativeAnimation Timeline)> _tracks = new();
            private readonly List<AnimationController> _trackControllers = new();
            private CompositionEasingFunction? _linear;
            private CompositionScopedBatch? _batch;
            private AnimationController? _controller;
            private Action? _completed;
            private bool _released;

            public void Check(bool threadOnly = false)
            { if (threadOnly) layer._owner.CheckThread(); else layer.Check(); }

            public void Prepare(WinUICompositionGroupPlan plan, Action completed)
            {
                _plan = plan; _completed = completed;
                var compositor = layer._visual.Compositor;
                _clock = compositor.CreatePropertySet();
                _clock.InsertScalar("Progress", 0); _clock.InsertScalar("State", 0);
                _bindings = compositor.CreateAnimationGroup();
                foreach (var member in plan.Members)
                {
                    var expression = compositor.CreateExpressionAnimation(member.Expression);
                    _expressions.Add(expression); expression.Target = member.Target;
                    expression.SetReferenceParameter("clock", _clock);
                    foreach (var parameter in member.Parameters)
                        expression.SetScalarParameter(parameter.Key, parameter.Value);
                    if (member.OnProjection) _projectionMembers.Add((member.Target, expression)); else _bindings.Add(expression);
                }
                _timeline = compositor.CreateScalarKeyFrameAnimation();
                _timeline.Duration = plan.Duration;
                _timeline.IterationBehavior = AnimationIterationBehavior.Count; _timeline.IterationCount = 1;
                _timeline.StopBehavior = AnimationStopBehavior.LeaveCurrentValue;
                _linear = compositor.CreateLinearEasingFunction();
                _timeline.InsertKeyFrame(0, 0); _timeline.InsertKeyFrame(1, 1, _linear);
                foreach (var member in plan.Members)
                {
                    if (member.TrackName is not { } name) continue;
                    var track = compositor.CreateScalarKeyFrameAnimation(); _tracks.Add((name, track)); _clock.InsertScalar(name, member.Track[0].Value);
                    track.Duration = plan.Duration; track.IterationBehavior = AnimationIterationBehavior.Count; track.IterationCount = 1;
                    track.StopBehavior = AnimationStopBehavior.LeaveCurrentValue;
                    foreach (var frame in member.Track) track.InsertKeyFrame(frame.Key, frame.Value, _linear);
                }
            }

            internal Dictionary<CompositionProperty<double>, double>? SampleValues()
            {
                if (_released || _plan is null || Session is null) return null;
                var progress = Session.IsCompleted ? 1d : _controller?.Progress ?? 0;
                if (!double.IsFinite(progress) || progress < 0 || progress > 1) throw new InvalidOperationException("The native group returned an invalid normalized position.");
                var time = TimeSpan.FromTicks((long)(_plan.Duration.Ticks * progress));
                return _plan.Members.ToDictionary(member => member.Property, member => member.Request.Sample(time, member.Baseline));
            }
            private readonly List<(string Target, ExpressionAnimation Expression)> _projectionMembers = new();
            public void Install()
            {
                if (_bindings!.Count > 0) layer._visual.StartAnimationGroup(_bindings);
                if (_projectionMembers.Count == 0) return;
                var set = layer.EnsureProjection();
                foreach (var (target, expression) in _projectionMembers) set.StartAnimation(target, expression);
            }
            private void StopProjection() { if (layer._projection is { } set) foreach (var (target, _) in _projectionMembers) set.StopAnimation(target); }
            public void Activate() => _clock!.InsertScalar("State", 1);
            public void StartClock()
            {
                // Expression animations are infinite and MUST stay outside this completion
                // scope. Only the finite common clock contributes to group completion.
                _batch = layer._visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
                _batch.Completed += NativeCompleted;
                try
                {
                    _clock!.StartAnimation("Progress", _timeline!);
                    _controller = _clock.TryGetAnimationController("Progress") ??
                        throw new NotSupportedException("The WinUI group clock controller is unavailable.");
                    // Started in the same commit and with the same duration as Progress: one time origin.
                    foreach (var (name, timeline) in _tracks)
                    {
                        _clock.StartAnimation(name, timeline);
                        _trackControllers.Add(_clock.TryGetAnimationController(name) ?? throw new NotSupportedException("The WinUI track controller is unavailable."));
                    }
                }
                catch (Exception error) { DrawingSessionCleanup.Rollback(error, _batch.End); throw; }
                _batch.End();
            }
            public void PauseClock() { _controller!.Pause(); foreach (var track in _trackControllers) track.Pause(); layer.PublicationChanged(); }
            public void ResumeClock() { _controller!.Resume(); foreach (var track in _trackControllers) track.Resume(); layer.PublicationChanged(); }
            private void NativeCompleted(object sender, CompositionBatchCompletedEventArgs args)
            {
                layer._element.DispatcherQueue.TryEnqueue(() =>
                {
                    if (_released || layer.IsDisposed) return;
                    if (!layer._owner.IsAvailable || !layer._owner.IsVisible || !layer.Matches(layer._owner.Info))
                    { try { layer.Dispose(); } catch (Exception error) { Report(error); } return; }
                    _completed?.Invoke();
                });
            }
            public void Restore(bool previous)
            {
                if (layer.IsDisposed || _plan is null) return;
                // One shared state gate restores all expressions before their bindings are
                // removed. Synchronous changes on this compositor form the same UI commit;
                // ScopedBatch is used for completion only, never as a transaction primitive.
                _clock?.InsertScalar("State", previous ? 0 : 2);
                _clock?.StopAnimation("Progress"); foreach (var (name, _) in _tracks) _clock?.StopAnimation(name);
                StopProjection();
                if (_bindings is not null) layer._visual.StopAnimationGroup(_bindings);
                foreach (var member in _plan.Members)
                {
                    var value = previous ? member.Previous : member.Baseline;
                    layer.Write(member.Property, value);
                    if (!previous) layer._values[member.Property] = value;
                }
            }
            public void Release()
            {
                if (_released) return; _released = true; _completed = null;
                var batch = _batch; _batch = null;
                var bindings = _bindings; _bindings = null;
                var clock = _clock; _clock = null;
                _controller = null; // Never closed: the compositor may still have it queued for the next commit. Its animation owns it.
                var timeline = _timeline; _timeline = null;
                var linear = _linear; _linear = null;
                var expressions = _expressions.ToArray(); _expressions.Clear();
                var tracks = _tracks.ToArray(); _tracks.Clear(); _trackControllers.Clear();
                DrawingSessionCleanup.Run(
                    () => { if (batch is not null) batch.Completed -= NativeCompleted; },
                    () => { if (bindings is not null) layer._visual.StopAnimationGroup(bindings); }, StopProjection, () => _projectionMembers.Clear(),
                    () => clock?.StopAnimation("Progress"), () => { foreach (var (name, _) in tracks) clock?.StopAnimation(name); },
                    () => DrawingSessionCleanup.DisposeAll(tracks.Select(track => track.Timeline).ToArray()),
                    () => batch?.Dispose(),
                    () => DrawingSessionCleanup.DisposeAll(expressions),
                    () => bindings?.Dispose(), () => timeline?.Dispose(), () => linear?.Dispose(), () => clock?.Dispose());
            }
            public void Retire() => layer.Dispose();
            public void Detached()
            {
                if (ReferenceEquals(layer._group, Session)) { layer._group = null; layer._nativeGroup = null; }
                if (ScalarProperty is { } property && layer._animations.TryGetValue(property, out var current) && ReferenceEquals(current, this)) layer._animations.Remove(property);
                Session = null;
            }
            public void Report(Exception error) => layer.LastCallbackError = error;
        }
    }
}
