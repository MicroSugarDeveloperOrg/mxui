using MicroSugar.Mxui.PlatformPreferences;

namespace MicroSugar.Mxui.GTK4;

internal sealed class Gtk4NativeThemeSession : IDisposable
{
    private const string ThemeProperty = "gtk-theme-name";
    private const string SchemeProperty = "gtk-interface-color-scheme";
    // GTK's theme provider has priority 400. Keep the variant below app and user CSS.
    private const uint ThemeVariantPriority = 401;
    private readonly IMxuiApplication _app;
    private readonly Gtk.Settings _settings;
    private readonly Gdk.Display _display;
    private readonly NativeApplicationThemeSession _session;
    private Gtk.CssProvider? _darkStyles;
    private string? _darkStylesPath;
    private Gio.Resource? _themeResource;
    private string? _themeResourcePath;
    private string? _themeBeforeOverride;
    private Gtk.InterfaceColorScheme? _schemeBeforeOverride;
    private bool _updating, _restoreDisplayTheme, _restoreDisplayScheme;

    internal Gtk4NativeThemeSession(IMxuiApplication app, Gtk.Settings settings)
    {
        _app = app;
        _settings = settings;
        _display = Gdk.Display.GetDefault()!;
        _session = new(app, _ => Update(), Update);
        _settings.OnNotify += OnSettingsChanged;
    }

    private void OnSettingsChanged(GObject.Object sender, GObject.Object.NotifySignalArgs args)
    {
        if (!_updating && args.Pspec?.GetName() is ThemeProperty or SchemeProperty)
            _session.Refresh();
    }

    private void Update()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            var followsSystem = Equals(_app.RequestedThemeVariant, ThemeVariant.Default);
            if (followsSystem) ClearOverrides();

            var name = SystemThemeName();
            var nativeDark = (_schemeBeforeOverride ?? _settings.GtkInterfaceColorScheme) == Gtk.InterfaceColorScheme.Dark;
            if (OperatingSystem.IsLinux())
                GtkSystemThemeBaseline.Observe(name, nativeDark);
            var dark = Equals(_app.ActualThemeVariant, ThemeVariant.Dark);
            if (followsSystem && (!_app.SystemTheme.IsSupported || dark == (GtkSystemThemeBaseline.Resolve(name, nativeDark) == SystemTheme.Dark)))
                return;

            if (OperatingSystem.IsLinux())
            {
                var variant = GtkThemeVariantPolicy.Select(name, dark,
                    value => value == "Adwaita" || GtkThemeVariantPolicy.ThemeFileExists(value, 4, "gtk.css"),
                    value => GtkThemeVariantPolicy.ThemeFileExists(value, 4, "gtk-dark.css"));
                if (variant == name) RestoreThemeName();
                else if (_settings.GtkThemeName != variant)
                {
                    if (_themeBeforeOverride is null)
                    {
                        _themeBeforeOverride = name;
                        _restoreDisplayTheme = ReadDisplayTheme() == name;
                    }
                    _settings.GtkThemeName = variant;
                }
                name = variant;
            }

            KeepThemeResource(name);
            var scheme = dark ? Gtk.InterfaceColorScheme.Dark : Gtk.InterfaceColorScheme.Light;
            if (_settings.GtkInterfaceColorScheme != scheme)
            {
                if (_schemeBeforeOverride is null)
                {
                    var previous = _settings.GtkInterfaceColorScheme;
                    using var displayScheme = new GObject.Value((Enum)previous);
                    _restoreDisplayScheme = _display.GetSetting(SchemeProperty, displayScheme)
                        ? displayScheme.GetEnum<Gtk.InterfaceColorScheme>() == previous
                        : previous is Gtk.InterfaceColorScheme.Unsupported or Gtk.InterfaceColorScheme.Default;
                    _schemeBeforeOverride = previous;
                }
                _settings.GtkInterfaceColorScheme = scheme;
            }
            // Legacy installed themes may place their dark palette in a separate file.
            var stylesheet = dark ? GtkThemeVariantPolicy.FindThemeFile(name, 4, "gtk-dark.css") : null;
            if (stylesheet != _darkStylesPath)
            {
                RemoveDarkStyles();
                if (stylesheet is not null)
                {
                    _darkStyles = Gtk.CssProvider.New();
                    _darkStyles.PrefersColorScheme = scheme;
                    _darkStyles.LoadFromPath(stylesheet);
                    Gtk.StyleContext.AddProviderForDisplay(_display, _darkStyles, ThemeVariantPriority);
                    _darkStylesPath = stylesheet;
                }
            }
        }
        finally { _updating = false; }
    }

    private string SystemThemeName()
        => _themeBeforeOverride is { } original
            ? (_restoreDisplayTheme ? ReadDisplayTheme() ?? original : original)
            : _settings.GtkThemeName ?? "Adwaita";

    private string? ReadDisplayTheme()
    {
        using var value = new GObject.Value(GObject.Type.String);
        return _display.GetSetting(ThemeProperty, value) ? value.GetString() : null;
    }

    private void RestoreThemeName()
    {
        if (_themeBeforeOverride is not { } original) return;
        _themeBeforeOverride = null;
        if (_restoreDisplayTheme) _settings.ResetProperty(ThemeProperty);
        else if (_settings.GtkThemeName != original) _settings.GtkThemeName = original;
    }

    private void KeepThemeResource(string name)
    {
        // GTK 4.22 can unregister its theme bundle while reparsing CSS for a
        // color-scheme change. Keep resource imports available across the reparse.
        var path = GtkThemeVariantPolicy.FindThemeFile(name, 4, "gtk.gresource");
        if (path == _themeResourcePath) return;
        ReleaseThemeResource();
        if (path is null) return;
        try
        {
            _themeResource = Gio.Resource.Load(path);
            _themeResource.Register();
            _themeResourcePath = path;
        }
        catch (GLib.GException ex)
        {
            // GTK handles unreadable theme bundles through its own CSS diagnostics.
            ex.Dispose();
        }
    }

    private void ReleaseThemeResource()
    {
        _themeResource?.Unregister();
        _themeResource?.Dispose();
        _themeResource = null;
        _themeResourcePath = null;
    }

    private void RemoveDarkStyles()
    {
        if (_darkStyles is null) return;
        Gtk.StyleContext.RemoveProviderForDisplay(_display, _darkStyles);
        _darkStyles.Dispose();
        _darkStyles = null;
        _darkStylesPath = null;
    }

    private void ClearOverrides()
    {
        RemoveDarkStyles();
        RestoreThemeName();
        if (_schemeBeforeOverride is not { } original) return;
        _schemeBeforeOverride = null;
        KeepThemeResource(_settings.GtkThemeName ?? "Adwaita");
        if (_restoreDisplayScheme) _settings.ResetProperty(SchemeProperty);
        else if (_settings.GtkInterfaceColorScheme != original) _settings.GtkInterfaceColorScheme = original;
    }

    public void Dispose()
    {
        _settings.OnNotify -= OnSettingsChanged;
        _session.Dispose();
        ClearOverrides();
        // Let the toolkit's own provider take back ownership before we release our copy.
        if (_themeResource is not null) _settings.Notify(ThemeProperty);
        ReleaseThemeResource();
    }
}
