namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Toolkit appearance policy; system facts still belong to the platform provider.</summary>
internal sealed class NativeApplicationThemeSession : IDisposable
{
    private readonly IMxuiApplication _app;
    private readonly Action<ThemeVariant> _apply;
    private readonly Action? _restoreSystem;
    private bool _disposed;
    public NativeApplicationThemeSession(IMxuiApplication app, Action<ThemeVariant> apply, Action? restoreSystem = null)
    {
        _app = app; _apply = apply; _restoreSystem = restoreSystem;
        try
        {
            app.RequestedThemeVariantChanged += RequestedChanged;
            app.SystemTheme.Changed += SystemChanged;
            Refresh();
        }
        catch { Dispose(); throw; }
    }
    private void RequestedChanged(object? sender, EventArgs args) => Schedule();
    private void SystemChanged(object? sender, ThemeChangedEventArgs args) => Schedule();
    private void Schedule()
    {
        if (_disposed) return;
        if (_app.Dispatcher.IsInvokeRequired) _app.Dispatcher.Invoke(Refresh); else Refresh();
    }
    public void Refresh()
    {
        if (_disposed) return;
        if (!Equals(_app.RequestedThemeVariant, ThemeVariant.Default) || _app.SystemTheme.IsSupported) _apply(_app.ActualThemeVariant);
        else _restoreSystem?.Invoke();
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _app.RequestedThemeVariantChanged -= RequestedChanged;
        _app.SystemTheme.Changed -= SystemChanged;
    }
}
