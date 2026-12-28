namespace MicroSugar.Mxui;

// A separate native tree inherits the system until the app requests a concrete appearance.
// Only undo overrides we installed. A local NativeThemeScope further down still wins.
internal sealed class AppleApplicationAppearance : IDisposable
{
    private readonly Action<bool?> _applyDark;
    private readonly IDisposable? _subscription;
    private IMxuiApplication? _app;
    private bool? _applied;
    private bool? _backgroundDark;

    internal AppleApplicationAppearance(Action<bool?> applyDark)
    {
        _applyDark = applyDark;
        if (!MxuiApplication.IsInitialized) return;
        _app = MxuiApplication.SharedApplication;
        _subscription = new Data.WeakEventSubscription<IMxuiApplication, AppleApplicationAppearance>(_app, this,
            static (app, handler) => app.RequestedThemeVariantChanged += handler,
            static (app, handler) => app.RequestedThemeVariantChanged -= handler,
            static (appearance, _, _) => appearance.OnChanged());
        Refresh();
    }

    internal static bool? RequestedDark
    {
        get
        {
            if (!MxuiApplication.IsInitialized) return null;
            var theme = MxuiApplication.SharedApplication.RequestedThemeVariant;
            if (theme.Equals(ThemeVariant.Dark)) return true;
            if (theme.Equals(ThemeVariant.Light)) return false;
            return null;
        }
    }

    internal void SetBackgroundDark(bool? dark)
    {
        _backgroundDark = dark;
        Refresh();
    }

    private void Refresh()
    {
        bool? dark = _backgroundDark ?? RequestedDark;
        if (dark == _applied) return;
        _applied = dark;
        _applyDark(dark);
    }

    private void OnChanged()
    {
        if (_app is not { } app) return;
        if (app.Dispatcher.IsInvokeRequired)
            app.Dispatcher.Invoke(() => { if (_app == app) Refresh(); });
        else Refresh();
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _app = null;
        if (_applied.HasValue) _applyDark(null);
        _applied = null;
    }
}
