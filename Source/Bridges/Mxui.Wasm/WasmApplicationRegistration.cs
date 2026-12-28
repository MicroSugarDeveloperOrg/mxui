using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm;

public static class WasmApplicationRegistration
{
    public const string CoreInitializationKey = "Mxui.Wasm.Core";
    public static ApplicationInitialization CoreInitialization(string moduleUrl = "/Mxui.Wasm/mxui.js")
        => new(CoreInitializationKey, async (_, cancellation) =>
            { await JSHost.ImportAsync("mxui", moduleUrl, cancellation); },
            ApplicationInitializationStage.BeforePlatform, moduleUrl);

    /// <summary>Declare the browser lifecycle/DOM bridge. Loading is awaited by RunAsync, not Use or Build.</summary>
    public static ApplicationBuilder UseWasm(this ApplicationBuilder builder, string moduleUrl = "/Mxui.Wasm/mxui.js")
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UsePlatform("Wasm:" + moduleUrl, defaults => defaults
            .UseWasmCore(moduleUrl).UseDispatcher<MxuiDispatcher>().UseDisplays<DisplayProvider>()
            .UseClipboard<ClipboardPlatform>().UseDragDrop<DragDropProvider>()
            .UseSystemTheme<SystemThemeProvider>().UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseAdaptivePresentation(options => options.SourceFactory ??= static app => new AdaptiveEnvironmentProvider(app))
            .UseSystemLanguage<SystemLanguageProvider>()
            .UseKeyboard<KeyboardProvider>().UsePointerMonitor<PointerMonitorProvider>()
            .UseExternalOpen<ExternalOpenProvider>()
            .UseCapability<IMeasureCapability<TextLayoutRequest>, TextMeasurer>()
            .UseCapability<INativeThemeScopePlatform, NativeThemeScopePlatform>()
            .UseCapability<PlatformImageCodec, BrowserImageCodec>()
            .UseCapability<IMeasureCapability<ImageSource>, ImageMeasurer>());
    /// <summary>Minimal DOM/lifecycle registration for applications composing individual native capabilities.</summary>
    public static ApplicationBuilder UseWasmCore(this ApplicationBuilder builder, string moduleUrl = "/Mxui.Wasm/mxui.js")
        => builder.Use(() => new ApplicationLifeCycle(moduleUrl))
            .UseViewHandler(() => new ViewHandlerProvider()).UseSingleWindow();
}
