using System;

namespace MicroSugar.Mxui.Contexts;

/// <summary>绑定现有 LifeCycle 的可选源，不创建重复 Provider；不把后台/挂起当成停止应用。</summary>
internal sealed class ApplicationStateService : IApplicationState
{
    private IApplicationStateSource? _source;
    private EventHandler<ApplicationStateChangedEventArgs>? _forward;
    private EventHandler<ApplicationStateChangedEventArgs>? _changed;
    private bool _enabled, _watching;
    private long _version;
    private readonly Action<Exception> _reportError;
    internal ApplicationStateService(Action<Exception> reportError) => _reportError = reportError;
    public ApplicationStateCapabilities Capabilities => _source?.Capabilities ?? ApplicationStateCapabilities.None;
    public ApplicationStateSnapshot Current => _enabled && _watching && _source is not null
        ? _source.Current.ForCapabilities(_source.Capabilities) : ApplicationStateSnapshot.Unknown;
    public event EventHandler<ApplicationStateChangedEventArgs>? Changed { add => _changed += value; remove => _changed -= value; }
    internal void Attach(IApplicationStateSource? source)
    {
        if (ReferenceEquals(_source, source)) return;
        Stop();
        _source = source;
        if (_enabled) Start();
    }
    internal void SetListeningEnabled(bool enabled)
    {
        _enabled = enabled;
        if (enabled) Start(); else Stop();
    }
    private void Start()
    {
        if (_watching || _source is null || _source.Capabilities == ApplicationStateCapabilities.None) return;
        var source = _source;
        var version = ++_version;
        _watching = true;
        var forward = _forward = new EventHandler<ApplicationStateChangedEventArgs>((_, args) =>
        {
            if (!_enabled || !_watching || version != _version) return;
            args = new(args.Previous.ForCapabilities(source.Capabilities), args.Current.ForCapabilities(source.Capabilities));
            if (args.Previous.Equals(args.Current)) return;
            // 用户异常不能穿过 JNI/ObjC/JS 回调边界；各订阅者独立报告。
            var handlers = _changed;
            if (handlers is null) return;
            foreach (EventHandler<ApplicationStateChangedEventArgs> handler in handlers.GetInvocationList())
            {
                if (!_enabled || !_watching || version != _version) break;
                try { handler(this, args); }
                catch (Exception error) { try { _reportError(error); } catch { } }
            }
        });
        try
        {
            source.Changed += forward;
            source.StartWatching();
            // 启动时的初始通知允许同步关闭应用；源可能在回调返回后才完成注册。
            if (!_watching || version != _version)
            {
                source.Changed -= forward;
                if (!ReferenceEquals(_source, source) || !_watching) source.StopWatching();
            }
        }
        catch
        {
            if (version == _version) { _watching = false; _forward = null; ++_version; }
            try { source.Changed -= forward; } catch { }
            if (!ReferenceEquals(_source, source) || !_watching)
                try { source.StopWatching(); } catch { }
            throw;
        }
    }
    private void Stop()
    {
        if (!_watching) return;
        _watching = false; ++_version;
        var source = _source; var forward = _forward; _forward = null;
        if (source is not null)
        {
            try { source.Changed -= forward; } finally { source.StopWatching(); }
        }
    }
}
