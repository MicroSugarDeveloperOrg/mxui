using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Built-in resource variant names used by the light/dark theme policy.</summary>
public static class DrawingThemeVariants
{
    public const string Light = "light";
    public const string Dark = "dark";
}

/// <summary>How one drawing root chooses its theme variant.</summary>
public enum DrawingThemePreference { System, Light, Dark }

/// <summary>
/// Owns one theme contribution on a drawing root. A local ThemeVariant on the root or a descendant
/// can override it; removing that local value restores system or manually selected inheritance.
/// </summary>
public sealed class DrawingThemeSession : IDisposable
{
    private readonly DrawingElement _root;
    private readonly ISystemThemeProvider? _systemTheme;
    private readonly IMxuiDispatcher? _dispatcher;
    private readonly object _providerToken = new();
    private bool _disposed;
    private DrawingThemePreference _preference;

    public DrawingThemePreference Preference
    {
        get => _preference;
        set
        {
            if (value is not (DrawingThemePreference.System or DrawingThemePreference.Light or DrawingThemePreference.Dark))
                throw new ArgumentOutOfRangeException(nameof(value));
            if (_disposed) throw new ObjectDisposedException(nameof(DrawingThemeSession));
            if (_preference == value) return;
            if (_preference == DrawingThemePreference.System && _systemTheme is not null)
                _systemTheme.Changed -= SystemThemeChanged;
            _preference = value;
            if (_preference == DrawingThemePreference.System && _systemTheme is not null)
                _systemTheme.Changed += SystemThemeChanged;
            Refresh();
        }
    }

    public DrawingThemeSession(DrawingElement root, ISystemThemeProvider? systemTheme = null,
        IMxuiDispatcher? dispatcher = null, DrawingThemePreference preference = DrawingThemePreference.System)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
        if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
        _systemTheme = systemTheme;
        _dispatcher = dispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
        if (preference is not (DrawingThemePreference.System or DrawingThemePreference.Light or DrawingThemePreference.Dark))
            throw new ArgumentOutOfRangeException(nameof(preference));
        _preference = preference;
        root.Disposed += RootDisposed;
        try
        {
            if (preference == DrawingThemePreference.System && systemTheme is not null)
                systemTheme.Changed += SystemThemeChanged;
            Refresh();
        }
        catch { Dispose(); throw; }
    }

    private void RootDisposed(object? sender, EventArgs e) => Dispose();

    private void SystemThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        if (_disposed || _preference != DrawingThemePreference.System) return;
        void ApplyChange()
        {
            if (!_disposed && !_root.IsDisposed && _preference == DrawingThemePreference.System)
                Refresh();
        }
        if (_dispatcher is { IsInvokeRequired: true }) _dispatcher.Invoke(ApplyChange);
        else ApplyChange();
    }

    private void Refresh()
    {
        if (_disposed || _root.IsDisposed) return;
        var variant = _preference switch
        {
            DrawingThemePreference.Dark => DrawingThemeVariants.Dark,
            DrawingThemePreference.Light => DrawingThemeVariants.Light,
            _ => _systemTheme?.GetCurrentTheme() == SystemTheme.Dark
                ? DrawingThemeVariants.Dark : DrawingThemeVariants.Light
        };
        Apply(variant);
    }

    private void Apply(string variant)
    {
        using var update = (DrawingTree.GetVisualTreeRoot(_root) as DrawingScene)?.BeginUpdate();
        using var styles = DrawingStyles.BeginUpdate();
        _root.SetValueFromProvider(DrawingElement.ThemeVariantProperty,
            variant, BindableValuePriority.Theme, _providerToken);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _root.Disposed -= RootDisposed;
        if (_systemTheme is not null && _preference == DrawingThemePreference.System)
            _systemTheme.Changed -= SystemThemeChanged;
        if (!_root.IsDisposed)
            _root.ClearValueFromProvider(DrawingElement.ThemeVariantProperty, _providerToken);
    }
}
