using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.HarmonyOS;

// Linked into the NativeAOT entry assembly so its exports are visible to dlsym.
internal static unsafe partial class HarmonyOSEntryPoint
{
    private static IMxuiApplication? _app;
    private static ApplicationLifeCycle? _lifeCycle;

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_bootstrap", CallConvs = [typeof(CallConvCdecl)])]
    public static int Bootstrap(
        MxuiOhosHostApiV1* hostApi,
        byte* tempDirUtf8,
        byte* filesDirUtf8,
        MxuiOhosManagedCallbacksV1* outCallbacks)
    {
        try
        {
            if (hostApi is null || outCallbacks is null)
                return -1;

            HarmonyOSContext.SetHostApi(in *hostApi, typeof(HarmonyOSEntryPoint).Assembly);

            outCallbacks->AbiVersion = HarmonyOSAbiConstants.AbiVersion;
            outCallbacks->StructSize = (uint)sizeof(MxuiOhosManagedCallbacksV1);
            outCallbacks->OnWindowStageCreated = &OnWindowStageCreated;
            outCallbacks->OnWindowSizeChanged = &OnWindowSizeChanged;
            outCallbacks->OnAvoidAreaChanged = &OnAvoidAreaChanged;
            outCallbacks->OnWindowFocusChanged = &OnWindowFocusChanged;
            outCallbacks->OnWindowStageDestroyed = &OnWindowStageDestroyed;
            outCallbacks->OnForeground = &OnForeground;
            outCallbacks->OnBackground = &OnBackground;
            outCallbacks->OnAbilityDestroyed = &OnAbilityDestroyed;
            outCallbacks->OnBackPressed = &OnBackPressed;
            outCallbacks->OnConfigChanged = &OnConfigChanged;
            outCallbacks->OnAsyncResult = &OnAsyncResult;

            _app = CreateApplication();
            _lifeCycle = _app.LifeCycle as ApplicationLifeCycle;

            Log(1, $"Bootstrap OK. ArkUI backend attached={HarmonyOSArkUI.Backend is not null}");
            return 0;
        }
        catch (Exception ex)
        {
            Log(3, $"Bootstrap exception: {ex}");
            return -99;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWindowStageCreated(long windowId, void* nodeContent, int widthPx, int heightPx, float density)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (_lifeCycle == null || nodeContent == null) return;
            bool start = _lifeCycle.AttachStage(windowId, (nint)nodeContent, widthPx, heightPx, density);
            // Reattaching NodeContent does not restart the application.
            if (!start && HarmonyOSContext.Windows.Primary?.WindowId != windowId) return;
            Log(1, $"WindowStageCreated id={windowId} content=0x{(nuint)nodeContent:x} size={widthPx}x{heightPx} density={density:F2}");

            if (_app is not null)
            {
                if (!start) return;
                _ = _app.RunAsync().ContinueWith(t =>
                {
                    if (t.Exception is not null)
                    {
                        HarmonyOSErrors.Report(t.Exception, "RunAsync");
                    }
                    else
                    {
                        Log(1, "RunAsync completed.");
                    }
                });
            }
        }
        catch (Exception ex)
        {
            HarmonyOSErrors.Report(ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWindowSizeChanged(long windowId, int widthPx, int heightPx, float density)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (HarmonyOSContext.Windows.TryGet(windowId, out var window) && window is not null)
                window.UpdateMetrics(widthPx, heightPx, density);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAvoidAreaChanged(long windowId, int leftPx, int topPx, int rightPx, int bottomPx, int imeBottomPx)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (HarmonyOSContext.Windows.TryGet(windowId, out var window))
                window?.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(leftPx, topPx, rightPx, bottomPx, imeBottomPx));
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWindowFocusChanged(long windowId, int focused)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { _lifeCycle?.NotifyFocus(windowId, focused != 0); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWindowStageDestroyed(long windowId)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            _lifeCycle?.DetachStage(windowId);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnForeground()
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { _lifeCycle?.NotifyForeground(); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnBackground()
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { _lifeCycle?.NotifyBackground(); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAbilityDestroyed()
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            _lifeCycle?.NotifyDestroyed();
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
        finally
        {
            _lifeCycle = null;
            _app = null;
            HostExtensionBridge.Reset();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnBackPressed(long windowId, int* outHandled)
    {
        if (outHandled is null) return;
        *outHandled = 0;
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (HarmonyOSContext.Windows.TryGet(windowId, out var window) && window?.RequestBack() == true)
                *outHandled = 1;
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnConfigChanged(int colorMode, float fontScale, byte* langUtf8)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (fontScale > 0f)
                HarmonyOSContext.SystemFontScale = fontScale;
            HarmonyOSContext.NotifyColorModeChanged(colorMode);
            HarmonyOSContext.NotifyLanguageChanged();
            string? lang = langUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)langUtf8);
            Log(1, $"ConfigChanged colorMode={colorMode} fontScale={fontScale:F2} lang={lang ?? ""}");
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAsyncResult(long requestId, int statusCode, byte* payloadJsonUtf8)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            HarmonyOSAsyncRequests.CompleteFromUtf8(requestId, statusCode, payloadJsonUtf8);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    private static void Log(int level, string message)
    {
        if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.LogMessage is null) return;
        byte[] tag = Encoding.UTF8.GetBytes(LogTag + "\0");
        byte[] msg = Encoding.UTF8.GetBytes(message + "\0");
        fixed (byte* t = tag)
        fixed (byte* m = msg)
        {
            HarmonyOSContext.HostApi.LogMessage(level, t, m);
        }
    }
}
