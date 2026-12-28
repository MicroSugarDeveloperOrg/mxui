using System.Diagnostics;
using System.Threading;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

/// <summary>Optional GPU presentation thread for platforms without a compositor animation API.
/// Animation sampling occurs on that dedicated thread, NOT the scene/UI thread. One bounded
/// latest-state mailbox, one native target per host and no per-layer tasks. Optional active
/// IME/scroll observers receive coalesced UI notifications after successful submission.</summary>
public sealed class GpuIndependentCompositionFeature : IRenderSurfaceIndependentCompositionFeature, IRenderSurfaceIndependentCompositionDiagnosticsFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IRenderSurfaceIndependentCompositionTreeFeature, IRenderSurfaceIndependentCompositionContentFeature, IIndependentCompositionContentCapabilitiesProvider, IRenderSurfaceIndependentSpringFeature, IIndependentCompositionPresentedInputCapabilities, IIndependentCompositionPresentedProjectionCapabilities, IRenderSurfacePresentationObserverFeature, IRenderSurfaceIndependentScrollFeature, IRenderSurfaceIndependentCompositionActivationFeature, IIndependentSpringStateCapabilitiesProvider, IIndependentScrollBudget, IDisposable
{
    public bool SupportsContentUpdates => true;
    public bool SupportsContinuousSpringState => true;
    public void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates)
    {
        Check();
        IndependentCompositionContentTransaction.Run(updates,
            layer => NativeLayers.Resolve(layer) is Layer owned && ReferenceEquals(owned.Owner, this) ? owned : throw new ArgumentException("Foreign content layer."),
            (layer, update) => layer.PrepareContent(update), action => { action(); Publish(); }, Dispose);
    }
    public bool SupportsPresentedTransforms => true;
    public bool SupportsPresentedProjections => true;
    private readonly List<Action> _presentationObservers = new();
    private int _observerCount, _presentationQueued;
    public IDisposable ObservePresentation(Action changed)
    {
        Check(); if (changed is null) throw new ArgumentNullException(nameof(changed));
        _presentationObservers.Add(changed); Volatile.Write(ref _observerCount, _presentationObservers.Count);
        return new PresentationSubscription(this, changed);
    }
    private sealed class PresentationSubscription(GpuIndependentCompositionFeature owner, Action changed) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (Environment.CurrentManagedThreadId != owner._ui) throw new InvalidOperationException("Presentation observation belongs to the UI thread.");
            if (_disposed) return; _disposed = true;
            owner._presentationObservers.Remove(changed); Volatile.Write(ref owner._observerCount, owner._presentationObservers.Count);
        }
    }
    private void NotifyPresentation()
    {
        if (Volatile.Read(ref _observerCount) == 0 || Interlocked.CompareExchange(ref _presentationQueued, 1, 0) != 0) return;
        try
        {
            _post(() =>
            {
                Interlocked.Exchange(ref _presentationQueued, 0);
                if (_disposed || !_host.IsVisible || !_host.Surface.IsAvailable) return;
                foreach (var observer in _presentationObservers.ToArray())
                    try { observer(); } catch (Exception error) { try { Trace.TraceError(error.ToString()); } catch { } }
            });
        }
        catch (Exception error) { Interlocked.Exchange(ref _presentationQueued, 0); Interlocked.CompareExchange(ref _error, error, null); }
    }
    private sealed record PresentedLayer(int Id, IndependentCompositionPresentation State);
    private PresentedLayer[] _presentedLayers = Array.Empty<PresentedLayer>();
    public IIndependentCompositionAnimation StartAnimationGroup(IIndependentCompositionLayer root, IndependentCompositionAnimationGroup animation, IReadOnlyList<IndependentCompositionInitialValue> values)
        => Activate(root, values, layer => layer.StartAnimationGroup(animation));
    public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer root, IndependentSpringAnimation animation, IReadOnlyList<IndependentCompositionInitialValue> values)
        => Activate(root, values, layer => layer.StartSpring(animation));
    private T Activate<T>(IIndependentCompositionLayer root, IReadOnlyList<IndependentCompositionInitialValue> values, Func<Layer, T> start)
    {
        Check();
        if (values is null) throw new ArgumentNullException(nameof(values));
        if (values.Count > 96 || NativeLayers.Resolve(root) is not Layer target || !ReferenceEquals(target.Owner, this)) throw new ArgumentException("Invalid activation root or value budget.");
        var seen = new HashSet<(Layer, CompositionProperty<double>)>();
        var changes = values.Select(value =>
        {
            if (value is null || NativeLayers.Resolve(value.Layer) is not Layer layer || !ReferenceEquals(layer.Owner, this) || !seen.Add((layer, value.Property))) throw new ArgumentException("Foreign or duplicate activation value.");
            return (Layer: layer, value.Property, value.Value, Previous: layer.ReadInitial(value.Property));
        }).ToArray();
        try { foreach (var value in changes) value.Layer.WriteInitial(value.Property, value.Value); return start(target); }
        catch { foreach (var value in changes) value.Layer.WriteInitial(value.Property, value.Previous); throw; }
    }
    private sealed record PresentedScroll(int Id, IndependentScrollPresentation State);
    private PresentedScroll[] _presentedScrolls = Array.Empty<PresentedScroll>();
    public IIndependentScrollAnimation StartScroll(IIndependentCompositionLayer layer, IndependentScrollAnimation request, IReadOnlyList<IndependentScrollVisibility>? visibility = null)
    {
        Check(); if (request is null) throw new ArgumentNullException(nameof(request));
        if (NativeLayers.Resolve(layer) is not Layer target || !ReferenceEquals(target.Owner, this)) throw new ArgumentException("Foreign scroll layer.", nameof(layer));
        var changes = (visibility ?? Array.Empty<IndependentScrollVisibility>()).Select(value =>
        {
            if (value is null || NativeLayers.Resolve(value.Layer) is not Layer owned || !ReferenceEquals(owned.Owner, this)) throw new ArgumentException("Foreign visibility layer.");
            return (Layer: owned, value.Opacity, Previous: owned.ScrollOpacity);
        }).ToArray();
        if (changes.Length > 16 || changes.Select(value => value.Layer).Distinct().Count() != changes.Length) throw new ArgumentException("Invalid scroll visibility group.");
        IIndependentScrollAnimation? motion = null;
        try
        {
            motion = target.StartScroll(request, publish: false);
            foreach (var change in changes) change.Layer.ScrollOpacity = change.Opacity;
            Publish(); return motion;
        }
        catch
        {
            foreach (var change in changes) change.Layer.ScrollOpacity = change.Previous;
            motion?.Dispose(); throw;
        }
    }
    public IIndependentSpringAnimation StartSpring(IIndependentCompositionLayer layer, IndependentSpringAnimation request)
    {
        Check(); if (request is null) throw new ArgumentNullException(nameof(request));
        if (NativeLayers.Resolve(layer) is not Layer target || !ReferenceEquals(target.Owner, this))
            throw new ArgumentException("A spring target must belong to this GPU host.", nameof(layer));
        return target.StartSpring(request);
    }
    private readonly IRenderSurfaceHost _host;
    private readonly Func<RenderSurfaceInfo, Action<IDrawingContext>, byte[]> _paint;
    private readonly Action<Action> _post;
    private readonly Func<IGpuCompositionPresenter> _factory;
    private readonly Action? _readinessChanged;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly HashSet<Layer> _layers = new();
    private readonly int _ui = Environment.CurrentManagedThreadId;
    private readonly Thread _worker;
    private Snapshot[] _latest = Array.Empty<Snapshot>();
    private (Layer Layer, int ParentId, Rect? Clip)[]? _tree;
    private int _treeSupported;
    private int _treeDepthReserved;
    private long TreeReservation(RenderSurfaceInfo info) => checked((long)info.PixelWidth * info.PixelHeight * 5 * _treeDepthReserved);
    private RenderSurfaceInfo _info;
    private long _bytes, _readingBytes, _uploadedBytes, _revision, _presented;
    private int _nextId, _ready, _stopped;
    private bool _disposed;
    private Exception? _error;
    private const long Budget = 128L * 1024 * 1024;
    public string Backend { get; }
    // 2D scalars plus 3D projection: the presenter draws the layer quad with its homography (w in clip space).
    private static readonly IndependentCompositionCapabilities Capabilities = new(IndependentCompositionExecution.DedicatedGpuThread,
        IndependentCompositionProperties.All | IndependentCompositionProperties.Projection, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames,
        IndependentCompositionEasings.All, IndependentCompositionEasings.All);
    public IndependentCompositionCapabilities IndependentCapabilities => Capabilities;
    // Whole-frame mailbox guarantees timing/coordinates, not equivalence of moving sampled
    // textures to shared text/effect rerasterization at fractional physical coordinates.
    public IndependentCompositionGroupGuarantees GroupGuarantees =>
        IndependentCompositionGroupGuarantees.ExactTranslation & ~IndependentCompositionGroupGuarantees.ExactTranslationPixels | IndependentCompositionGroupGuarantees.ExactProjectionPixels;
    public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(_host);
    public bool IsReady => Volatile.Read(ref _ready) != 0;
    public Exception? RenderError => Volatile.Read(ref _error);
    public long PresentedFrames => Interlocked.Read(ref _presented);
    public bool IsWorkerStopped => Volatile.Read(ref _stopped) != 0;
    public GpuIndependentCompositionFeature(IRenderSurfaceHost host, string backend,
        Func<IGpuCompositionPresenter> factory, Func<RenderSurfaceInfo, Action<IDrawingContext>, byte[]> paint, Action<Action> post, Action? readinessChanged = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host)); Backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _factory = factory ?? throw new ArgumentNullException(nameof(factory)); _paint = paint ?? throw new ArgumentNullException(nameof(paint)); _post = post ?? throw new ArgumentNullException(nameof(post));
        _readinessChanged = readinessChanged;
        _info = host.Surface.Info; CheckSize(_info, 0); host.StateChanged += Changed;
        _worker = new Thread(Run) { IsBackground = true, Name = "Mxui independent GPU" };
        try { _worker.Start(); } catch { host.StateChanged -= Changed; _wake.Dispose(); throw; }
    }
    private static long FrameReservation(RenderSurfaceInfo info) => checked((long)info.PixelWidth * info.PixelHeight * 4 * 3);
    bool IIndependentScrollBudget.FitsWindow(long windowBytes, long otherLayerBytes, bool replacing)
    {
        // The clip root and scrolling child require two levels plus the tree target.
        // On first publication allow a repaint before activation. On handoff the old
        // pixels remain live until the transaction commits and the GPU catches up.
        var info = _host.Surface.Info;
        var tree = checked((long)info.PixelWidth * info.PixelHeight * 5 * Math.Max(3, _treeDepthReserved));
        var live = replacing ? _bytes : checked(_bytes + 2 * (otherLayerBytes + windowBytes));
        var reading = Math.Max(live / 2, Interlocked.Read(ref _readingBytes));
        var uploaded = Math.Max(live / 2, Interlocked.Read(ref _uploadedBytes));
        return FitsSize(info, checked(tree + live + reading + uploaded + 4 * windowBytes));
    }

    private bool FitsSize(RenderSurfaceInfo info, long textures)
    {
        // In addition to the swap chain, reserve the Cairo image, pending and
        // last uploaded pixels, and the GPU background texture.
        if (RequiresBackdrop) textures += checked((long)info.PixelWidth * info.PixelHeight * 16);
        return info.PixelWidth <= 4096 && info.PixelHeight <= 4096 && FrameReservation(info) + textures <= Budget;
    }
    private void CheckSize(RenderSurfaceInfo info, long textures)
    {
        if (!FitsSize(info, textures))
            throw new InvalidOperationException("Independent target exceeds its axis/buffer reservation budget.");
    }
    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _ui) throw new InvalidOperationException("Pixel publication belongs to the toolkit UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(GpuIndependentCompositionFeature));
        if (!_host.Surface.IsAvailable || !_host.IsVisible) throw new InvalidOperationException("A visible native target is required.");
        if (RenderError is { } error) throw new NotSupportedException("Independent GPU target failed.", error);
    }
    private byte[]? _backdrop;
    private bool _waitingForBackdrop;
    private bool _childVisible;
    private long _submittedRevision;
    internal bool RequiresBackdrop { get; set; }
    internal bool NeedsBackdrop => RequiresBackdrop && !_disposed && (_layers.Count != 0 || _waitingForBackdrop);
    internal void CommitBackdrop(byte[] pixels)
    {
        if (!NeedsBackdrop || RenderError != null) return;
        var info = _host.Surface.Info;
        if (pixels.Length != checked(info.PixelWidth * info.PixelHeight * 4))
            throw new InvalidOperationException("Stale X11 backdrop size.");
        try
        {
            CheckSize(info, checked(_bytes + Interlocked.Read(ref _readingBytes) +
                Interlocked.Read(ref _uploadedBytes) + TreeReservation(info)));
        }
        catch (InvalidOperationException error) { RejectBackdrop(error.Message, false); return; }
        for (var i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255)
            {
                // A new worker cannot make the shared pixels opaque. Both GTK hosts
                // remember non-temporary failures until the surface generation changes.
                RejectBackdrop("The shared picture is translucent.", temporary: false);
                return;
            }
        Publish(pixels);
    }

    internal bool CoverageLost { get; private set; }
    internal void RejectBackdrop(string reason, bool temporary = true)
    {
        if (_disposed || RenderError != null) return;
        CoverageLost = temporary;
        Volatile.Write(ref _error, new NotSupportedException(reason));
        lock (_gate) if (!IsWorkerStopped) _wake.Set();
    }

    private void Publish() => Publish(null);
    private int _batches; private bool _batched;
    /// <summary>The worker takes the writes of one action together.</summary>
    private void Batch(Action action)
    {
        _batches++;
        try { action(); }
        finally { if (--_batches == 0 && _batched) { _batched = false; if (!_disposed) Publish(); } }
    }
    private void Publish(byte[]? pixels)
    {
        if (_batches != 0 && pixels == null) { _batched = true; return; }
        var snapshots = _tree is { } tree
            ? tree.Where(n => !n.Layer.IsDisposed && n.Layer.Pixels is not null).Select(n => n.Layer.Snapshot(n.ParentId, n.Clip, true)).ToArray()
            : _layers.Where(l => !l.IsDisposed && l.Pixels is not null).OrderBy(l => l.Id).Select(l => l.Snapshot()).ToArray();
        lock (_gate)
        {
            if (_disposed) return;
            // A layer addition, removal or repaint must wait for the corresponding GTK
            // frame. Scalar-only changes (pause, seek, retarget) reuse the committed image.
            if (RequiresBackdrop && pixels == null && (_waitingForBackdrop ||
                snapshots.Length != _latest.Length || snapshots.Where((s, i) =>
                    s.Id != _latest[i].Id || s.Version != _latest[i].Version).Any()))
            {
                if (!_waitingForBackdrop) _post(() => { if (NeedsBackdrop && _waitingForBackdrop) _host.RequestFrame(); });
                _waitingForBackdrop = true;
                return;
            }
            if (pixels != null)
            {
                _backdrop = pixels;
                _waitingForBackdrop = false;
                _info = _host.Surface.Info;
            }
            _latest = snapshots;
            _revision++;
            if (!IsWorkerStopped) _wake.Set();
            // A GTK draw containing only the background must not return to GDK before
            // the first complete child swap. Never fence ordinary frames or teardown.
            if (pixels != null && !_childVisible && snapshots.Length > 0)
            {
                var expected = _revision;
                var start = Stopwatch.GetTimestamp();
                while (_submittedRevision < expected && !IsWorkerStopped && !_disposed)
                {
                    var remaining = 200 - (int)((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
                    if (remaining <= 0)
                    {
                        RejectBackdrop("First X11 presentation timed out.", false);
                        break;
                    }
                    Monitor.Wait(_gate, remaining);
                }
            }
        }
    }
    public void SetTree(IndependentCompositionTree tree)
    {
        Check(); if (tree is null) throw new ArgumentNullException(nameof(tree));
        if (Volatile.Read(ref _treeSupported) == 0) throw new NotSupportedException("The selected presenter has no native tree consumer.");
        if (tree.Nodes.Count != _layers.Count) throw new ArgumentException("A tree must describe every live layer of this feature.", nameof(tree));
        var nodes = new (Layer Layer, int ParentId, Rect? Clip)[tree.Nodes.Count];
        var ids = new Dictionary<IIndependentCompositionLayer, Layer>(); var depth = new Dictionary<Layer, int>(); var maximum = 0;
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = tree.Nodes[i];
            var layer = NativeLayers.Resolve(node.Layer) as Layer;
            if (layer is null || !ReferenceEquals(layer.Owner, this)) throw new ArgumentException("A tree contains a foreign layer.", nameof(tree));
            var parent = node.Parent is null ? null : ids[node.Parent];
            var level = parent is null ? 1 : depth[parent] + 1; maximum = Math.Max(maximum, level);
            depth.Add(layer, level); ids.Add(node.Layer, layer); nodes[i] = (layer, parent?.Id ?? 0, node.Clip);
        }
        var info = _host.Surface.Info;
        // Full-surface RGBA+stencil targets are bounded before the render thread allocates them.
        var reservedDepth = Math.Max(_treeDepthReserved, maximum + 1);
        var treeBytes = checked((long)info.PixelWidth * info.PixelHeight * 5 * reservedDepth);
        CheckSize(info, checked(_bytes + Interlocked.Read(ref _readingBytes) + Interlocked.Read(ref _uploadedBytes) + treeBytes));
        _treeDepthReserved = reservedDepth; _tree = nodes; Publish();
    }
    private void Changed(object? sender, EventArgs args)
    {
        if (!_host.Surface.IsAvailable || !_host.IsVisible) { Dispose(); return; }
        var info = _host.Surface.Info;
        foreach (var layer in _layers.ToArray()) if (!layer.Matches(info)) layer.Dispose();
        try { CheckSize(info, checked(_bytes + Interlocked.Read(ref _readingBytes) + Interlocked.Read(ref _uploadedBytes) + TreeReservation(info))); }
        catch (InvalidOperationException error) { Volatile.Write(ref _error, error); Dispose(); return; }
        lock (_gate)
        {
            if (RequiresBackdrop && _backdrop != null && _waitingForBackdrop) return;
            _info = info;
            _revision++;
            if (!IsWorkerStopped) _wake.Set();
        }
    }
    /// <summary>Notify a native child-target position/clip update without requesting a scene frame.
    /// The worker can fail at any moment, so a host cannot rule that out before the call. A failed, disposed or
    /// hidden target has nothing to move: this does nothing, and <see cref="RenderError"/> and the readiness
    /// notification report the failure.</summary>
    public void InvalidatePresentation()
    {
        if (Environment.CurrentManagedThreadId != _ui) throw new InvalidOperationException("Pixel publication belongs to the toolkit UI thread.");
        if (_disposed || RenderError is not null || !_host.Surface.IsAvailable || !_host.IsVisible) return;
        lock (_gate) { _revision++; if (!IsWorkerStopped) _wake.Set(); }
    }
    public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        => NativeLayers.Publish(hidden => CreateTrackedLayer(bounds, painter, hidden));
    private IIndependentCompositionLayer CreateTrackedLayer(Rect bounds, Action<IDrawingContext> painter, bool hidden)
    {
        Check(); if (_layers.Count >= 16) throw new InvalidOperationException("Independent layer count budget exceeded.");
        var layer = new Layer(this, checked(++_nextId)); _layers.Add(layer);
        if (_tree is { } tree) _tree = tree.Concat(new[] { (layer, 0, (Rect?)null) }).ToArray();
        try { if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0); layer.Update(bounds, painter); return layer; } catch { layer.Dispose(); throw; }
    }
    private void Run()
    {
        IGpuCompositionPresenter? presenter = null;
        var uploaded = new Dictionary<int, (long Version, long Bytes)>(); var completed = new HashSet<(Layer.Animation Animation, int Version)>();
        var frames = new GpuCompositionLayerFrame[16]; var seenRevision = -1L; RenderSurfaceInfo? previous = null; var retryPresentation = false;
        try
        {
            RenderSurfaceInfo initial; lock (_gate) initial = _info;
            presenter = _factory(); presenter.Initialize(initial); Volatile.Write(ref _treeSupported, presenter is IGpuCompositionTreePresenter ? 1 : 0); Volatile.Write(ref _ready, 1);
            NotifyReadiness();
            while (true)
            {
                var frameStarted = Stopwatch.GetTimestamp();
                Snapshot[] snapshots; RenderSurfaceInfo info; long revision; byte[]? backdrop;
                lock (_gate)
                {
                    if (_disposed || RenderError != null) break;
                    snapshots = _latest;
                    backdrop = _backdrop;
                    info = _info;
                    revision = _revision;
                    if (seenRevision != revision) { _readingBytes = 0; foreach (var snapshot in snapshots) _readingBytes += snapshot.Pixels.LongLength; }
                }
                if (presenter is OpenGlesCompositionPresenter { IsX11: true } && backdrop == null)
                {
                    _wake.WaitOne();
                    continue;
                }
                if (!ReferenceEquals(previous, info) || seenRevision != revision) { presenter.Resize(info); previous = info; }
                var active = false; var scrollChanged = false; var now = Stopwatch.GetTimestamp(); var completionCount = completed.Count;
                var scrollSamples = new List<PresentedScroll>();
                for (var i = 0; i < snapshots.Length; i++)
                {
                    var s = snapshots[i];
                    if (!uploaded.TryGetValue(s.Id, out var old) || old.Version != s.Version)
                    { presenter.Upload(s.Id, s.Width, s.Height, s.Pixels); uploaded[s.Id] = (s.Version, s.Pixels.LongLength); Interlocked.Exchange(ref _uploadedBytes, uploaded.Values.Sum(v => v.Bytes)); }
                    var f = new GpuCompositionLayerFrame { Id = s.Id, Bounds = s.Bounds, ParentId = s.ParentId, Clip = s.Clip };
                    f.Opacity = Sample(s, 0, now, completed, ref active); f.OffsetX = Sample(s, 1, now, completed, ref active); f.OffsetY = Sample(s, 2, now, completed, ref active);
                    f.ScaleX = Sample(s, 3, now, completed, ref active); f.ScaleY = Sample(s, 4, now, completed, ref active); f.RotationAngle = Sample(s, 5, now, completed, ref active);
                    f.RotationAngleX = Sample(s, 6, now, completed, ref active); f.RotationAngleY = Sample(s, 7, now, completed, ref active);
                    f.PerspectiveDepth = Sample(s, 8, now, completed, ref active); f.CenterX = Sample(s, 9, now, completed, ref active); f.CenterY = Sample(s, 10, now, completed, ref active);
                    if (s.Scroll is { } scroll)
                    {
                        var sample = scroll.Request.Sample(TimeSpan.FromSeconds(Math.Max(0, (double)(now - scroll.Started) / Stopwatch.Frequency)));
                        f.OffsetX = scroll.Request.Window.X - sample.Offset.X; f.OffsetY = scroll.Request.Window.Y - sample.Offset.Y;
                        active |= !sample.IsCompleted && !sample.NeedsContent;
                        var oldScroll = Volatile.Read(ref _presentedScrolls).FirstOrDefault(value => value.Id == s.Id);
                        scrollChanged |= oldScroll is null || oldScroll.State.WindowVersion != scroll.Version || !oldScroll.State.Sample.Offset.Equals(sample.Offset) ||
                            oldScroll.State.Sample.NeedsContent != sample.NeedsContent || oldScroll.State.Sample.IsCompleted != sample.IsCompleted;
                        scrollSamples.Add(new(s.Id, new(0, info.Generation, scroll.Version, scroll.Request.Window, sample, s.Version)));
                    }
                    frames[i] = f;
                }
                if (seenRevision != revision)
                {
                    foreach (var id in uploaded.Keys.Where(id => !snapshots.Any(s => s.Id == id)).ToArray()) { presenter.Remove(id); uploaded.Remove(id); }
                    completed.RemoveWhere(a => !snapshots.Any(s => s.Values.Any(v => ReferenceEquals(v.Animation, a.Animation) && v.Version == a.Version)));
                    Interlocked.Exchange(ref _uploadedBytes, uploaded.Values.Sum(v => v.Bytes));
                }
                if (active || scrollChanged || retryPresentation || seenRevision != revision || completed.Count != completionCount)
                {
                    if (backdrop != null) ((OpenGlesCompositionPresenter)presenter).SetBackdrop(backdrop, info);
                    if (snapshots.Any(s => s.Tree)) ((IGpuCompositionTreePresenter)presenter).PresentTree(frames, snapshots.Length, info);
                    else presenter.Present(frames, snapshots.Length, info);
                    if (backdrop != null && snapshots.Length == 0)
                    {
                        ((OpenGlesCompositionPresenter)presenter).Withdraw();
                        lock (_gate)
                        {
                            _childVisible = false;
                            if (ReferenceEquals(_backdrop, backdrop)) _backdrop = null;
                        }
                        _post(() => { if (!_disposed) _host.RequestFrame(); });
                    }
                    retryPresentation = snapshots.Length > 0 && presenter is IGpuCompositionPresentationStatus { LastFramePresented: false };
                    if (presenter is not IGpuCompositionPresentationStatus { LastFramePresented: false })
                    {
                        if (backdrop != null && snapshots.Length > 0)
                        {
                            lock (_gate)
                            {
                                _childVisible = true;
                                _submittedRevision = revision;
                                Monitor.PulseAll(_gate);
                            }
                        }
                        var frame = Interlocked.Increment(ref _presented);
                        Volatile.Write(ref _presentedScrolls, scrollSamples.Select(value => new PresentedScroll(value.Id,
                            new(frame, info.Generation, value.State.WindowVersion, value.State.Window, value.State.Sample, value.State.ContentVersion))).ToArray());
                        // Publish one immutable metadata set only after successful submission.
                        // Children need their complete parent chain, so only root layers are
                        // currently offered as independently sampled input roots.
                        // A projected layer presents its whole homography (the matrix the presenter drew).
                        Volatile.Write(ref _presentedLayers, frames.Take(snapshots.Length).Where(value => value.ParentId == 0).Select(value =>
                        {
                            var version = snapshots.First(snapshot => snapshot.Id == value.Id).Version;
                            return new PresentedLayer(value.Id, value.IsProjected
                                ? new(frame, info.Generation, value.LayerTransform, version, IndependentCompositionSampleSource.SubmittedFrame)
                                : new(frame, info.Generation, DrawingTransform.Translation(value.Bounds.X + value.OffsetX, value.Bounds.Y + value.OffsetY)
                                    .Concat(DrawingTransform.Rotation(value.RotationAngle)).Concat(DrawingTransform.Scaling(value.ScaleX, value.ScaleY)), version));
                        }).ToArray());
                        NotifyPresentation();
                    }
                }
                seenRevision = revision;
                // A 60Hz ceiling after a 120/144Hz blocking swap loses half the output frames.
                // Refresh-paced presenters need no extra frame delay. Retain a 1ms runaway
                // guard for a driver returning immediately, and 60Hz compatibility pacing otherwise.
                var frameMs = (Stopwatch.GetTimestamp() - frameStarted) * 1000d / Stopwatch.Frequency;
                _wake.WaitOne(FrameWait(active || retryPresentation, presenter is IGpuCompositionFramePacing { IsRefreshPaced: true } &&
                    presenter is not IGpuCompositionPresentationStatus { LastFramePresented: false }, frameMs));
            }
        }
        catch (Exception error) { Volatile.Write(ref _error, error); }
        finally
        {
            try { presenter?.Dispose(); } catch (Exception error) { Interlocked.CompareExchange(ref _error, error, null); }
            lock (_gate) { _latest = Array.Empty<Snapshot>(); _readingBytes = _uploadedBytes = 0; Volatile.Write(ref _stopped, 1); _wake.Dispose(); Monitor.PulseAll(_gate); }
            Volatile.Write(ref _ready, 0);
            NotifyReadiness();
        }
    }
    internal static int FrameWait(bool active, bool refreshPaced, double elapsedMilliseconds)
        => !active ? Timeout.Infinite : Math.Max(0, (int)Math.Ceiling((refreshPaced ? 1 : 1000d / 60) - elapsedMilliseconds));
    private void NotifyReadiness()
    {
        if (_readinessChanged is null) return;
        try { _post(() => { if (!_disposed) _readinessChanged(); }); }
        catch (Exception error) { Interlocked.CompareExchange(ref _error, error, null); }
    }
    private double Sample(Snapshot snapshot, int index, long now, HashSet<(Layer.Animation Animation, int Version)> completed, ref bool active)
    {
        var value = snapshot.Values[index]; var animation = value.Animation;
        if (animation is null) return value.Baseline;
        var elapsed = value.Elapsed + (value.Paused ? 0 : (double)(now - value.Started) / Stopwatch.Frequency);
        var result = animation.Value(elapsed);
        if (elapsed < animation.Total && !animation.SpringSettled) active |= !value.Paused;
        else if (completed.Add((animation, value.Version)))
        {
            try { _post(() => animation.Finish(value.Version)); } catch (Exception error) { Volatile.Write(ref _error, error); }
        }
        return result;
    }
    public void Dispose()
    {
        if (Environment.CurrentManagedThreadId != _ui) throw new InvalidOperationException("Dispose belongs to the toolkit UI thread.");
        if (_disposed) return; _host.StateChanged -= Changed;
        foreach (var layer in _layers.ToArray()) layer.Dispose();
        lock (_gate) { _disposed = true; _backdrop = null; _latest = Array.Empty<Snapshot>(); if (!IsWorkerStopped) _wake.Set(); }
        // Native context cleanup runs on its owner. Never Join/wait for GPU or worker on UI.
    }
    private const int Slots = 11;
    private static int Index(CompositionProperty<double> p) => p.Name switch { "Opacity" => 0, "OffsetX" => 1, "OffsetY" => 2, "ScaleX" => 3, "ScaleY" => 4, "RotationAngle" => 5,
        "RotationAngleX" => 6, "RotationAngleY" => 7, "PerspectiveDepth" => 8, "CenterPoint.X" => 9, "CenterPoint.Y" => 10, _ => throw new NotSupportedException("Unsupported independent property.") };
    private sealed record ValueState(double Baseline, Layer.Animation? Animation, long Started, double Elapsed, bool Paused, int Version);
    private sealed record ScrollState(IndependentScrollAnimation Request, long Started, long Version);
    private sealed record Snapshot(int Id, Rect Bounds, byte[] Pixels, int Width, int Height, long Version, ValueState[] Values, int ParentId, Rect? Clip, bool Tree, ScrollState? Scroll);
    private sealed class Layer : IIndependentCompositionTransactionLayer, IIndependentCompositionGroupLayer, IIndependentCompositionRasterizationLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionSpringLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        internal readonly GpuIndependentCompositionFeature Owner;
        public void InOneCommit(Action action) { Check(); Owner.Batch(action); }
        public bool SupportsPresentedTransforms => true;
        public bool SupportsPresentedProjections => true;
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        {
            Check();
            foreach (var layer in Volatile.Read(ref Owner._presentedLayers))
                if (layer.Id == Id && layer.State.Generation == Owner._host.Surface.Info.Generation)
                { presentation = layer.State; return true; }
            presentation = default; return false;
        }
        internal readonly int Id;
        internal byte[]? Pixels;
        private int _width, _height;
        private long _version;
        public long ContentVersion => _version;
        private readonly double _sx, _sy;
        private readonly double[] _baselines = { 1, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0 };
        private readonly Animation?[] _animations = new Animation?[Slots];
        private Group? _group;
        private ScrollHandle? _scroll;
        internal double ReadInitial(CompositionProperty<double> property)
        { Check(); var index = Index(property); if (_updating || _group is not null || _animations[index] is not null || _scroll is not null) throw new InvalidOperationException("Initial values require idle slots."); return _baselines[index]; }
        internal void WriteInitial(CompositionProperty<double> property, double value) => _baselines[Index(property)] = value;
        internal double ScrollOpacity
        {
            get { Check(); if (_group is not null || _animations[0] is not null || _updating) throw new InvalidOperationException("Scroll visibility requires an idle opacity slot."); return _baselines[0]; }
            set => _baselines[0] = value;
        }
        internal IIndependentScrollAnimation StartScroll(IndependentScrollAnimation request, bool publish = true)
        {
            Check(); if (_updating || _scroll is not null || _group is not null || _animations.Any(value => value is not null)) throw new InvalidOperationException("A scroll requires exclusive ownership of its layer.");
            if (request.Window.Width != Bounds.Width || request.Window.Height != Bounds.Height) throw new ArgumentException("The prepared image and window dimensions must agree.");
            _scroll = new(this, request); if (publish) Owner.Publish(); return _scroll;
        }
        private bool _updating;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true, scale);
        public bool IsDisposed { get; private set; }
        public long Generation { get; }
        public Rect Bounds { get; private set; }
        public Exception? LastCallbackError { get; internal set; }
        internal Layer(GpuIndependentCompositionFeature owner, int id) { Owner = owner; Id = id; var info = owner._host.Surface.Info; Generation = info.Generation; _sx = info.ScaleX; _sy = info.ScaleY; }
        internal bool Matches(RenderSurfaceInfo info) => info.Generation == Generation && info.ScaleX == _sx && info.ScaleY == _sy;
        private void Check() { Owner.Check(); if (IsDisposed) throw new ObjectDisposedException(nameof(Layer)); if (!Matches(Owner._host.Surface.Info)) throw new InvalidOperationException("Stale native layer."); }
        internal Snapshot Snapshot(int parentId = 0, Rect? clip = null, bool tree = false)
        {
            var values = new ValueState[Slots];
            for (var i = 0; i < Slots; i++) { var a = _animations[i]; values[i] = new(_baselines[i], a, a?.Started ?? 0, a?.Elapsed ?? 0, a?.IsPaused ?? false, a?.Version ?? 0); }
            return new(Id, Bounds, Pixels!, _width, _height, _version, values, parentId, clip, tree, _scroll?.State);
        }
        public void Update(Rect bounds, Action<IDrawingContext> painter)
            => UpdateCore(bounds, painter, false);
        public void UpdateContent(Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true);
        internal PreparedCompositionContent PrepareContent(IndependentCompositionContentUpdate update, Rect? window = null)
        {
            Check(); if (_updating) throw new InvalidOperationException("Nested content transaction.");
            var density = update.RasterScale ?? RasterScale;
            var previousBounds = Bounds;
            var info = IndependentCompositionRasterization.CaptureInfo(window ?? Bounds, Owner._host.Surface.Info, density);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            Owner.CheckSize(Owner._info, checked(Owner._bytes + Interlocked.Read(ref Owner._readingBytes) + Interlocked.Read(ref Owner._uploadedBytes) + 4 * bytes + Owner.TreeReservation(Owner._info)));
            var previous = Pixels; var oldWidth = _width; var oldHeight = _height; var oldVersion = _version; var oldDensity = RasterScale;
            byte[]? next = null; Owner._bytes += 4 * bytes; _updating = true;
            return new(() => { next = Owner._paint(info, update.Painter); if (next.LongLength != bytes) throw new ArgumentException("Expected tightly packed BGRA pixels."); },
                () => { Check(); if (_version != oldVersion) throw new InvalidOperationException("Content changed while staging."); },
                () => { Bounds = window ?? previousBounds; Pixels = next!; _width = info.PixelWidth; _height = info.PixelHeight; RasterScale = density; _version = oldVersion + 1; },
                () => { Bounds = previousBounds; Pixels = previous; _width = oldWidth; _height = oldHeight; RasterScale = oldDensity; _version = oldVersion; },
                () => Owner._bytes += 2 * bytes - 2 * (previous?.LongLength ?? 0),
                () => { Owner._bytes -= 4 * bytes; _updating = false; });
        }
        private void UpdateCore(Rect bounds, Action<IDrawingContext> painter, bool contentOnly, Point? rasterScale = null)
        {
            Check(); if (painter is null) throw new ArgumentNullException(nameof(painter)); if (_updating) throw new InvalidOperationException("Nested publication is not supported.");
            if (!contentOnly && _group is not null) throw new InvalidOperationException("Withdraw the whole group before changing its bounds; use UpdateContent for an atomic repaint.");
            var density = rasterScale ?? RasterScale;
            var info = IndependentCompositionRasterization.CaptureInfo(bounds, Owner._host.Surface.Info, density); var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            Owner.CheckSize(Owner._info, checked(Owner._bytes + Interlocked.Read(ref Owner._readingBytes) + Interlocked.Read(ref Owner._uploadedBytes) + 4 * bytes + Owner.TreeReservation(Owner._info))); _updating = true;
            try
            {
                var next = Owner._paint(info, painter); Check(); if (next.Length != bytes) throw new ArgumentException("Expected tightly packed BGRA pixels.");
                Owner._bytes += 2 * bytes - 2 * (Pixels?.LongLength ?? 0); Pixels = next; _width = info.PixelWidth; _height = info.PixelHeight; Bounds = bounds; RasterScale = density; _version++; Owner.Publish();
            }
            finally { _updating = false; }
        }
        public void SetValue(CompositionProperty<double> property, double value)
        { Check(); IndependentDoubleAnimation.ValidateValue(property, value); var index = Index(property); _group?.Cancel(false); _animations[index]?.Cancel(false); _baselines[index] = value; Owner.Publish(); }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request)
        { Check(); if (request is null) throw new ArgumentNullException(nameof(request)); var index = Index(request.Property); _group?.Cancel(false); _animations[index]?.Cancel(false); var a = new Animation(this, request, _baselines[index]); _animations[index] = a; Owner.Publish(); return a; }
        public IIndependentSpringAnimation StartSpring(IndependentSpringAnimation request)
        {
            Check(); var index = Index(request.Property); _group?.Cancel(false); _animations[index]?.Cancel(false);
            var handle = new SpringHandle(this, request, _baselines[index]); Owner.Publish(); return handle;
        }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup request)
        {
            Check(); if (request is null) throw new ArgumentNullException(nameof(request));
            if (_updating || _group is not null || _animations.Any(animation => animation is not null))
                throw new InvalidOperationException("A whole group requires an idle, completely owned layer.");
            var group = new Group(this, request);
            var previous = (double[])_baselines.Clone();
            try
            {
                foreach (var baseline in request.Baselines) _baselines[Index(baseline.Property)] = baseline.Value;
                foreach (var animation in group.Members) _animations[Index(animation.Property)] = animation;
                _group = group; Owner.Publish(); return group;
            }
            catch
            {
                group.Cancel(false); Array.Copy(previous, _baselines, previous.Length);
                throw;
            }
        }
        public void Dispose()
        {
            if (IsDisposed) return; if (Environment.CurrentManagedThreadId != Owner._ui) throw new InvalidOperationException("Layer belongs to its UI thread.");
            if (Owner._tree is { } tree)
            {
                var removed = new HashSet<int> { Id };
                foreach (var node in tree) if (removed.Contains(node.ParentId)) removed.Add(node.Layer.Id);
                Owner._tree = tree.Where(node => !removed.Contains(node.Layer.Id)).ToArray();
                foreach (var node in tree) if (node.Layer.Id != Id && removed.Contains(node.Layer.Id)) node.Layer.Dispose();
            }
            IsDisposed = true; _group?.Cancel(false); for (var i = 0; i < Slots; i++) _animations[i]?.Cancel(false);
            Owner._bytes -= 2 * (Pixels?.LongLength ?? 0); Pixels = null; Owner._layers.Remove(this); Owner.Publish();
        }
        internal sealed class Group : IIndependentCompositionAnimation
        {
            private readonly Layer _layer;
            internal readonly Animation[] Members;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            internal Group(Layer layer, IndependentCompositionAnimationGroup request)
            {
                _layer = layer; IsPaused = request.StartsPaused;
                var started = Stopwatch.GetTimestamp();
                Members = request.Animations.Select(curve => new Animation(layer, curve,
                    request.Baselines.Single(value => ReferenceEquals(value.Property, curve.Property)).Value,
                    started, request.StartsPaused, this)).ToArray();
            }
            internal void MemberFinished()
            {
                if (IsCanceled || IsCompleted || !Members.All(member => member.IsCompleted)) return;
                IsCompleted = true;
                try { Completed?.Invoke(this, EventArgs.Empty); }
                catch (Exception error) { _layer.LastCallbackError = error; }
                finally { Completed = null; }
            }
            public void Pause()
            {
                _layer.Check(); if (IsCanceled || IsPaused) return;
                var now = Stopwatch.GetTimestamp();
                foreach (var member in Members) member.PauseAt(now);
                IsPaused = true; _layer.Owner.Publish();
            }
            public void Resume()
            {
                _layer.Check(); if (IsCanceled || !IsPaused) return;
                var now = Stopwatch.GetTimestamp();
                foreach (var member in Members) member.ResumeAt(now);
                IsPaused = false; _layer.Owner.Publish();
            }
            internal void Cancel(bool publish)
            {
                if (IsCanceled) return; IsCanceled = true; IsPaused = false; Completed = null;
                foreach (var member in Members) member.Cancel(false);
                if (ReferenceEquals(_layer._group, this)) _layer._group = null;
                if (publish) _layer.Owner.Publish();
            }
            public void Dispose()
            {
                if (Environment.CurrentManagedThreadId != _layer.Owner._ui) throw new InvalidOperationException("Animation group belongs to the toolkit thread.");
                Cancel(true);
            }
        }
        internal sealed class Animation : IIndependentCompositionAnimation
        {
            private readonly Layer _layer; private readonly IndependentDoubleAnimation? _request; private readonly double _baseline;
            internal readonly IndependentSpringAnimation? Spring;
            private int _springSettled;
            internal bool SpringSettled => Volatile.Read(ref _springSettled) != 0;
            internal MicroSugar.Mxui.Animations.SpringMotionSample SpringState(double elapsed)
            {
                var spring = Spring!; var time = TimeSpan.FromSeconds(Math.Max(0, Math.Min(elapsed, Total))); var state = spring.Sample(time);
                if (spring.SettleAtTolerance && time >= spring.Delay && (SpringSettled ||
                    Math.Abs(state.Position - spring.To) <= spring.Parameters.PositionTolerance && Math.Abs(state.Velocity) <= spring.Parameters.VelocityTolerance))
                { Volatile.Write(ref _springSettled, 1); return new(spring.To, 0); }
                return state;
            }
            private readonly Group? _group;
            internal CompositionProperty<double> Property => Spring?.Property ?? _request!.Property;
            internal long Started = Stopwatch.GetTimestamp(); internal double Elapsed; internal int Version;
            internal double Total => Spring?.TotalDuration.TotalSeconds ??
                _request!.Delay.TotalSeconds + _request.Duration.TotalSeconds * _request.IterationCount * (_request.AutoReverse ? 2 : 1);
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            internal Animation(Layer layer, IndependentDoubleAnimation request, double baseline, long? started = null, bool paused = false, Group? group = null)
            { _layer = layer; _request = request; _baseline = baseline; Elapsed = request.InitialPosition.TotalSeconds; Started = started ?? Started; IsPaused = paused; _group = group; }
            internal Animation(Layer layer, IndependentSpringAnimation request, double baseline, long started, bool paused)
            { _layer = layer; Spring = request; _baseline = baseline; Started = started; IsPaused = paused; }
            internal double Value(double elapsed)
            {
                if (Spring is { } spring) { var position = SpringState(elapsed).Position; return spring.Property == CompositionVisual.OpacityProperty ? Math.Max(0, Math.Min(1, position)) : position; }
                var _request = this._request!;
                if (elapsed < _request.Delay.TotalSeconds) return _request.From;
                if (elapsed >= Total) return _request.HoldFinalValue ? _request.AutoReverse ? _request.From : _request.To : _baseline;
                var segment = (elapsed - _request.Delay.TotalSeconds) / _request.Duration.TotalSeconds; var t = segment - Math.Floor(segment);
                if (_request.AutoReverse && (long)Math.Floor(segment) % 2 != 0) t = 1 - t;
                return _request.ValueAt(t);
            }
            internal void Finish(int version)
            {
                if (version != Version || IsCompleted || IsCanceled || IsPaused && (_group is null || Elapsed < Total) || _layer.IsDisposed) return; IsCompleted = true;
                try { Completed?.Invoke(this, EventArgs.Empty); } catch (Exception error) { _layer.LastCallbackError = error; } finally { Completed = null; }
                _group?.MemberFinished();
            }
            internal void PauseAt(long now)
            { if (IsCanceled || IsPaused) return; Elapsed += (double)(now - Started) / Stopwatch.Frequency; IsPaused = true; Version++; }
            internal void ResumeAt(long now)
            { if (IsCanceled || !IsPaused) return; Started = now; IsPaused = false; Version++; }
            public void Pause()
            {
                _layer.Check(); if (IsCanceled || IsCompleted || IsPaused) return;
                Elapsed += (double)(Stopwatch.GetTimestamp() - Started) / Stopwatch.Frequency;
                if (Elapsed >= Total) { Finish(Version); return; }
                IsPaused = true; Version++; _layer.Owner.Publish();
            }
            public void Resume() { _layer.Check(); if (IsCanceled || IsCompleted || !IsPaused) return; Started = Stopwatch.GetTimestamp(); IsPaused = false; Version++; _layer.Owner.Publish(); }
            internal void Cancel(bool publish)
            { if (IsCanceled) return; IsCanceled = true; IsPaused = false; Version++; Completed = null; _layer._animations[Index(Property)] = null; if (publish) _layer.Owner.Publish(); }
            public void Dispose() { if (Environment.CurrentManagedThreadId != _layer.Owner._ui) throw new InvalidOperationException("Animation belongs to the toolkit thread."); Cancel(true); }
        }
        private sealed class SpringHandle : IIndependentSpringStateAnimation
        {
            private readonly Layer _layer;
            private readonly double _baseline;
            private Animation _current;
            public bool IsCompleted => _current.IsCompleted;
            public bool IsCanceled => _current.IsCanceled;
            public bool IsPaused => _current.IsPaused;
            public MicroSugar.Mxui.Animations.SpringMotionSample CurrentState
            {
                get
                {
                    _layer.Check(); if (IsCanceled) throw new ObjectDisposedException(nameof(IIndependentSpringAnimation));
                    var current = _current;
                    var elapsed = current.Elapsed + (current.IsPaused ? 0 : (double)(Stopwatch.GetTimestamp() - current.Started) / Stopwatch.Frequency);
                    return current.SpringState(elapsed);
                }
            }
            public TimeSpan RemainingDelay
            {
                get
                {
                    _layer.Check(); if (IsCanceled) throw new ObjectDisposedException(nameof(IIndependentSpringAnimation));
                    var current = _current;
                    var elapsed = current.Elapsed + (current.IsPaused ? 0 : (double)(Stopwatch.GetTimestamp() - current.Started) / Stopwatch.Frequency);
                    return TimeSpan.FromSeconds(Math.Max(0, current.Spring!.Delay.TotalSeconds - elapsed));
                }
            }
            public event EventHandler? Completed;
            internal SpringHandle(Layer layer, IndependentSpringAnimation request, double baseline)
            { _layer = layer; _baseline = baseline; _current = Install(request, Stopwatch.GetTimestamp(), false); }
            private Animation Install(IndependentSpringAnimation request, long started, bool paused)
            {
                var animation = new Animation(_layer, request, _baseline, started, paused);
                animation.Completed += Finished;
                _layer._animations[Index(request.Property)] = animation; return animation;
            }
            private void Finished(object? sender, EventArgs args) { if (ReferenceEquals(sender, _current)) Completed?.Invoke(this, args); }
            public void Retarget(double target)
            {
                _layer.Check(); if (IsCanceled) throw new ObjectDisposedException(nameof(IIndependentSpringAnimation));
                var now = Stopwatch.GetTimestamp(); var old = _current; var request = old.Spring!;
                var elapsed = old.Elapsed + (old.IsPaused ? 0 : (double)(now - old.Started) / Stopwatch.Frequency);
                var state = old.SpringState(elapsed);
                var replacement = new IndependentSpringAnimation(request.Property, state.Position, target, request.Parameters, state.Velocity, request.Delay, request.SettleAtTolerance);
                var paused = old.IsPaused;
                old.Cancel(false); _current = Install(replacement, now, paused); _layer.Owner.Publish();
            }
            public void Pause() => _current.Pause();
            public void Resume() => _current.Resume();
            public void Dispose() { _current.Dispose(); Completed = null; }
        }
        private sealed class ScrollHandle(Layer layer, IndependentScrollAnimation request) : IIndependentScrollAnimation
        {
            internal ScrollState State { get; private set; } = new(request, Stopwatch.GetTimestamp(), 1);
            private bool _disposed;
            public bool IsDisposed => _disposed || layer.IsDisposed;
            public bool TryGetPresentation(out IndependentScrollPresentation presentation)
            {
                layer.Check();
                var shown = Volatile.Read(ref layer.Owner._presentedScrolls).FirstOrDefault(value => value.Id == layer.Id);
                if (!IsDisposed && shown is not null && shown.State.Generation == layer.Generation)
                { presentation = shown.State; return true; }
                presentation = default; return false;
            }
            public void UpdateWindow(IndependentScrollAnimation next, Action<IDrawingContext> painter)
            {
                layer.Check(); if (IsDisposed) throw new ObjectDisposedException(nameof(IIndependentScrollAnimation));
                if (next is null) throw new ArgumentNullException(nameof(next));
                if (painter is null) throw new ArgumentNullException(nameof(painter));
                if (!TryGetPresentation(out var shown) || shown.WindowVersion != State.Version || !shown.Sample.NeedsContent ||
                    !next.From.Equals(shown.Sample.Offset) || !next.Velocity.Equals(shown.Sample.Velocity) || next.Window.Equals(State.Request.Window))
                    throw new InvalidOperationException("A window handoff must continue the last submitted, blocked offset and velocity into a new prepared window.");
                var previous = State;
                try
                {
                    IndependentCompositionContentTransaction.Run(new[] { new IndependentCompositionContentUpdate(layer, painter) }, _ => layer,
                        (target, update) => target.PrepareContent(update, new Rect(0, 0, next.Window.Width, next.Window.Height)), action =>
                        { action(); State = new(next, Stopwatch.GetTimestamp(), checked(previous.Version + 1)); layer.Owner.Publish(); }, layer.Owner.Dispose);
                }
                catch { State = previous; throw; }
            }
            public void Dispose()
            {
                if (Environment.CurrentManagedThreadId != layer.Owner._ui) throw new InvalidOperationException("Scroll ownership belongs to the UI thread.");
                if (_disposed) return; _disposed = true;
                if (ReferenceEquals(layer._scroll, this)) layer._scroll = null;
                if (!layer.IsDisposed && !layer.Owner._disposed) layer.Owner.Publish();
            }
        }
    }
}
