using System;

namespace MicroSugar.Mxui;

[Flags]
public enum ApplicationStateCapabilities { None = 0, Visibility = 1, Activity = 2, Suspension = 4 }
public enum ApplicationVisibility { Unknown, Foreground, Background }
public enum ApplicationActivity { Unknown, Active, Inactive }
public enum ApplicationExecution { Unknown, Running, Suspended }

/// <summary>三个独立事实；Unknown 不是 Inactive/Background，也不代表应用已退出。</summary>
public sealed class ApplicationStateSnapshot : IEquatable<ApplicationStateSnapshot>
{
    public static ApplicationStateSnapshot Unknown { get; } = new();
    public ApplicationStateSnapshot(ApplicationVisibility visibility = ApplicationVisibility.Unknown,
        ApplicationActivity activity = ApplicationActivity.Unknown, ApplicationExecution execution = ApplicationExecution.Unknown)
    { Visibility = visibility; Activity = activity; Execution = execution; }
    public ApplicationVisibility Visibility { get; }
    public ApplicationActivity Activity { get; }
    public ApplicationExecution Execution { get; }
    public bool Equals(ApplicationStateSnapshot? other) => other is not null &&
        Visibility == other.Visibility && Activity == other.Activity && Execution == other.Execution;
    public override bool Equals(object? other) => other is ApplicationStateSnapshot state && Equals(state);
    public override int GetHashCode() => ((int)Visibility * 397 ^ (int)Activity) * 397 ^ (int)Execution;
    internal ApplicationStateSnapshot ForCapabilities(ApplicationStateCapabilities capabilities)
    {
        var visibility = (capabilities & ApplicationStateCapabilities.Visibility) != 0 ? Visibility : ApplicationVisibility.Unknown;
        var activity = (capabilities & ApplicationStateCapabilities.Activity) != 0 ? Activity : ApplicationActivity.Unknown;
        var execution = (capabilities & ApplicationStateCapabilities.Suspension) != 0 ? Execution : ApplicationExecution.Unknown;
        return visibility == Visibility && activity == Activity && execution == Execution ? this : new(visibility, activity, execution);
    }
}

public sealed class ApplicationStateChangedEventArgs : EventArgs
{
    public ApplicationStateChangedEventArgs(ApplicationStateSnapshot previous, ApplicationStateSnapshot current)
    { Previous = previous ?? throw new ArgumentNullException(nameof(previous)); Current = current ?? throw new ArgumentNullException(nameof(current)); }
    public ApplicationStateSnapshot Previous { get; }
    public ApplicationStateSnapshot Current { get; }
}

/// <summary>运行租期内最后观察到的状态；不支持的维度为 Unknown。事件不提供异步 OS 挂起延长权。</summary>
public interface IApplicationState
{
    ApplicationStateCapabilities Capabilities { get; }
    ApplicationStateSnapshot Current { get; }
    event EventHandler<ApplicationStateChangedEventArgs>? Changed;
}

/// <summary>平台生命周期的可选源；构造不得启动 native 监听，启停和事件均在 UI 线程，启停由 Core 运行租期控制。</summary>
public interface IApplicationStateSource : IApplicationState
{
    void StartWatching();
    void StopWatching();
}

public interface IApplicationStateLifeCycle : IApplicationLifeCycle
{
    IApplicationStateSource ApplicationStateSource { get; }
}

/// <summary>可选应用扩展，不向既有 IMxuiApplication 强加新成员。</summary>
public interface IApplicationStateHost { IApplicationState ApplicationState { get; } }

public static class ApplicationStateExtensions
{
    public static IApplicationState GetApplicationState(this IMxuiApplication app)
    {
        if (app is null) throw new ArgumentNullException(nameof(app));
        return (app as IApplicationStateHost)?.ApplicationState ?? UnsupportedState.Instance;
    }
    private sealed class UnsupportedState : IApplicationState
    {
        internal static readonly UnsupportedState Instance = new();
        public ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.None;
        public ApplicationStateSnapshot Current => ApplicationStateSnapshot.Unknown;
        public event EventHandler<ApplicationStateChangedEventArgs>? Changed { add { } remove { } }
    }
}

/// <summary>平台可复用的缓存/去重/过期回调门禁；native 启停必须在对应 UI 线程调用。</summary>
public abstract class ApplicationStateSourceBase : IApplicationStateSource
{
    private readonly object _gate = new();
    private long _version;
    private bool _watching;
    private ApplicationStateSnapshot _current = ApplicationStateSnapshot.Unknown;
    public abstract ApplicationStateCapabilities Capabilities { get; }
    public ApplicationStateSnapshot Current { get { lock (_gate) return _current; } }
    public event EventHandler<ApplicationStateChangedEventArgs>? Changed;
    public void StartWatching()
    {
        long version;
        lock (_gate)
        {
            if (_watching) return;
            _watching = true; version = ++_version; _current = ApplicationStateSnapshot.Unknown;
        }
        try { StartCore(version); }
        catch
        {
            if (IsCurrent(version)) try { StopWatching(); } catch { }
            throw;
        }
    }
    public void StopWatching()
    {
        lock (_gate)
        {
            if (!_watching) return;
            _watching = false; ++_version; _current = ApplicationStateSnapshot.Unknown;
        }
        StopCore();
    }
    protected bool IsCurrent(long version) { lock (_gate) return _watching && version == _version; }
    protected void Publish(long version, ApplicationStateSnapshot state)
    {
        if (state is null) throw new ArgumentNullException(nameof(state));
        state = state.ForCapabilities(Capabilities);
        ApplicationStateSnapshot previous;
        lock (_gate)
        {
            if (!_watching || version != _version || _current.Equals(state)) return;
            previous = _current; _current = state;
        }
        var handlers = Changed;
        if (handlers is null) return;
        foreach (EventHandler<ApplicationStateChangedEventArgs> handler in handlers.GetInvocationList())
        {
            if (!IsCurrent(version)) break;
            try { handler(this, new(previous, state)); }
            catch (Exception error) { try { OnCallbackError(error); } catch { } }
        }
    }
    /// <summary>直接订阅平台源的异常也不能越过 native 回调边界；应用端异常由 Core 的 OnError 报告。</summary>
    protected virtual void OnCallbackError(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());
    protected abstract void StartCore(long version);
    protected abstract void StopCore();
}
