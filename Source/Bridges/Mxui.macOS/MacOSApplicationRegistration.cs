using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.macOS;

/// <summary>All native capabilities supplied by this bridge. Rendering, WebView, Media and
/// printing remain optional extensions. Providers keep their existing lazy startup/ownership.</summary>
public static class MacOSApplicationRegistration
{
    public static ApplicationBuilder UseMacOS(this ApplicationBuilder builder)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UsePlatform("macOS", defaults => defaults
            .UseAdaptivePresentation(options => options.SourceFactory ??= static _ =>
                new AdaptiveEnvironment(new(idiom: AdaptiveIdiom.Desktop)))
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>()
            .UseClipboard<MacOSClipboardPlatform>()
            .UseDragDrop<DragDropProvider>()
            .UseSystemTheme<SystemThemeProvider>()
            .UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseSystemLanguage<SystemLanguageProvider>()
            .UseKeyboard<KeyboardProvider>()
            .UsePointerMonitor<PointerMonitorProvider>()
            .UseExternalOpen<ExternalOpenProvider>()
            .UsePickedFileBookmarks<PickedFileBookmarkProvider>()
            .UseCapability<IMeasureCapability<TextLayoutRequest>, TextMeasurer>()
            .UseCapability<INativeThemeScopePlatform, NativeThemeScopePlatform>()
            .UseCapability<PlatformImageCodec, AppleImageCodec>()
            .UseCapability<IMeasureCapability<ImageSource>, ImageMeasurer>().UseMultiWindow());
}
