using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui;

/// <summary>All specified dimensions must match. Width intervals are [minWidth,maxWidth);
/// an unobserved width cannot match a width condition.</summary>
public readonly struct AdaptiveCondition
{
    public AdaptiveCondition(AdaptivePlatform? platform = null, AdaptiveIdiom? idiom = null,
        AdaptiveInteraction? interaction = null, double? minWidth = null, double? maxWidth = null)
    {
        if (platform is { } p && (p <= AdaptivePlatform.Unknown || p > AdaptivePlatform.HarmonyOS)) throw new ArgumentOutOfRangeException(nameof(platform));
        if (idiom is { } i && (i <= AdaptiveIdiom.Unknown || i > AdaptiveIdiom.TV)) throw new ArgumentOutOfRangeException(nameof(idiom));
        if (interaction is { } t && (t <= AdaptiveInteraction.Unknown || t > AdaptiveInteraction.Touch)) throw new ArgumentOutOfRangeException(nameof(interaction));
        if (minWidth is { } min && (!Adaptive.Finite(min) || min < 0)) throw new ArgumentOutOfRangeException(nameof(minWidth));
        if (maxWidth is { } max && (!Adaptive.Finite(max) || max <= 0 || minWidth >= max)) throw new ArgumentOutOfRangeException(nameof(maxWidth));
        Platform = platform; Idiom = idiom; Interaction = interaction; MinWidth = minWidth; MaxWidth = maxWidth;
    }
    public AdaptivePlatform? Platform { get; }
    public AdaptiveIdiom? Idiom { get; }
    public AdaptiveInteraction? Interaction { get; }
    public double? MinWidth { get; }
    public double? MaxWidth { get; }
    public bool Matches(AdaptiveEnvironmentSnapshot environment, double? viewportWidth = null)
        => (Platform is null || Platform == environment.Platform) && (Idiom is null || Idiom == environment.Idiom) &&
           (Interaction is null || Interaction == environment.Interaction) &&
           (MinWidth is null && MaxWidth is null || viewportWidth is { } width && Adaptive.Finite(width) && width >= 0 &&
               (MinWidth is null || width >= MinWidth) && (MaxWidth is null || width < MaxWidth));
}

/// <summary>A lazy branch. Factories run only when this branch becomes selected;
/// returned values/resources are borrowed, while returned value-source subscriptions are owned.</summary>
public sealed class AdaptiveCase<T>
{
    private readonly Func<T>? _create;
    private readonly IBindableValueFactory? _factory;
    public AdaptiveCase(AdaptiveCondition condition, Func<T> create)
    { Condition = condition; _create = create ?? throw new ArgumentNullException(nameof(create)); }
    public AdaptiveCase(AdaptiveCondition condition, IBindableValueFactory factory)
    { Condition = condition; _factory = factory ?? throw new ArgumentNullException(nameof(factory)); }
    public AdaptiveCondition Condition { get; }
    internal object? Create(BindableObject target, BindableProperty property)
        => _factory is null ? _create!() : _factory.Evaluate(target, property);
}

/// <summary>First matching case wins, otherwise Default. A declaration creates one
/// independently owned live expression per target without runtime member reflection.
/// A failed branch withdraws its contribution and may retry on the next input notification
/// or a fresh subscription; failures never install a software/render fallback.</summary>
public sealed class AdaptiveValue<T> : IBindableValueDeclaration
{
    private readonly AdaptiveCase<T> _default;
    private readonly AdaptiveCase<T>[] _cases;
    public AdaptiveValue(Func<T> defaultFactory, params AdaptiveCase<T>[] cases)
        : this(new AdaptiveCase<T>(default, defaultFactory), cases) { }
    public AdaptiveValue(IBindableValueFactory defaultFactory, params AdaptiveCase<T>[] cases)
        : this(new AdaptiveCase<T>(default, defaultFactory), cases) { }
    private AdaptiveValue(AdaptiveCase<T> defaultCase, AdaptiveCase<T>[] cases)
    {
        if (cases is null) throw new ArgumentNullException(nameof(cases));
        if (cases.Any(value => value is null)) throw new ArgumentException("Adaptive cases cannot contain null.", nameof(cases));
        _default = defaultCase; _cases = (AdaptiveCase<T>[])cases.Clone();
        foreach (var branch in _cases)
        {
            var condition = branch.Condition;
            _usesEnvironment |= condition.Platform is not null || condition.Idiom is not null || condition.Interaction is not null;
            _usesWidth |= condition.MinWidth is not null || condition.MaxWidth is not null;
        }
    }
    // A width-only declaration ({OnWidth}) never reads or observes the platform/idiom/interaction environment:
    // each lease re-reads its inputs on every ancestry change, and those inherited reads dominated wide pages.
    private readonly bool _usesEnvironment, _usesWidth;
    private int Select(AdaptiveEnvironmentSnapshot environment, double? width)
    {
        for (var i = 0; i < _cases.Length; i++)
            if (_cases[i].Condition.Matches(environment, width)) return i;
        return -1;
    }
    public object Evaluate(BindableObject target, BindableProperty property)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (Adaptive.IsInput(property)) throw new ArgumentException("A conditional value cannot set its own adaptive selection inputs.", nameof(property));
        return new Stream(this, target, property);
    }
    private sealed class Stream(AdaptiveValue<T> declaration, BindableObject target, BindableProperty property) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            if (publish is null) throw new ArgumentNullException(nameof(publish));
            var lease = new Lease(declaration, target, property, publish);
            try { lease.Start(); return lease; } catch { lease.Dispose(); throw; }
        }
    }
    private sealed class Lease(AdaptiveValue<T> declaration, BindableObject target, BindableProperty property,
        Action<bool, object?> publish) : IDisposable
    {
        private readonly BindableObject _target = target;
        private readonly BindableProperty _property = property;
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private readonly IMxuiDispatcher? _dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        private readonly List<IDisposable> _ancestors = new();
        private IAdaptiveEnvironment? _environment;
        private IDisposable? _environmentLease;
        private Node? _child;
        private bool _disposed, _refreshing, _refreshAgain, _published;
        private int _selected = -2, _generation;
        private bool Dead => _target is IDrawingElement { IsDisposed: true } or MxObject { IsDisposed: true };
        private bool NeedsDispatch => _dispatcher?.IsInvokeRequired ?? Thread.CurrentThread.ManagedThreadId != _thread;
        internal void Start()
        {
            if (Dead) throw new ObjectDisposedException(nameof(target));
            _target.BindableValueWriteCompleted += Written;
            if (_target is IDrawingElement drawing) { drawing.AncestryChanged += AncestryChanged; drawing.Disposed += Disposed; }
            if (_target is MxObject native) native.Disposed += Disposed;
            RewireNative(); Refresh();
        }
        private void Written(BindableProperty changed) { if (Adaptive.IsInput(changed)) Refresh(); }
        private void Disposed(object? sender, EventArgs args) => Dispose();
        private void AncestryChanged(object? sender, EventArgs args) { RewireNative(); Refresh(); }
        private void RewireNative()
        {
            if (_disposed) return;
            foreach (var lease in _ancestors) lease.Dispose();
            _ancestors.Clear();
            if (_target is not MxObject first) return; // Drawing elements observe ancestry through AncestryChanged.
            var nodes = new List<MxObject>();
            for (var node = first; node is not null && !Visited(nodes, node); node = node.Parent as MxObject)
            {
                nodes.Add(node);
                _ancestors.Add(new WeakPropertySubscription<Lease>(node, this, static (owner, _, args) =>
                { if (Adaptive.IsInput(args.PropertyName)) owner.Refresh(); }));
                _ancestors.Add(new WeakEventSubscription<MxObject, Lease>(node, this,
                    static (source, handler) => source.ParentChanged += handler,
                    static (source, handler) => source.ParentChanged -= handler,
                    static (owner, _, _) => { owner.RewireNative(); owner.Refresh(); }));
            }
        }
        private static bool Visited(List<MxObject> nodes, MxObject node)
        {
            foreach (var item in nodes) if (ReferenceEquals(item, node)) return true;
            return false;
        }
        private void Refresh()
        {
            if (_disposed) return;
            if (NeedsDispatch)
            {
                var weak = new WeakReference<Lease>(this);
                Action update = () => { if (weak.TryGetTarget(out var owner)) owner.Refresh(); };
                Post(update);
                return;
            }
            if (Dead) { Dispose(); return; }
            if (_refreshing) { _refreshAgain = true; return; }
            _refreshing = true;
            try
            {
                var remaining = 32;
                do
                {
                    if (--remaining < 0) throw new InvalidOperationException("Adaptive condition changes did not converge after 32 updates.");
                    _refreshAgain = false;
                    var snapshot = default(AdaptiveEnvironmentSnapshot);
                    if (declaration._usesEnvironment)
                    {
                        var source = Adaptive.Source(_target);
                        if (!ReferenceEquals(source, _environment))
                        {
                            _environmentLease?.Dispose(); _environment = source;
                            _environmentLease = new WeakEventSubscription<IAdaptiveEnvironment, Lease>(source, this,
                                static (environment, handler) => environment.Changed += handler,
                                static (environment, handler) => environment.Changed -= handler,
                                static (owner, _, _) => owner.Refresh());
                        }
                        snapshot = Adaptive.Resolve(_target);
                    }
                    var width = declaration._usesWidth ? Adaptive.GetViewportWidth(_target) : null;
                    var selected = declaration.Select(snapshot, width);
                    if (selected == _selected) continue;
                    _selected = selected; _generation++; _published = false;
                    var previous = _child; _child = null; previous?.Dispose();
                    var node = _child = new Node(this, _generation, 0);
                    try
                    {
                        node.Start((selected < 0 ? declaration._default : declaration._cases[selected]).Create(_target, _property));
                        if (!_published && !_disposed) Publish(false, null, _generation);
                    }
                    catch { _selected = -2; _child = null; node.Dispose(); Publish(false, null, _generation); throw; }
                } while (_refreshAgain && !_disposed);
            }
            finally { _refreshing = false; }
        }
        private void Post(Action action)
        {
            if (_dispatcher is not null) _dispatcher.Invoke(action);
            else if (_context is not null) _context.Post(static state => ((Action)state!)(), action);
            else throw new InvalidOperationException("Adaptive updates require their UI thread or a UI dispatcher.");
        }
        private void Publish(bool hasValue, object? value, int generation)
        {
            if (_disposed || generation != _generation || Dead) return;
            if (hasValue && !(value is T || value is null && default(T) is null))
                throw new ArgumentException($"Adaptive branch value does not match {typeof(T)}.");
            _published = true; publish(hasValue, value);
        }
        private sealed class Node(Lease owner, int generation, int depth) : IDisposable
        {
            private IDisposable? _subscription;
            private Node? _nested;
            private bool _disposed;
            private int _valueVersion;
            private bool Current => !_disposed && !owner._disposed && generation == owner._generation;
            internal void Start(object? value)
            {
                if (!Current) return;
                if (depth >= 32) throw new InvalidOperationException("Adaptive value sources contain a cycle or exceed 32 nested factories.");
                if (value is IBindableValueFactory factory) { Set(true, factory.Evaluate(owner._target, owner._property)); return; }
                if (value is BindingBase) throw new InvalidOperationException("Adaptive branches must return values or IBindableValueSource, not BindingBase.");
                if (value is IBindableValueSource source)
                {
                    var weak = new WeakReference<Node>(this);
                    var subscription = source.Subscribe((hasValue, item) =>
                    { if (weak.TryGetTarget(out var node)) node.Set(hasValue, item); })
                        ?? throw new InvalidOperationException("A value source must return a subscription lease.");
                    if (Current) _subscription = subscription; else subscription.Dispose();
                }
                else owner.Publish(true, value, generation);
            }
            private void Set(bool hasValue, object? value)
            {
                if (!Current) return;
                if (owner.NeedsDispatch)
                {
                    var weak = new WeakReference<Node>(this);
                    owner.Post(() => { if (weak.TryGetTarget(out var node)) node.Set(hasValue, value); });
                    return;
                }
                var version = ++_valueVersion;
                var previous = _nested; _nested = null; previous?.Dispose();
                if (!Current || version != _valueVersion) return;
                if (!hasValue) { owner.Publish(false, null, generation); return; }
                var node = _nested = new Node(owner, generation, depth + 1);
                try { node.Start(value); } catch { node.Dispose(); throw; }
            }
            public void Dispose()
            {
                if (_disposed) return; _disposed = true;
                try { _subscription?.Dispose(); } finally { _subscription = null; _nested?.Dispose(); _nested = null; }
            }
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true; _generation++;
            _target.BindableValueWriteCompleted -= Written;
            if (_target is IDrawingElement drawing) { drawing.AncestryChanged -= AncestryChanged; drawing.Disposed -= Disposed; }
            if (_target is MxObject native) native.Disposed -= Disposed;
            try { _child?.Dispose(); }
            finally
            {
                _child = null;
                try { _environmentLease?.Dispose(); }
                finally { _environmentLease = null; _environment = null; foreach (var lease in _ancestors) lease.Dispose(); _ancestors.Clear(); }
            }
        }
    }
}
