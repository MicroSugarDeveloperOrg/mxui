namespace MicroSugar.Mxui;

/// <summary>A run-scoped native observation source. Construction performs no native work;
/// initialization, notifications and cleanup use the application's UI thread.</summary>
public abstract class AdaptiveEnvironmentProviderBase : IAdaptiveEnvironment, IApplicationInitializationProvider
{
    private readonly object _gate = new();
    private readonly string _key;
    private readonly AdaptiveEnvironmentSnapshot _seed;
    private AdaptiveEnvironmentSnapshot _current;
    private bool _running;
    private long _version;
    protected AdaptiveEnvironmentProviderBase(IMxuiApplication application, string initializationKey,
        AdaptiveEnvironmentSnapshot seed)
    {
        Application = application ?? throw new ArgumentNullException(nameof(application));
        if (string.IsNullOrWhiteSpace(initializationKey)) throw new ArgumentException("An initialization key is required.", nameof(initializationKey));
        _key = initializationKey; _seed = _current = seed;
    }
    protected IMxuiApplication Application { get; }
    public AdaptiveEnvironmentSnapshot Current { get { lock (_gate) return _current; } }
    public event EventHandler? Changed;
    public IEnumerable<ApplicationInitialization> GetInitializations()
    {
        yield return new ApplicationInitialization(_key, (context, cancellation) =>
        {
            cancellation.ThrowIfCancellationRequested();
            long version;
            lock (_gate)
            {
                if (_running) throw new InvalidOperationException("The adaptive observation source is already running.");
                _running = true; version = ++_version;
            }
            try { context.RegisterCleanup(new Cleanup(this, version)); StartCore(version); Refresh(version); }
            catch { try { Stop(version); } catch { } throw; }
            return Task.CompletedTask;
        });
    }
    protected bool IsCurrent(long version) { lock (_gate) return _running && version == _version; }
    /// <summary>A native callback entry point. Stale callbacks never query native state.
    /// Native and observer errors are reported without escaping into a native callback.</summary>
    protected void Notify(long version)
    {
        if (!IsCurrent(version)) return;
        try
        {
            if (Application.Dispatcher.IsInvokeRequired) Application.Dispatcher.Invoke(() => Notify(version));
            else Refresh(version);
        }
        catch (Exception error) { Report(error); }
    }
    private void Refresh(long version)
    {
        if (!IsCurrent(version)) return;
        var value = ReadCurrent();
        lock (_gate)
        {
            if (!_running || version != _version || _current == value) return;
            _current = value;
        }
        PublishChanged(version, running: true);
    }
    private void PublishChanged(long version, bool running)
    {
        if (Changed is not { } handlers) return;
        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            lock (_gate) { if (_version != version || _running != running) break; }
            try { handler(this, EventArgs.Empty); } catch (Exception error) { Report(error); }
        }
    }
    private void Stop(long version)
    {
        bool changed;
        lock (_gate)
        {
            if (!_running || version != _version) return;
            _running = false; version = ++_version; changed = _current != _seed; _current = _seed;
        }
        try { StopCore(); }
        finally { if (changed) PublishChanged(version, running: false); }
    }
    private void Report(Exception error) { try { OnCallbackError(error); } catch { } }
    protected virtual void OnCallbackError(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());
    protected abstract AdaptiveEnvironmentSnapshot ReadCurrent();
    protected abstract void StartCore(long version);
    protected abstract void StopCore();
    private sealed class Cleanup(AdaptiveEnvironmentProviderBase owner, long version) : IDisposable
    {
        private AdaptiveEnvironmentProviderBase? _owner = owner;
        public void Dispose() { var source = _owner; _owner = null; source?.Stop(version); }
    }
}
