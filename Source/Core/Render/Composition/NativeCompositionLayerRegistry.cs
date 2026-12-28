using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>All native layer entry points on the same host must use the same registry, including
/// direct/unmanaged calls and alternative independent/UI-thread features.</summary>
public interface INativeCompositionLayerRegistryProvider
{
    NativeCompositionLayerRegistry NativeLayers { get; }
}

/// <summary>UI-thread native ownership boundary. Arbitrary native insertion is not supported:
/// one managed reservation excludes ALL other native layers. Unmanaged publication revokes
/// the reservation before creating pixels; its caller's layers are never disposed by the registry.</summary>
public sealed class NativeCompositionLayerRegistry
{
    private static readonly ConditionalWeakTable<IRenderSurfaceHost, NativeCompositionLayerRegistry> Hosts = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly List<TrackedLayer> _layers = new();
    private NativeCompositionLayerReservation? _reservation, _permit;
    private bool _hiddenPermit;
    private int _publishing;
    public NativeCompositionLayerRegistry() { }
    public static NativeCompositionLayerRegistry ForHost(IRenderSurfaceHost host)
    {
        if (host is null) throw new ArgumentNullException(nameof(host));
        return Hosts.GetValue(host, key =>
        {
            var registry = new NativeCompositionLayerRegistry();
            key.StateChanged += (_, _) =>
            { registry._reservation?.HostChanged(key.Surface.IsAvailable && key.IsVisible); registry.Prune(); };
            return registry;
        });
    }
    internal void CheckThread()
    { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Native layer coordination belongs to its UI thread."); }
    private void Prune() { CheckThread(); _layers.RemoveAll(layer => layer.Inner.IsDisposed); }
    public int ActiveLayerCount { get { Prune(); return _layers.Count; } }
    internal IIndependentCompositionLayer Resolve(IIndependentCompositionLayer layer)
    {
        Prune();
        return layer is TrackedLayer tracked && _layers.Contains(tracked) ? tracked.Inner :
            throw new ArgumentException("The layer does not belong to this native host.", nameof(layer));
    }
    public bool TryReserve(out NativeCompositionLayerReservation? reservation, out string reason)
        => TryReserveCore(false, out reservation, out reason);
    public bool TryReserveTree(out NativeCompositionLayerReservation? reservation, out string reason)
        => TryReserveCore(true, out reservation, out reason);
    private bool TryReserveCore(bool tree, out NativeCompositionLayerReservation? reservation, out string reason)
    {
        Prune(); reservation = null;
        if (_publishing != 0 || _permit is not null || _reservation is not null || _layers.Count != 0)
        { reason = "Native layers or a publication already own this host; keep the complete group shared."; return false; }
        reservation = _reservation = new(this, tree); reason = "An exclusive native decoration slot was reserved."; return true;
    }
    /// <summary>Backend implementers wrap their WHOLE create operation, before native allocation or
    /// painter invocation. The returned layer is tracked until the underlying layer really ends.</summary>
    public IIndependentCompositionLayer Publish(Func<IIndependentCompositionLayer> create)
    { if (create is null) throw new ArgumentNullException(nameof(create)); return PublishCore(_ => create(), false); }
    /// <summary>Participating backends apply initialHidden BEFORE uploading/presenting any pixels.
    /// The flag is consumed before invoking the painter; nested raw publishers do not inherit it.</summary>
    public IIndependentCompositionLayer Publish(Func<bool, IIndependentCompositionLayer> create)
        => PublishCore(create, true);
    private IIndependentCompositionLayer PublishCore(Func<bool, IIndependentCompositionLayer> create, bool supportsHidden)
    {
        CheckThread(); if (create is null) throw new ArgumentNullException(nameof(create));
        var permit = _permit; _permit = null; // Consume before calling arbitrary painter/backend code.
        var hidden = _hiddenPermit; _hiddenPermit = false;
        _publishing++;
        try
        {
            if (permit is null) _reservation?.Revoke("A direct native publisher needs the host's layer slot.");
            else if (permit.IsDisposed || !ReferenceEquals(_reservation, permit)) throw new ObjectDisposedException(nameof(NativeCompositionLayerReservation));
            Prune(); if (_layers.Count + _publishing > 16) throw new InvalidOperationException("Host native layer budget exceeded.");
            if (_layers.Any(layer => layer.Reservation is { IsDisposed: true }))
                throw new InvalidOperationException("A retired managed native layer could not be released; its slot cannot be reused.");
            if (hidden && !supportsHidden) throw new NotSupportedException("The backend cannot publish initially hidden snapshot pixels.");
            var layer = create(hidden) ?? throw new InvalidOperationException("A native publisher returned no layer.");
            TrackedLayer tracked = layer is IIndependentCompositionRasterizationLayer raster ? new RasterTrackedLayer(this, raster, permit) : layer is IIndependentCompositionMutableContentLayer mutable
                ? new MutableTrackedLayer(this, mutable, permit) : new TrackedLayer(this, layer, permit);
            _layers.Add(tracked);
            if (permit is not null && permit.IsDisposed)
            { tracked.Dispose(); throw new InvalidOperationException("The native slot changed during publication."); }
            return tracked;
        }
        finally { _publishing--; }
    }
    internal IIndependentCompositionLayer PublishReserved(NativeCompositionLayerReservation reservation, Func<IIndependentCompositionLayer> create, bool hidden = false)
    {
        CheckThread();
        if (reservation.IsDisposed || !ReferenceEquals(_reservation, reservation)) throw new ObjectDisposedException(nameof(NativeCompositionLayerReservation));
        if (_permit is not null || _publishing != 0) throw new InvalidOperationException("A native publication cannot reenter its reserved slot.");
        Prune(); if (_layers.Count != 0 && (!reservation.IsTree || _layers.Any(layer => !ReferenceEquals(layer.Reservation, reservation))))
            throw new InvalidOperationException("The reservation cannot publish into another native owner's tree.");
        _permit = reservation;
        _hiddenPermit = hidden;
        try
        {
            var layer = create() ?? throw new InvalidOperationException("A native publisher returned no layer.");
            // A provider that forgot Publish must not be trusted with exclusive ownership.
            if (_permit is not null)
            { var unknown = new TrackedLayer(this, layer, reservation); _layers.Add(unknown); unknown.Dispose(); throw new InvalidOperationException("The backend did not register its native publication."); }
            return layer;
        }
        finally { _permit = null; _hiddenPermit = false; }
    }
    internal void Release(NativeCompositionLayerReservation reservation)
    {
        CheckThread(); if (ReferenceEquals(_reservation, reservation)) _reservation = null;
        if (!reservation.IsTree) return;
        List<Exception>? failures = null;
        foreach (var layer in _layers.Where(layer => ReferenceEquals(layer.Reservation, reservation)).ToArray())
            try { layer.Dispose(); } catch (Exception error) { (failures ??= new()).Add(error); }
        if (failures is not null) throw new AggregateException("Native tree release failed.", failures);
    }
    private class TrackedLayer(NativeCompositionLayerRegistry owner, IIndependentCompositionLayer inner,
        NativeCompositionLayerReservation? reservation) : IIndependentCompositionTransactionLayer, IIndependentCompositionVisibilityLayer, IIndependentCompositionGroupLayer, IIndependentCompositionPresentationLayer, IIndependentCompositionSpringLayer, IIndependentCompositionContentVersionLayer, IIndependentCompositionPresentedProjectionCapabilities
    {
        internal IIndependentCompositionLayer Inner { get; } = inner;
        internal NativeCompositionLayerReservation? Reservation { get; } = reservation;
        private bool _released;
        public bool IsDisposed => _released || Inner.IsDisposed;
        public long Generation => Inner.Generation;
        public Rect Bounds => Inner.Bounds;
        public long ContentVersion => (Inner as IIndependentCompositionContentVersionLayer)?.ContentVersion ?? 0;
        public Exception? LastCallbackError => Inner.LastCallbackError;
        public bool SupportsPresentedTransforms => Inner is IIndependentCompositionPresentedInputCapabilities { SupportsPresentedTransforms: true };
        public bool SupportsPresentedProjections => Inner is IIndependentCompositionPresentedProjectionCapabilities { SupportsPresentedProjections: true };
        public bool TryGetPresentation(out IndependentCompositionPresentation presentation)
        {
            Check(); if (Inner is IIndependentCompositionPresentationLayer source) return source.TryGetPresentation(out presentation);
            presentation = default; return false;
        }
        public void InOneCommit(Action action) { Check(); Inner.InOneCommit(action); }
        public bool ConfirmsVisibility => Inner is IIndependentCompositionVisibilityLayer { ConfirmsVisibility: true };
        public bool IsShown { get { Check(); return (Inner as IIndependentCompositionVisibilityLayer)?.IsShown ?? true; } }
        public void MarkSharedFrame() { Check(); (Inner as IIndependentCompositionVisibilityLayer)?.MarkSharedFrame(); }
        public long LastWrite { get { Check(); return (Inner as IIndependentCompositionVisibilityLayer)?.LastWrite ?? 0; } }
        public bool IsOnScreen(long write) { Check(); return (Inner as IIndependentCompositionVisibilityLayer)?.IsOnScreen(write) ?? true; }
        protected void Check() { owner.CheckThread(); if (IsDisposed) throw new ObjectDisposedException(nameof(IIndependentCompositionLayer)); }
        public void Update(Rect bounds, Action<IDrawingContext> painter) { Check(); Inner.Update(bounds, painter); }
        public void SetValue(CompositionProperty<double> property, double value) { Check(); Inner.SetValue(property, value); }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation) { Check(); return Inner.StartAnimation(animation); }
        public IIndependentSpringAnimation StartSpring(IndependentSpringAnimation request)
        { Check(); return (Inner as IIndependentCompositionSpringLayer ?? throw new NotSupportedException("This registered layer has no exact spring consumer.")).StartSpring(request); }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
        {
            Check();
            return (Inner as IIndependentCompositionGroupLayer ?? throw new NotSupportedException("The registered layer has no atomic group operation.")).StartAnimationGroup(group);
        }
        public void Dispose()
        {
            owner.CheckThread(); if (_released) return; _released = true;
            try { Inner.Dispose(); } finally { owner.Prune(); }
            // A failed cleanup with still-live native pixels remains accounted for and blocks reuse.
        }
    }
    private class MutableTrackedLayer(NativeCompositionLayerRegistry owner, IIndependentCompositionMutableContentLayer inner,
        NativeCompositionLayerReservation? reservation) : TrackedLayer(owner, inner, reservation), IIndependentCompositionMutableContentLayer
    {
        public void UpdateContent(Action<IDrawingContext> painter)
        {
            Check();
            inner.UpdateContent(painter);
        }
    }
    private sealed class RasterTrackedLayer(NativeCompositionLayerRegistry owner, IIndependentCompositionRasterizationLayer inner,
        NativeCompositionLayerReservation? reservation) : MutableTrackedLayer(owner, inner, reservation), IIndependentCompositionRasterizationLayer
    {
        public Point RasterScale { get { Check(); return ((IIndependentCompositionRasterizationLayer)Inner).RasterScale; } }
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) { Check(); ((IIndependentCompositionRasterizationLayer)Inner).RasterizeContent(scale, painter); }
    }
}

public sealed class NativeCompositionLayerReservation : IDisposable
{
    private readonly NativeCompositionLayerRegistry _owner;
    public bool IsDisposed { get; private set; }
    public string? RevocationReason { get; private set; }
    public Exception? LastError { get; private set; }
    public event EventHandler? Revoked;
    internal bool IsTree { get; }
    internal NativeCompositionLayerReservation(NativeCompositionLayerRegistry owner, bool tree = false) { _owner = owner; IsTree = tree; }
    /// <summary>Call a participating backend's normal CreateLayer; its registry.Publish consumes
    /// the one-shot permit BEFORE invoking the painter. No ambient permit leaks into application code.</summary>
    public IIndependentCompositionLayer Publish(Func<IIndependentCompositionLayer> create)
    { if (create is null) throw new ArgumentNullException(nameof(create)); return _owner.PublishReserved(this, create); }
    /// <summary>Requires a backend using the initialHidden-aware Publish overload. The caller
    /// must keep opacity hidden until its shared surface has presented the removal frame.</summary>
    public IIndependentCompositionLayer PublishHidden(Func<IIndependentCompositionLayer> create)
    { if (create is null) throw new ArgumentNullException(nameof(create)); return _owner.PublishReserved(this, create, true); }
    /// <summary>Set by a framework owner that has withdrawn its playback and only keeps the last pixels until the shared
    /// surface has painted the content again. It survives a resize, never the loss of the surface.</summary>
    internal bool IsRetiring { get; set; }
    /// <summary>Host changes while retiring. After a resize the shared surface needs longer to appear.</summary>
    internal int SurfaceChanges { get; private set; }
    internal void HostChanged(bool usable)
    {
        const string reason = "The native host state changed.";
        if (IsDisposed) return;
        if (usable && IsRetiring) { SurfaceChanges++; return; }
        if (!usable || Revoked is not { } handlers) { Revoke(reason); return; }
        RevocationReason = reason;
        foreach (EventHandler handler in handlers.GetInvocationList())
            try { handler(this, EventArgs.Empty); }
            catch (Exception error) { LastError = LastError is null ? error : new AggregateException(LastError, error); }
        if (IsRetiring) SurfaceChanges++; else Revoke(reason);
    }
    internal void Revoke(string reason)
    {
        if (IsDisposed) return; RevocationReason = reason;
        var handlers = Revoked;
        try { Dispose(); } catch (Exception error) { LastError = error; }
        if (handlers is not null)
            foreach (EventHandler handler in handlers.GetInvocationList())
                try { handler(this, EventArgs.Empty); }
                catch (Exception error) { LastError = LastError is null ? error : new AggregateException(LastError, error); }
    }
    public void Dispose()
    {
        _owner.CheckThread(); if (IsDisposed) return; IsDisposed = true; Revoked = null;
        try { _owner.Release(this); } catch (Exception error) { LastError = error; throw; }
    }
}
