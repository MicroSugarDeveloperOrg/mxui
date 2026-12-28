namespace MicroSugar.Mxui.Contexts;

internal sealed class SystemUiPreferencesService(Action<Exception> reportError) : ISystemUiPreferences
{
    readonly object _gate = new();
    ISystemUiPreferencesProvider? _provider;
    bool _enabled, _watching;
    long _version;
    EventHandler<SystemUiPreferencesChangedEventArgs>? _forward, _changed;
    public SystemUiPreferenceCapabilities Capabilities { get { lock (_gate) return _provider?.Capabilities ?? SystemUiPreferenceCapabilities.None; } }
    public SystemUiPreferenceCapabilities NotificationCapabilities { get { lock (_gate) return (_provider?.NotificationCapabilities ?? SystemUiPreferenceCapabilities.None) & Capabilities; } }
    public SystemUiPreferencesSnapshot Current
    {
        get
        {
            ISystemUiPreferencesProvider? provider; long version;
            lock (_gate) { if (!_enabled || !_watching) return SystemUiPreferencesSnapshot.Unknown; provider = _provider; version = _version; }
            var current = provider?.Current.ForCapabilities(provider.Capabilities) ?? SystemUiPreferencesSnapshot.Unknown;
            lock (_gate) return _enabled && _watching && version == _version ? current : SystemUiPreferencesSnapshot.Unknown;
        }
    }
    public SystemUiPreferencesSnapshot Refresh()
    {
        ISystemUiPreferencesProvider? provider;
        lock (_gate) provider = _enabled && _watching ? _provider : null;
        provider?.Refresh(); return Current;
    }
    public event EventHandler<SystemUiPreferencesChangedEventArgs>? Changed
    { add { lock (_gate) _changed += value; } remove { lock (_gate) _changed -= value; } }
    internal void Attach(ISystemUiPreferencesProvider? provider)
    {
        lock (_gate) if (ReferenceEquals(_provider, provider)) return;
        Stop(); lock (_gate) _provider = provider;
        bool enabled; lock (_gate) enabled = _enabled;
        if (enabled) Start();
    }
    internal void SetListeningEnabled(bool enabled)
    { lock (_gate) _enabled = enabled; if (enabled) Start(); else Stop(); }
    void Start()
    {
        ISystemUiPreferencesProvider provider; long version;
        EventHandler<SystemUiPreferencesChangedEventArgs> forward;
        lock (_gate)
        {
            // 如浏览器媒体查询的可用性只能在平台初始化后发现，不能用启动前的 None 阻止发现。
            if (_watching || !_enabled || _provider is null) return;
            provider = _provider; _watching = true; version = ++_version;
            forward = _forward = (_, args) => Forward(version, provider, args);
        }
        try
        {
            provider.Changed += forward; provider.StartWatching();
            bool active, stop;
            lock (_gate) { active = _watching && _enabled && version == _version; stop = !ReferenceEquals(provider, _provider) || !_watching; }
            if (!active) { provider.Changed -= forward; if (stop) provider.StopWatching(); }
        }
        catch
        {
            bool stop;
            lock (_gate) { if (version == _version) { _watching = false; _forward = null; ++_version; } stop = !ReferenceEquals(provider, _provider) || !_watching; }
            try { provider.Changed -= forward; } catch { } if (stop) try { provider.StopWatching(); } catch { }
            throw;
        }
    }
    void Stop()
    {
        ISystemUiPreferencesProvider? provider; EventHandler<SystemUiPreferencesChangedEventArgs>? forward;
        lock (_gate) { if (!_watching) return; _watching = false; ++_version; provider = _provider; forward = _forward; _forward = null; }
        if (provider is not null) { try { provider.Changed -= forward; } finally { provider.StopWatching(); } }
    }
    void Forward(long version, ISystemUiPreferencesProvider provider, SystemUiPreferencesChangedEventArgs args)
    {
        EventHandler<SystemUiPreferencesChangedEventArgs>? handlers;
        lock (_gate) { if (!_enabled || !_watching || version != _version) return; handlers = _changed; }
        if (handlers is null) return;
        args = new(args.Previous.ForCapabilities(provider.Capabilities), args.Current.ForCapabilities(provider.Capabilities));
        if (args.Previous.Equals(args.Current)) return;
        foreach (EventHandler<SystemUiPreferencesChangedEventArgs> handler in handlers.GetInvocationList())
        {
            lock (_gate) if (!_enabled || !_watching || version != _version) break;
            try { handler(this, args); } catch (Exception error) { try { reportError(error); } catch { } }
        }
    }
}
