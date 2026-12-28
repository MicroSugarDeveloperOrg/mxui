using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK4;

/// <summary>All native capabilities supplied by this bridge. Rendering, WebView, Media and
/// printing remain optional extensions. Providers keep their existing lazy startup/ownership.</summary>
public static class GTK4ApplicationRegistration
{
    public static ApplicationBuilder UseGTK4(this ApplicationBuilder builder)
        => UseGTK4(builder, null);

    /// <summary>Registers GTK4 with a Linux application ID that matches the desktop entry filename.</summary>
    public static ApplicationBuilder UseGTK4(this ApplicationBuilder builder, string? applicationId)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UsePlatform("GTK4", defaults => defaults
            .UseAdaptivePresentation(options => options.SourceFactory ??= static _ =>
                new AdaptiveEnvironment(new(idiom: AdaptiveIdiom.Desktop)))
            .Use(() => new ApplicationLifeCycle(applicationId))
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>()
            .UseClipboard<Gtk4ClipboardPlatform>()
            .UseDragDrop<DragDropProvider>()
            .UseSystemTheme<SystemThemeProvider>()
            .UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseSystemLanguage<SystemLanguageProvider>()
            .UseKeyboard<KeyboardProvider>()
            .UsePointerMonitor<PointerMonitorProvider>()
            .UseExternalOpen<ExternalOpenProvider>()
            .UsePickedFileBookmarks<PickedFileBookmarkProvider>()
            .UseCapability<IMeasureCapability<TextLayoutRequest>, TextMeasurer>()
            .UseCapability<PlatformImageCodec, PixbufImageCodec>()
            .UseCapability<IMeasureCapability<ImageSource>, ImageMeasurer>().UseMultiWindow());
}
