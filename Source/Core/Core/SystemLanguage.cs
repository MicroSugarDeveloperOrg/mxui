using System.Globalization;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Localization;

/// <summary>A borrowed language source. Changed may arrive on a platform callback thread.</summary>
public interface ISystemLanguageSource
{
    CultureInfo Current { get; }
    event EventHandler? Changed;
}

/// <summary>Owned by the application, started after platform preparation and stopped before shutdown.</summary>
public interface IPlatformSystemLanguageSource : ISystemLanguageSource, IDisposable
{
    void Start();
    void Refresh();
}

public abstract class PlatformSystemLanguageSource : IPlatformSystemLanguageSource
{
    private readonly object _gate = new();
    private CultureInfo _current = CultureInfo.GetCultureInfo(CultureInfo.CurrentUICulture.Name);
    private bool _started, _disposed;
    private long _refreshVersion;
    public CultureInfo Current { get { lock (_gate) return _current; } }
    public event EventHandler? Changed;
    public event EventHandler<Exception>? RefreshFailed;
    protected abstract string? ReadLanguage();
    protected abstract void StartCore();
    protected abstract void StopCore();
    public void Start()
    {
        lock (_gate) { if (_disposed) throw new ObjectDisposedException(GetType().Name); if (_started) return; _started = true; }
        try { StartCore(); Refresh(); }
        catch (Exception failure) { try { Dispose(); } catch (Exception cleanup) { throw new AggregateException(failure,cleanup); } throw; }
    }
    public void Refresh()
    {
        long version;lock (_gate) { if (!_started || _disposed) return;version=++_refreshVersion; }
        try
        {
            var next = SystemLanguageTags.Parse(ReadLanguage());
            if (next is null) return;
            EventHandler? changed;
            lock (_gate) { if (!_started || _disposed || version!=_refreshVersion || _current.Equals(next)) return; _current = next; changed = Changed; }
            foreach (EventHandler handler in changed?.GetInvocationList() ?? Array.Empty<Delegate>())
                try { handler(this, EventArgs.Empty); } catch (Exception error) { Report(error); }
        }
        catch (Exception error) { Report(error); }
    }
    protected void Report(Exception error)
    {
        foreach (EventHandler<Exception> handler in RefreshFailed?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { handler(this, error); } catch { }
    }
    public void Dispose()
    {
        bool stop; lock (_gate) { if (_disposed) return; _disposed = true; stop = _started; _started = false; Changed = null; RefreshFailed = null; }
        if (stop) StopCore();
    }
}

/// <summary>Normalizes BCP47 and POSIX locale names without changing process/thread culture.</summary>
public static class SystemLanguageTags
{
    public static CultureInfo? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value!.Length > 512) return null;
        var invariant=false;
        foreach (var entry in value.Split(':'))
        {
            var name = entry.Trim().Trim('\"', '\'');
            var modifierIndex=name.IndexOf('@');var modifier=modifierIndex<0?null:name.Substring(modifierIndex+1);
            var dot = name.IndexOf('.'); if (dot >= 0) name = name.Substring(0, dot);
            var at = name.IndexOf('@'); if (at >= 0) name = name.Substring(0, at);
            if (name.Equals("C", StringComparison.OrdinalIgnoreCase) || name.Equals("POSIX", StringComparison.OrdinalIgnoreCase)) { invariant=true;continue; }
            name = name.Replace('_', '-');
            var script=modifier is "latin" ? "Latn" : modifier is "cyrillic" ? "Cyrl" : null;
            if(script is not null&&!name.Contains("-"+script))
            { var dash=name.IndexOf('-');name=dash<0?name+"-"+script:name.Substring(0,dash)+"-"+script+name.Substring(dash); }
            try { var culture = CultureInfo.GetCultureInfo(name); if (!culture.Equals(CultureInfo.InvariantCulture)) return culture; }
            catch (CultureNotFoundException) { }
        }
        return invariant?CultureInfo.GetCultureInfo("en"):null;
    }
}

public static class SystemLanguages
{
    private static readonly ConditionalWeakTable<IMxuiApplication, IPlatformSystemLanguageSource> Sources = new();
    internal static void Register(IMxuiApplication app, IPlatformSystemLanguageSource source) => Sources.Add(app, source);
    public static ISystemLanguageSource? For(IMxuiApplication app) => Sources.TryGetValue(app, out var source) ? source : null;
}
