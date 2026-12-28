using System.Diagnostics;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HotReload;

/// <summary>Explicit, UI-thread registrations. Does not select or replace a rendering backend.</summary>
public sealed class HotReloadService : IDisposable
{
    private readonly IMxuiDispatcher _dispatcher;
    private readonly HotReloadOptions _options;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _serial = new(1, 1);
    private readonly List<Target> _targets = [];
    private readonly List<SceneLease> _scenes = [];
    private readonly ConditionalWeakTable<IDrawingElement, HotReloadState.Initial> _initial = new();
    private readonly object _changesGate = new();
    private readonly HashSet<string> _pendingAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private bool _pendingUnknown;
    private int _notificationVersion, _appliedNotificationVersion, _notificationRunning;
    private bool _disposed;
    public bool IsRuntimeUpdateSupported => MetadataUpdater.IsSupported;
    public event EventHandler<HotReloadResult>? Reloaded;

    public HotReloadService(IMxuiDispatcher dispatcher, HotReloadOptions? options = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _options = options ?? new();
        if (_options.MaximumTreeElements < 1 || _options.MaximumPreservedTextLength < 0 ||
            _options.Debounce < TimeSpan.Zero || _options.Debounce > TimeSpan.FromSeconds(5))
            throw new ArgumentOutOfRangeException(nameof(options));
        CheckThread();
        HotReloadMetadataUpdateHandler.Add(this);
    }

    /// <summary>Borrow a scene. Dispose the returned lease when its window is retired.</summary>
    public IDisposable TrackScene(DrawingScene scene)
    {
        CheckThread(); ArgumentNullException.ThrowIfNull(scene);
        if (scene.IsDisposed) throw new ObjectDisposedException(nameof(scene));
        if (_scenes.Any(item => ReferenceEquals(item.Scene, scene))) throw new InvalidOperationException("Scene already tracked.");
        Remember(scene);
        var lease = new SceneLease(this, scene); _scenes.Add(lease); return lease.Retain();
    }

    internal IDisposable TrackSharedScene(DrawingScene scene)
    {
        CheckThread();
        if (scene.IsDisposed) throw new ObjectDisposedException(nameof(scene));
        var lease = _scenes.FirstOrDefault(item => ReferenceEquals(item.Scene, scene));
        if (lease is null) { Remember(scene); lease = new SceneLease(this, scene); _scenes.Add(lease); }
        return lease.Retain();
    }
    /// <summary>Own the host's current and future whole content trees. Factories must return fresh detached trees.
    /// A custom disposer may be supplied for borrowed descendants. Unregistering leaves the live content attached.</summary>
    public IDisposable RegisterView(string key, DrawingDecorator host, Func<IDrawingElement> create,
        Action<IDrawingElement>? dispose = null)
    {
        CheckThread(); ArgumentNullException.ThrowIfNull(host); ArgumentNullException.ThrowIfNull(create);
        if (host.IsDisposed) throw new ObjectDisposedException(nameof(host));
        ValidateKey(key);
        if (host.Child is null) host.Child = create();
        Remember(host);
        return Register(key, _ =>
        {
            if (host.IsDisposed) return false;
            var old = host.Child;
            var oldNodes = old is null ? [] : HotReloadTree.Read(old, _options.MaximumTreeElements);
            var previous = new HashSet<IDrawingElement>(oldNodes.Select(item => item.Element), ReferenceEqualityComparer.Instance);
            IDrawingElement candidate;
            using (RenderPerformanceDiagnostics.Begin("HotReload.View.Create", key))
                candidate = create() ?? throw new InvalidOperationException("View factory returned null.");
            // Never dispose an accidentally returned live/borrowed tree.
            if (candidate.IsDisposed || candidate is IDrawingRoot || candidate.VisualParent is not null ||
                candidate.LogicalParent is not null || candidate.TemplatedParent is not null || previous.Contains(candidate))
                throw new InvalidOperationException("View factory must return a fresh detached non-root element.");
            List<(string Key, IDrawingElement Element)> nextNodes;
            try { nextNodes = HotReloadTree.Read(candidate, _options.MaximumTreeElements); }
            catch (Exception error)
            {
                // An over-budget candidate has not been attached. Retire its fresh nodes while
                // protecting any live nodes returned in violation of the ownership contract.
                try
                {
                    var rejected = HotReloadTree.Read(candidate, int.MaxValue);
                    if (dispose is not null) dispose(candidate);
                    else HotReloadTree.DisposeNodes(rejected.Select(item => item.Element).Where(element => !previous.Contains(element)));
                }
                catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                throw;
            }
            if (nextNodes.Any(item => previous.Contains(item.Element)))
            {
                HotReloadTree.DisposeNodes(nextNodes.Select(item => item.Element).Where(element => !previous.Contains(element)));
                throw new InvalidOperationException("Replacement shares elements with the live view.");
            }
            void RetirePrevious()
            {
                if (old is null) return;
                using var timing = RenderPerformanceDiagnostics.Begin("HotReload.View.Retire", key);
                // End the owned root's subscriptions before retiring descendants.
                // Rejected/foreign candidates retain the separate conservative cleanup path.
                if (dispose is null) HotReloadTree.DisposeNodes(oldNodes.Select(item => item.Element), rootFirst: true);
                else dispose(old);
            }
            try
            {
                HotReloadState.Remember(nextNodes, _initial, _options);
                if (host.IsDisposed) throw new ObjectDisposedException(nameof(host));
                host.Child = candidate;
            }
            catch (Exception error)
            {
                try
                {
                    // A user notification can fail after Child has committed. Its detached predecessor
                    // must still be retired; the currently published candidate remains owned by the host.
                    if (ReferenceEquals(host.Child, candidate)) RetirePrevious();
                    else DisposeTree(candidate, dispose);
                }
                catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                throw;
            }
            RetirePrevious();
            return true;
        }, host);
    }

    /// <summary>Replace only this style slot; application resources and local property overrides remain authoritative.</summary>
    public IDisposable RegisterStyles(string key, DrawingStyleCollection styles, Func<IDrawingStyle> create)
    {
        CheckThread(); ArgumentNullException.ThrowIfNull(styles); ArgumentNullException.ThrowIfNull(create);
        ValidateKey(key);
        var current = create() ?? throw new InvalidOperationException("Style factory returned null.");
        styles.Add(current);
        return Register(key, reuseStaticSnapshot =>
        {
            var index = styles.IndexOf(current);
            if (index < 0) return false;
            var candidate = create() ?? throw new InvalidOperationException("Style factory returned null.");
            if (ReferenceEquals(candidate, current)) throw new InvalidOperationException("Style factory must return a fresh snapshot.");
            if (reuseStaticSnapshot && current is DrawingStyleSheet previous && candidate is DrawingStyleSheet next &&
                DrawingStyleSnapshot.TryReuse(previous, next)) return false;
            var old = current;
            try { styles[index] = candidate; current = candidate; }
            catch
            {
                // Collection observers can throw after the replacement has committed.
                if (ReferenceEquals(styles.ElementAtOrDefault(index), candidate)) { styles[index] = old; }
                throw;
            }
            return true;
        });
    }

    public IDisposable RegisterResources(string key, DrawingResourceDictionary resources, Func<DrawingResourceDictionary> create)
    {
        CheckThread(); ArgumentNullException.ThrowIfNull(resources); ArgumentNullException.ThrowIfNull(create);
        ValidateKey(key);
        var current = create() ?? throw new InvalidOperationException("Resource factory returned null.");
        resources.MergedDictionaries.Add(current);
        return Register(key, _ =>
        {
            var index = resources.MergedDictionaries.IndexOf(current);
            if (index < 0) return false;
            var candidate = create() ?? throw new InvalidOperationException("Resource factory returned null.");
            if (ReferenceEquals(candidate, current)) throw new InvalidOperationException("Resource factory must return a fresh snapshot.");
            var old = current;
            try { resources.MergedDictionaries[index] = candidate; current = candidate; }
            catch
            {
                if (ReferenceEquals(resources.MergedDictionaries.ElementAtOrDefault(index), candidate))
                    resources.MergedDictionaries[index] = old;
                throw;
            }
            return true;
        });
    }

    /// <summary>Application-owned native view/state adapters or generated factory-cache invalidation.
    /// Runs before style and view factories when registered first. No reflection or assembly scanning.</summary>
    public IDisposable RegisterUpdate(string key, Action update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return Register(key, _ => { update(); return true; });
    }

    private IDisposable Register(string key, Func<bool, bool> update, IDrawingElement? owner = null)
    {
        CheckThread(); ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ValidateKey(key);
        var target = new Target(key, update, owner as DrawingDecorator); _targets.Add(target);
        EventHandler? disposed = null;
        var cleanup = new HotReloadExtensions.Cleanup(() =>
        {
            CheckThread(allowDisposed: true); _targets.Remove(target);
            if (owner is not null) owner.Disposed -= disposed;
            target.Update = null;
        });
        if (owner is not null) { disposed = (_, _) => cleanup.Dispose(); owner.Disposed += disposed; }
        target.Cleanup = cleanup;
        return cleanup;
    }

    /// <summary>Manual refresh also works without a debugger. Composition is allowed to finish first.
    /// Cancellation abandons waiting; synchronous UI mutation already in progress completes atomically per target.</summary>
    public Task<HotReloadResult> ReloadAsync(CancellationToken cancellationToken = default)
        => ReloadCoreAsync(false, cancellationToken);

    private async Task<HotReloadResult> ReloadCoreAsync(bool metadataUpdate, CancellationToken cancellationToken = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        var token = linked.Token;
        await _serial.WaitAsync(token).ConfigureAwait(false);
        try
        {
            while (true)
            {
                var result = await _dispatcher.InvokeAsync(() => TryReload(metadataUpdate), token).ConfigureAwait(false);
                if (result is not null) return result;
                await Task.Delay(100, token).ConfigureAwait(false);
            }
        }
        finally { _serial.Release(); }
    }

    internal void NotifyUpdate(Type[]? updatedTypes)
    {
        if (Volatile.Read(ref _disposed)) return;
        lock (_changesGate)
        {
            if (updatedTypes is not { Length: > 0 }) _pendingUnknown = true;
            else foreach (var type in updatedTypes)
                if (type?.Assembly.GetName().Name is { } name) _pendingAssemblies.Add(name);
                else _pendingUnknown = true;
            Interlocked.Increment(ref _notificationVersion);
        }
        if (Interlocked.CompareExchange(ref _notificationRunning, 1, 0) == 0) _ = NotifyAsync();
    }
    private async Task NotifyAsync()
    {
        var failed = false;
        try
        {
            while (true)
            {
                var observed = Volatile.Read(ref _notificationVersion);
                await Task.Delay(_options.Debounce, _lifetime.Token).ConfigureAwait(false);
                if (observed != Volatile.Read(ref _notificationVersion)) continue;
                await ReloadCoreAsync(true).ConfigureAwait(false);
                // Requests arriving while IME holds the transaction have already been included.
                if (Volatile.Read(ref _appliedNotificationVersion) == Volatile.Read(ref _notificationVersion)) break;
            }
        }
        catch (OperationCanceledException) { failed = true; }
        catch (Exception error) { failed = true; Trace.TraceError("Mxui Hot Reload dispatch failed: {0}", error); }
        finally
        {
            Volatile.Write(ref _notificationRunning, 0);
            if (!failed && !Volatile.Read(ref _disposed) &&
                Volatile.Read(ref _appliedNotificationVersion) != Volatile.Read(ref _notificationVersion) &&
                Interlocked.CompareExchange(ref _notificationRunning, 1, 0) == 0)
                _ = NotifyAsync();
        }
    }
    private HotReloadResult? TryReload(bool metadataUpdate)
    {
        CheckThread();
        if (metadataUpdate && Volatile.Read(ref _appliedNotificationVersion) == Volatile.Read(ref _notificationVersion))
            return new(0, TimeSpan.Zero, Array.Empty<HotReloadFailure>());
        var clock = Stopwatch.StartNew();
        var phase = clock.Elapsed;
        var timings = new List<string>();
        void Mark(string name)
        {
            var now = clock.Elapsed;
            timings.Add($"{name}={(now - phase).TotalMilliseconds:F0}ms");
            phase = now;
        }
        var failures = new List<HotReloadFailure>();
        var scenes = _scenes.Where(item => !item.Scene.IsDisposed).ToArray();
        var snapshots = new List<(SceneLease Lease, HotReloadState State)>();
        var templates = new List<(DrawingTemplatedControl Control, IDrawingElement? Root)>();
        var previous = new HashSet<IDrawingElement>(ReferenceEqualityComparer.Instance);
        // Capture before any mutation. Composition in any tracked root defers the entire transaction.
        foreach (var lease in scenes)
        {
            var nodes = HotReloadTree.Read(lease.Scene, _options.MaximumTreeElements);
            foreach (var node in nodes) previous.Add(node.Element);
            if (nodes.Any(item => item.Element is ITextEditingStateSource source && source.EditingState?.Composition is not null))
                return null;
            snapshots.Add((lease, new HotReloadState(lease.Scene, HotReloadTree.Unique(nodes), _initial, _options)));
            templates.AddRange(nodes.Select(item => item.Element).OfType<DrawingTemplatedControl>()
                .Select(control => (control, control.TemplateRoot)));
        }
        Mark("capture");
        int notificationVersion;
        HashSet<string>? changed;
        lock (_changesGate)
        {
            notificationVersion = Volatile.Read(ref _notificationVersion);
            changed = metadataUpdate && !_pendingUnknown ? new(_pendingAssemblies, StringComparer.OrdinalIgnoreCase) : null;
            _pendingAssemblies.Clear(); _pendingUnknown = false;
        }
        var affectedTypes = new Dictionary<Type, bool>();
        // A complete view replacement already invalidates its new descendants.
        // Helper/framework updates outside those owners may affect arbitrary
        // custom Measure/Draw implementations; retain the full fallback there.
        var replacedAssemblies = _targets.Select(target => target.ViewHost?.Child?.GetType().Assembly.GetName().Name)
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selectiveLayout = changed is not null && changed.IsSubsetOf(replacedAssemblies);
        bool AffectsLayout(IDrawingElement element)
        {
            if (!selectiveLayout) return true;
            if (!previous.Contains(element)) return false; // Mounting already invalidates a fresh tree.
            var type = element.GetType();
            if (affectedTypes.TryGetValue(type, out var affected)) return affected;
            for (var current = type; current is not null; current = current.BaseType)
                if (changed!.Contains(current.Assembly.GetName().Name!)) return affectedTypes[type] = true;
            return affectedTypes[type] = false;
        }
        bool AffectsTemplate(IDrawingTemplate template) => changed is null ||
            template is not DrawingControlTemplate { CodeDependencyAssemblies: { } dependencies } || dependencies.Any(changed.Contains);
        var scopes = scenes.Select(item => item.Scene.BeginUpdate()).ToArray();
        var updated = 0;
        void Run(string key, Action action)
        { try { action(); } catch (Exception error) { failures.Add(new(key, error)); } }
        try
        {
            // Membership/cascade updates otherwise revisit the live scene for every
            // retired template part. Settle the final tree before restoring layout.
            var styles = DrawingStyles.BeginUpdate();
            try
            {
                foreach (var target in _targets.ToArray())
                    if (!_disposed && target.Update is { } update)
                    {
                        Run(target.Key, () => { if (update(changed is not null)) updated++; });
                        Mark("target:" + target.Key);
                    }
                // Do not rebuild templates already replaced by a view/style change.
                foreach (var (control, root) in templates)
                    if (!_disposed && !control.IsDisposed && control.Template is { } template && AffectsTemplate(template) && ReferenceEquals(root, control.TemplateRoot))
                        Run("template:" + control.StyleId, () => { if (control.ReapplyTemplate()) updated++; });
                Mark("templates");
            }
            finally { Run("styles", styles.Dispose); }
            Mark("styles-settle");
            foreach (var (lease, state) in snapshots)
                if (!_disposed && !lease.Scene.IsDisposed) Run("state", () =>
                {
                    lease.PendingLayout?.Dispose(); lease.PendingLayout = null;
                    var nodes = HotReloadTree.Read(lease.Scene, _options.MaximumTreeElements);
                    HotReloadState.Remember(nodes, _initial, _options);
                    var unique = HotReloadTree.Unique(nodes);
                    state.Restore(lease.Scene, unique);
                    state.ReleaseEditorReferences();
                    // Existing code owners may have changed Measure/Draw without property
                    // notifications. Unrelated surviving and freshly mounted nodes stay valid.
                    foreach (var (_, element) in nodes)
                        if (AffectsLayout(element))
                        {
                            element.InvalidateMeasure();
                            if (element is not DrawingElement) element.InvalidateVisual();
                        }
                    lease.Scene.UpdateLayout();
                    state.RestoreScroll(unique);
                    if (ReferenceEquals(DrawingTree.GetVisualRoot(lease.Scene), lease.Scene))
                    {
                        var restoreScroll = state.DeferredScrollRestore(unique);
                        lease.PendingLayout = ((IDrawingPostLayoutHost)lease.Scene).RegisterPostLayout(lease.Scene, () =>
                        {
                            lease.PendingLayout?.Dispose(); lease.PendingLayout = null;
                            restoreScroll();
                        });
                    }
                });
            Mark("state-layout");
        }
        finally { foreach (var scope in scopes.Reverse()) Run("update-scope", scope.Dispose); }
        Mark("publish");
        Volatile.Write(ref _appliedNotificationVersion, notificationVersion);
        var result = new HotReloadResult(updated, clock.Elapsed, failures.AsReadOnly());
        Trace.WriteLine($"Mxui Hot Reload: applied {updated} target(s), {failures.Count} failure(s), {clock.Elapsed.TotalMilliseconds:F0} ms.");
        Trace.WriteLine("Mxui Hot Reload phases: " + string.Join(", ", timings));
        Run("Reloaded", () => Reloaded?.Invoke(this, result));
        return result;
    }

    private void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (_targets.Any(target => target.Key == key)) throw new InvalidOperationException("Duplicate Hot Reload target: " + key);
    }
    private void Remember(IDrawingElement root)
        => HotReloadState.Remember(HotReloadTree.Read(root, _options.MaximumTreeElements), _initial, _options);
    internal void DisposeTree(IDrawingElement element, Action<IDrawingElement>? dispose)
    {
        if (dispose is not null) dispose(element);
        else HotReloadTree.DisposeNodes(HotReloadTree.Read(element, _options.MaximumTreeElements).Select(item => item.Element));
    }
    private void CheckThread(bool allowDisposed = false)
    {
        if (_dispatcher.IsInvokeRequired) throw new InvalidOperationException("Hot Reload registrations require the application's UI thread.");
        if (!allowDisposed && _disposed) throw new ObjectDisposedException(nameof(HotReloadService));
    }
    public void Dispose()
    {
        CheckThread(allowDisposed: true);
        if (_disposed) return;
        _disposed = true; _lifetime.Cancel();
        HotReloadMetadataUpdateHandler.Remove(this);
        foreach (var target in _targets.ToArray()) target.Cleanup?.Dispose();
        foreach (var scene in _scenes.ToArray()) scene.Dispose();
        Reloaded = null;
    }
    private sealed class Target(string key, Func<bool, bool> update, DrawingDecorator? viewHost)
    {
        internal readonly string Key = key;
        internal readonly DrawingDecorator? ViewHost = viewHost;
        internal Func<bool, bool>? Update = update;
        internal IDisposable? Cleanup;
    }
    private sealed class SceneLease : IDisposable
    {
        private HotReloadService? _service;
        internal DrawingScene Scene { get; }
        internal IDisposable? PendingLayout;
        private int _references;
        internal IDisposable Retain()
        {
            _references++;
            return new HotReloadExtensions.Cleanup(() =>
            {
                if (_service is null) return;
                _service.CheckThread(allowDisposed: true);
                if (--_references == 0) Dispose();
            });
        }
        internal SceneLease(HotReloadService service, DrawingScene scene)
        { _service = service; Scene = scene; scene.Disposed += Disposed; }
        private void Disposed(object? sender, EventArgs args) => Dispose();
        public void Dispose()
        {
            if (_service is not { } service) return;
            service.CheckThread(allowDisposed: true);
            _service = null; Scene.Disposed -= Disposed;
            PendingLayout?.Dispose(); PendingLayout = null; service._scenes.Remove(this);
        }
    }
}
