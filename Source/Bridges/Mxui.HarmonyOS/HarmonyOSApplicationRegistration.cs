using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Registers HarmonyOS 5.0 core platform services. Rendering, WebView, Media,
/// Scan, and Printing remain optional extension bridges.
/// </summary>
public static class HarmonyOSApplicationRegistration
{
    public static ApplicationBuilder UseHarmonyOS(this ApplicationBuilder builder)
    {
        HarmonyOSArkUI.Backend ??= NativeOhosArkUINodeBackend.TryCreate();
        return (builder ?? throw new ArgumentNullException(nameof(builder))).UsePlatform("HarmonyOS", defaults => defaults
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>()
            .UseSystemTheme<SystemThemeProvider>()
            .UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseKeyboard<KeyboardProvider>()
            .UsePickedFileBookmarks<PickedFileBookmarkProvider>()
            .UseDragDrop<DragDropProvider>()
            .UseSystemLanguage<SystemLanguageProvider>()
            .UseClipboard<HarmonyOSClipboardPlatform>()
            .UseAdaptivePresentation(options => options.SourceFactory ??= static app => new AdaptiveEnvironmentProvider(app))
            .UsePointerMonitor<PointerMonitorProvider>()
            .UseExternalOpen<ExternalOpenProvider>()
            .UseCapability<IMeasureCapability<TextLayoutRequest>, OhosTextMeasurer>()
            .UseCapability<IMeasureCapability<ImageSource>, OhosImageMeasurer>()
            .UseCapability<PlatformImageCodec, OhosImageCodec>()
            .UseSingleWindow());
    }
}
