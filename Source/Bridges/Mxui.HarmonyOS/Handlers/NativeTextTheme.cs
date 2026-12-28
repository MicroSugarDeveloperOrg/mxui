using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Colors of native text that the application gave no color. The system's own default follows the system,
/// not the theme that the application chose, and can be unreadable on its background.</summary>
internal sealed class NativeTextTheme : IDisposable
{
    internal interface ITarget { void ApplyTheme(); }

    private readonly WeakReference<ITarget> _target;
    private readonly IMxuiApplication _app;
    private readonly ISystemThemeProvider _system;

    private NativeTextTheme(ITarget target, IMxuiApplication app, ISystemThemeProvider system)
    {
        (_target, _app, _system) = (new(target), app, system);
        app.RequestedThemeVariantChanged += Changed;
        system.Changed += SystemChanged;
    }

    internal static bool IsDark => MxuiApplication.IsInitialized &&
        Equals(MxuiApplication.SharedApplication.ActualThemeVariant, ThemeVariant.Dark);
    /// <summary>The colors in an area with its own light or dark variant, or those of the application for null.
    /// <c>Input</c> is what the system itself draws behind a text input.</summary>
    internal static (Color Text, Color Placeholder, Color Input) Colors(ThemeVariant? scope)
        => (scope is null ? IsDark : scope.Equals(ThemeVariant.Dark))
            ? (Color.FromArgb(255, 226, 232, 240), Color.FromArgb(153, 226, 232, 240), Color.FromArgb(51, 255, 255, 255))
            : (Color.FromArgb(255, 0, 0, 0), Color.FromArgb(153, 0, 0, 0), Color.FromArgb(12, 0, 0, 0));

    internal static NativeTextTheme? Follow(ITarget target)
        => MxuiApplication.IsInitialized && MxuiApplication.SharedApplication is { SystemTheme: { } system } app
            ? new(target, app, system) : null;

    // The application outlives its views and must not hold the page of a text that nobody disposed.
    private void Changed(object? sender, EventArgs e)
    {
        if (_target.TryGetTarget(out var target)) _app.Dispatcher.Invoke(target.ApplyTheme);
        else Dispose();
    }

    private void SystemChanged(object? sender, ThemeChangedEventArgs e) => Changed(sender, e);

    public void Dispose()
    {
        _app.RequestedThemeVariantChanged -= Changed;
        _system.Changed -= SystemChanged;
    }
}
