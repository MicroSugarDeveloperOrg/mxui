using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.iOS;

/// <summary>All native capabilities supplied by this bridge. Rendering, WebView, Media and
/// printing remain optional extensions. Providers keep their existing lazy startup/ownership.</summary>
public static class IOSApplicationRegistration
{
    public static ApplicationBuilder UseIOS(this ApplicationBuilder builder)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UsePlatform("iOS", defaults => defaults
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>()
            .UseClipboard<IOSClipboardPlatform>()
            .UseDragDrop<DragDropProvider>()
            .UseSystemTheme<SystemThemeProvider>()
            .UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseAdaptivePresentation(options => options.SourceFactory ??= static app => new AdaptiveEnvironmentProvider(app))
            .UseSystemLanguage<SystemLanguageProvider>()
            .UseKeyboard<KeyboardProvider>()
            .UsePointerMonitor<PointerMonitorProvider>()
            .UseExternalOpen<ExternalOpenProvider>()
            .UsePickedFileBookmarks<PickedFileBookmarkProvider>()
            .UseCapability<IMeasureCapability<TextLayoutRequest>, TextMeasurer>()
            .UseCapability<INativeThemeScopePlatform, NativeThemeScopePlatform>()
            .UseCapability<PlatformImageCodec, AppleImageCodec>()
            .UseCapability<IMeasureCapability<ImageSource>, ImageMeasurer>().UseSingleWindow());
}
