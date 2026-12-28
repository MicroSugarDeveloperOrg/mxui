using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.WinForms;

/// <summary>All native capabilities supplied by this bridge. Rendering, WebView, Media and
/// printing remain optional extensions. Providers keep their existing lazy startup/ownership.</summary>
public static class WinFormsApplicationRegistration
{
    public static ApplicationBuilder UseWinForms(this ApplicationBuilder builder)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UsePlatform("WinForms", defaults => defaults
            .UseAdaptivePresentation(options => options.SourceFactory ??= static _ =>
                new AdaptiveEnvironment(new(idiom: AdaptiveIdiom.Desktop)))
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>()
            .UseClipboard<ClipboardPlatform>()
            .UseDragDrop<DragDropProvider>()
            .UseSystemTheme<SystemThemeProvider>()
            .UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseSystemLanguage<SystemLanguageProvider>()
            .UseKeyboard<KeyboardProvider>()
            .UsePointerMonitor<PointerMonitorProvider>()
            .UseExternalOpen<ExternalOpenProvider>()
            .UsePickedFileBookmarks<PickedFileBookmarkProvider>()
            .UseCapability<IMeasureCapability<TextLayoutRequest>, TextMeasurer>()
            .UseCapability<IMeasureCapability<ImageSource>, ImageMeasurer>()
            .UseCapability<PlatformImageCodec, MicroSugar.Mxui.Imaging.Wic.WicImageCodec>().UseMultiWindow());
    /// <summary>Compatibility spelling of UseWinForms.</summary>
    public static ApplicationBuilder UseWinform(this ApplicationBuilder builder) => builder.UseWinForms();
}
