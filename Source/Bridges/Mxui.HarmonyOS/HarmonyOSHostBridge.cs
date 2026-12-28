using System.Reflection;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Versioned C-ABI v1 handshake contracts between the thin C++ HarmonyOS host
/// (libmxui_ohos_host.so) and the NativeAOT managed library (libmxui_app.so).
/// All strings are borrowed UTF-8 pointers valid only for the duration of the call.
/// </summary>
public static class HarmonyOSAbiConstants
{
    public const uint AbiVersion = 1;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MxuiOhosHostApiV1
{
    public uint AbiVersion;
    public uint StructSize;

    public delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<void*, void>, void*, void> PostToUiThread;
    public delegate* unmanaged[Cdecl]<int> IsUiThread;

    public delegate* unmanaged[Cdecl]<long, int, int, uint, int, int> SetWindowSystemBars;
    public delegate* unmanaged[Cdecl]<long, int*, int*, int*, int*, int*, int> GetWindowAvoidArea;
    public delegate* unmanaged[Cdecl]<long, int*, int*, float*, int> GetWindowMetrics;

    public delegate* unmanaged[Cdecl]<long, int, byte*, int> OpenFileDialogAsync;
    public delegate* unmanaged[Cdecl]<long, byte*, int> ShowMessageBoxAsync;
    public delegate* unmanaged[Cdecl]<byte*, int> ExternalOpenUri;
    public delegate* unmanaged[Cdecl]<int*, float*, byte*, int, int> GetSystemConfig;
    public delegate* unmanaged[Cdecl]<int, byte*, byte*, void> LogMessage;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MxuiOhosManagedCallbacksV1
{
    public uint AbiVersion;
    public uint StructSize;

    public delegate* unmanaged[Cdecl]<long, void*, int, int, float, void> OnWindowStageCreated;
    public delegate* unmanaged[Cdecl]<long, int, int, float, void> OnWindowSizeChanged;
    public delegate* unmanaged[Cdecl]<long, int, int, int, int, int, void> OnAvoidAreaChanged;
    public delegate* unmanaged[Cdecl]<long, int, void> OnWindowFocusChanged;
    public delegate* unmanaged[Cdecl]<long, void> OnWindowStageDestroyed;
    public delegate* unmanaged[Cdecl]<void> OnForeground;
    public delegate* unmanaged[Cdecl]<void> OnBackground;
    public delegate* unmanaged[Cdecl]<void> OnAbilityDestroyed;
    public delegate* unmanaged[Cdecl]<long, int*, void> OnBackPressed;
    public delegate* unmanaged[Cdecl]<int, float, byte*, void> OnConfigChanged;
    public delegate* unmanaged[Cdecl]<long, int, byte*, void> OnAsyncResult;
}

/// <summary>
/// Process-level HarmonyOS host state. Windows are keyed by windowId rather than
/// stored as a single global slot so Phase 4 multi-window can reuse the same model.
/// </summary>
public static unsafe class HarmonyOSContext
{
    private static MxuiOhosHostApiV1 _hostApi;
    private static bool _hasHostApi;

    private static SynchronizationContext? _uiSynchronizationContext;

    public static HarmonyOSWindowRegistry Windows { get; } = new();
    public static ApplicationShutdownCallbacks? ShutdownCallbacks { get; set; }
    /// <summary>Null when the host cannot observe system accessibility state.</summary>
    public static bool? IsAccessibilityEnabled { get; set; }
    private static float _fontScale = 1;
    internal static event Action? PreferencesChanged;
    internal static HardwareKeyboardPresence KeyboardPresence { get; private set; }
    internal static event Action? KeyboardChanged;
    internal static bool? ReducedMotion { get; private set; }
    public static float SystemFontScale
    {
        get => _fontScale;
        set
        {
            if (!float.IsFinite(value) || value <= 0 || _fontScale == value) return;
            _fontScale = value;
            PreferencesChanged?.Invoke();
        }
    }

    internal static AdaptiveEnvironmentSnapshot Device { get; private set; } = new(AdaptivePlatform.HarmonyOS, host: "HarmonyOS");
    internal static event Action<AdaptiveEnvironmentSnapshot>? DeviceChanged;
    public static void NotifyDeviceChanged(HarmonyOSDeviceFormFactor form, double widthVp, int foldMode, bool pointer, bool? reducedMotion = null,
        HardwareKeyboardPresence keyboard = HardwareKeyboardPresence.Unknown)
    {
        if (KeyboardPresence != keyboard)
        {
            KeyboardPresence = keyboard;
            KeyboardChanged?.Invoke();
        }
        if (ReducedMotion != reducedMotion)
        {
            ReducedMotion = reducedMotion;
            PreferencesChanged?.Invoke();
        }
        var next = AdaptiveEnvironmentProvider.Classify(form, widthVp, foldMode, pointer);
        if (Device == next) return;
        Device = next;
        DeviceChanged?.Invoke(next);
    }
    public static bool HasHostApi => Volatile.Read(ref _hasHostApi);
    internal static WeakReference<SystemThemeProvider>? ActiveThemeProvider { get; set; }

    public static void NotifyColorModeChanged(int colorMode)
    {
        if (ApplicationColorMode.Receive(colorMode) is { } theme && ActiveThemeProvider?.TryGetTarget(out var provider) == true)
            provider.NotifyChanged(theme);
    }

    internal static WeakReference<SystemLanguageProvider>? ActiveLanguageProvider { get; set; }

    public static void NotifyLanguageChanged()
    {
        if (ActiveLanguageProvider is { } wr && wr.TryGetTarget(out var provider))
            provider.NotifyLanguageChanged();
    }

    public static ref readonly MxuiOhosHostApiV1 HostApi
    {
        get
        {
            if (!HasHostApi)
                throw new InvalidOperationException("HarmonyOS host API has not been initialized.");
            return ref _hostApi;
        }
    }

    /// <param name="hostApi">Function table supplied by the native host.</param>
    /// <param name="assets">Assembly whose embedded resources back <c>ImageSource.FromAsset</c>. Other names use HAP rawfile.</param>
    public static void SetHostApi(in MxuiOhosHostApiV1 hostApi, Assembly? assets = null)
    {
        if (hostApi.AbiVersion != HarmonyOSAbiConstants.AbiVersion ||
            hostApi.StructSize < (uint)sizeof(MxuiOhosHostApiV1))
            throw new InvalidOperationException("Incompatible MxuiOhosHostApiV1 ABI header.");
        _hostApi = hostApi;
        HarmonyOSArkUI.OpenImageAsset = assets is null ? null : assets.GetManifestResourceStream;
        Volatile.Write(ref _hasHostApi, true);
    }

    /// <summary>Gives managed code the files of the HAP's rawfile folder. The host calls it on the UI thread.</summary>
    /// <param name="env">The napi environment.</param>
    /// <param name="resourceManager">The napi value of the ability's resource manager.</param>
    public static void SetResourceManager(nint env, nint resourceManager) => OhosRawFile.Initialize(env, resourceManager);

    /// <summary>The user pressed on a window that a dialog blocks. The host reports it from the layer that covers the window.</summary>
    public static void RedirectBlockedInput(long windowId)
    {
        if (Windows.TryGet(windowId, out var window)) window?.RedirectInput();
    }

    public readonly struct UiSynchronizationContextScope : IDisposable
    {
        private readonly SynchronizationContext? _previous;
        private readonly bool _active;

        internal UiSynchronizationContextScope(SynchronizationContext? previous)
        {
            _previous = previous;
            _active = true;
        }

        public void Dispose()
        {
            if (_active)
                SynchronizationContext.SetSynchronizationContext(_previous);
        }
    }

    internal static void SetUiSynchronizationContext(SynchronizationContext? context)
        => Volatile.Write(ref _uiSynchronizationContext, context);

    /// <summary>Restores the active UI-thread <see cref="SynchronizationContext"/> for a native callback executing on
    /// the HarmonyOS UI thread. Returns a no-op scope off the UI thread or when already active.</summary>
    public static UiSynchronizationContextScope EnterUiSynchronizationContext()
    {
        var context = Volatile.Read(ref _uiSynchronizationContext);
        if (context is null || !HasHostApi || _hostApi.IsUiThread is null || _hostApi.IsUiThread() == 0)
            return default;
        var previous = SynchronizationContext.Current;
        if (ReferenceEquals(previous, context))
            return default;
        SynchronizationContext.SetSynchronizationContext(context);
        return new UiSynchronizationContextScope(previous);
    }

    internal static void ResetForTests()
    {
        _hostApi = default;
        HarmonyOSArkUI.OpenImageAsset = null;
        Volatile.Write(ref _hasHostApi, false);
        _uiSynchronizationContext = null;
        ShutdownCallbacks = null;
        ActiveThemeProvider = null;
        ApplicationColorMode.ResetForTests();
        ActiveLanguageProvider = null;
        _fontScale = 1;
        KeyboardPresence = HardwareKeyboardPresence.Unknown;
        ReducedMotion = null;
        Device = new(AdaptivePlatform.HarmonyOS, host: "HarmonyOS");
        Windows.Clear();
    }
}
