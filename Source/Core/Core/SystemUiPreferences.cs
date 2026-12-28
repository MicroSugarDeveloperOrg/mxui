using System;

namespace MicroSugar.Mxui;

[Flags]
public enum SystemUiPreferenceCapabilities
{
    None = 0,
    Contrast = 1,
    ReducedMotion = 2,
    TextScale = 4,
    TextSizeCategory = 8,
    ForcedColors = 16
}
public enum SystemContrastPreference { Unknown, NoPreference, More, Less, Custom }

/// <summary>只描述平台偏好，不是已应用到控件的样式或字体变换。null/Unknown 不等于默认设置。</summary>
public sealed class SystemUiPreferencesSnapshot : IEquatable<SystemUiPreferencesSnapshot>
{
    public static SystemUiPreferencesSnapshot Unknown { get; } = new();
    public SystemUiPreferencesSnapshot(SystemContrastPreference contrast = SystemContrastPreference.Unknown,
        bool? reducedMotion = null, double? textScaleFactor = null, string? textSizeCategory = null, bool? forcedColors = null)
    {
        if (contrast < SystemContrastPreference.Unknown || contrast > SystemContrastPreference.Custom) throw new ArgumentOutOfRangeException(nameof(contrast));
        if (textScaleFactor.HasValue && (double.IsNaN(textScaleFactor.Value) || double.IsInfinity(textScaleFactor.Value) || textScaleFactor.Value <= 0))
            throw new ArgumentOutOfRangeException(nameof(textScaleFactor));
        Contrast = contrast; ReducedMotion = reducedMotion; TextScaleFactor = textScaleFactor;
        TextSizeCategory = string.IsNullOrEmpty(textSizeCategory) ? null : textSizeCategory; ForcedColors = forcedColors;
    }
    public SystemContrastPreference Contrast { get; }
    public bool? ReducedMotion { get; }
    /// <summary>系统暴露的文字倍率偏好，不保证是任意字号的实际线性变换；尤其不能替代 Android 14+ 的 sp 转换。</summary>
    public double? TextScaleFactor { get; }
    /// <summary>如 iOS Dynamic Type 类别的原生稳定标识；不是本地化名称，也不是一个伪造倍率。</summary>
    public string? TextSizeCategory { get; }
    public bool? ForcedColors { get; }
    public bool Equals(SystemUiPreferencesSnapshot? other) => other is not null && Contrast == other.Contrast &&
        ReducedMotion == other.ReducedMotion && TextScaleFactor == other.TextScaleFactor &&
        string.Equals(TextSizeCategory, other.TextSizeCategory, StringComparison.Ordinal) && ForcedColors == other.ForcedColors;
    public override bool Equals(object? other) => other is SystemUiPreferencesSnapshot snapshot && Equals(snapshot);
    public override int GetHashCode() => ((((int)Contrast * 397 ^ ReducedMotion.GetHashCode()) * 397 ^ TextScaleFactor.GetHashCode()) * 397 ^
        (TextSizeCategory?.GetHashCode() ?? 0)) * 397 ^ ForcedColors.GetHashCode();
    internal SystemUiPreferencesSnapshot ForCapabilities(SystemUiPreferenceCapabilities capabilities)
    {
        var contrast = (capabilities & SystemUiPreferenceCapabilities.Contrast) != 0 ? Contrast : SystemContrastPreference.Unknown;
        var motion = (capabilities & SystemUiPreferenceCapabilities.ReducedMotion) != 0 ? ReducedMotion : null;
        var scale = (capabilities & SystemUiPreferenceCapabilities.TextScale) != 0 ? TextScaleFactor : null;
        var category = (capabilities & SystemUiPreferenceCapabilities.TextSizeCategory) != 0 ? TextSizeCategory : null;
        var colors = (capabilities & SystemUiPreferenceCapabilities.ForcedColors) != 0 ? ForcedColors : null;
        return contrast == Contrast && motion == ReducedMotion && scale == TextScaleFactor && category == TextSizeCategory && colors == ForcedColors
            ? this : new(contrast, motion, scale, category, colors);
    }
}
public sealed class SystemUiPreferencesChangedEventArgs : EventArgs
{
    public SystemUiPreferencesChangedEventArgs(SystemUiPreferencesSnapshot previous, SystemUiPreferencesSnapshot current)
    { Previous = previous ?? throw new ArgumentNullException(nameof(previous)); Current = current ?? throw new ArgumentNullException(nameof(current)); }
    public SystemUiPreferencesSnapshot Previous { get; }
    public SystemUiPreferencesSnapshot Current { get; }
}
public interface ISystemUiPreferences
{
    /// <summary>已实现的查询字段；平台初始化前可能尚未发现，不能据此推断当前值或权限。</summary>
    SystemUiPreferenceCapabilities Capabilities { get; }
    /// <summary>能观察变化的字段；是 Capabilities 的子集，查询支持不自动意味着有通知。</summary>
    SystemUiPreferenceCapabilities NotificationCapabilities { get; }
    /// <summary>当前运行租期最后一次观察的缓存；启动前或停止后为 Unknown，不触发原生查询。</summary>
    SystemUiPreferencesSnapshot Current { get; }
    /// <summary>只在运行租期内请求重读；调用须在 UI 线程。异步来源返回当前缓存，完成后通过 Changed 通知。</summary>
    SystemUiPreferencesSnapshot Refresh();
    /// <summary>已知快照变化通知；可能来自后台线程，消费者修改 UI 时应使用 Dispatcher，并自行退订。</summary>
    event EventHandler<SystemUiPreferencesChangedEventArgs>? Changed;
}
public interface ISystemUiPreferencesProvider : ISystemUiPreferences { void StartWatching(); void StopWatching(); }
public interface ISystemUiPreferencesHost { ISystemUiPreferences SystemUiPreferences { get; } }
public static class SystemUiPreferencesExtensions
{
    public static ISystemUiPreferences GetSystemUiPreferences(this IMxuiApplication app)
    {
        if (app is null) throw new ArgumentNullException(nameof(app));
        return (app as ISystemUiPreferencesHost)?.SystemUiPreferences ?? Unsupported.Instance;
    }
    sealed class Unsupported : ISystemUiPreferences
    {
        internal static readonly Unsupported Instance = new();
        public SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.None;
        public SystemUiPreferenceCapabilities NotificationCapabilities => SystemUiPreferenceCapabilities.None;
        public SystemUiPreferencesSnapshot Current => SystemUiPreferencesSnapshot.Unknown;
        public SystemUiPreferencesSnapshot Refresh() => Current;
        public event EventHandler<SystemUiPreferencesChangedEventArgs>? Changed { add { } remove { } }
    }
}

/// <summary>缓存、去重及租期门禁。构造不得取得 native 资源；启停/显式 Refresh 遵循平台 UI 线程。</summary>
public abstract class SystemUiPreferencesProviderBase : ISystemUiPreferencesProvider
{
    readonly object _gate = new();
    bool _watching;
    long _version;
    SystemUiPreferencesSnapshot _current = SystemUiPreferencesSnapshot.Unknown;
    public abstract SystemUiPreferenceCapabilities Capabilities { get; }
    public virtual SystemUiPreferenceCapabilities NotificationCapabilities => Capabilities;
    public SystemUiPreferencesSnapshot Current { get { lock (_gate) return _current; } }
    public event EventHandler<SystemUiPreferencesChangedEventArgs>? Changed;
    public void StartWatching()
    {
        long version;
        lock (_gate) { if (_watching) return; _watching = true; version = ++_version; _current = SystemUiPreferencesSnapshot.Unknown; }
        try { StartCore(version); Refresh(version); }
        catch { if (IsCurrent(version)) try { StopWatching(); } catch { } throw; }
    }
    public void StopWatching()
    {
        lock (_gate) { if (!_watching) return; _watching = false; ++_version; _current = SystemUiPreferencesSnapshot.Unknown; }
        StopCore();
    }
    public virtual SystemUiPreferencesSnapshot Refresh()
    {
        long version;
        lock (_gate) { if (!_watching) return SystemUiPreferencesSnapshot.Unknown; version = _version; }
        Refresh(version); return Current;
    }
    protected bool IsCurrent(long version) { lock (_gate) return _watching && version == _version; }
    protected void Refresh(long version)
    {
        if (!IsCurrent(version)) return;
        var snapshot = ReadCurrent().ForCapabilities(Capabilities);
        SystemUiPreferencesSnapshot previous;
        lock (_gate) { if (!_watching || version != _version || _current.Equals(snapshot)) return; previous = _current; _current = snapshot; }
        var handlers = Changed;
        if (handlers is null) return;
        var args = new SystemUiPreferencesChangedEventArgs(previous, snapshot);
        foreach (EventHandler<SystemUiPreferencesChangedEventArgs> handler in handlers.GetInvocationList())
        {
            if (!IsCurrent(version)) break;
            try { handler(this, args); } catch (Exception error) { try { OnCallbackError(error); } catch { } }
        }
    }
    /// <summary>native 回调入口可用；过期回调不查询，查询异常不能跨 native 边界。</summary>
    protected void Notify(long version)
    { try { Refresh(version); } catch (Exception error) { try { OnCallbackError(error); } catch { } } }
    protected virtual void OnCallbackError(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());
    protected abstract SystemUiPreferencesSnapshot ReadCurrent();
    protected abstract void StartCore(long version);
    protected abstract void StopCore();
}
