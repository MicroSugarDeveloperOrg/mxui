using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.HarmonyOS;

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MxuiOhosExtApiV1
{
    public uint AbiVersion;
    public uint StructSize;
    public delegate* unmanaged[Cdecl]<byte*, int> ClipboardSetText;
    public delegate* unmanaged[Cdecl]<byte*, int, int> ClipboardGetText;
    public delegate* unmanaged[Cdecl]<byte*, long, byte*, int> WebCommand;
}

internal static unsafe partial class HostExtensionBridge
{
    private static MxuiOhosExtApiV1 _ext;
    private static bool _hasExt;
    static partial void RegisterWebView();
    static partial void ResetWebView();

    internal static void Reset()
    {
        Volatile.Write(ref _hasExt, false);
        _ext = default;
        HarmonyOSClipboard.Backend = null;
        HarmonyOSHostCommands.Send = null;
        HarmonyOSContext.IsAccessibilityEnabled = null;
        ResetWebView();
    }

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_resources", CallConvs = [typeof(CallConvCdecl)])]
    public static void Resources(nint env, nint manager)
    {
        try { HarmonyOSContext.SetResourceManager(env, manager); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_accessibility_state", CallConvs = [typeof(CallConvCdecl)])]
    public static void AccessibilityState(int enabled) => HarmonyOSContext.IsAccessibilityEnabled = enabled != 0;

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_device", CallConvs = [typeof(CallConvCdecl)])]
    public static void Device(int form, double widthVp, int fold, int pointer, int motion, int keyboard)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            HarmonyOSContext.NotifyDeviceChanged((HarmonyOSDeviceFormFactor)form, widthVp, fold, pointer != 0,
                motion < 0 ? null : motion != 0, keyboard switch
                {
                    0 => HardwareKeyboardPresence.Absent,
                    1 => HardwareKeyboardPresence.Present,
                    _ => HardwareKeyboardPresence.Unknown
                });
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_drop", CallConvs = [typeof(CallConvCdecl)])]
    public static int Drop(long windowId, int phase, double x, double y, nint text, nint html, nint files, int modifiers)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            return HarmonyOSContext.Windows.TryGet(windowId, out var window) && window?.RouteDrag(phase, x, y,
                Marshal.PtrToStringUTF8(text), Marshal.PtrToStringUTF8(html),
                Marshal.PtrToStringUTF8(files)?.Split('\n', StringSplitOptions.RemoveEmptyEntries), (MicroSugar.Mxui.Input.ModifierKeys)modifiers) == true ? 1 : 0;
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_window_opened", CallConvs = [typeof(CallConvCdecl)])]
    public static int WindowOpened(long token, long id)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (id > 0) return HarmonyOSContext.Windows.CompleteOpen(token, id) ? 1 : 0;
            HarmonyOSContext.Windows.Unregister(token); // The host could not create it.
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
        return 0;
    }

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_window_close_requested", CallConvs = [typeof(CallConvCdecl)])]
    public static int WindowCloseRequested(long id)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { return HarmonyOSContext.Windows.RequestClose(id) ? 1 : 0; }
        catch (Exception error) { HarmonyOSErrors.Report(error); return 1; }
    }

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_window_blocked_input", CallConvs = [typeof(CallConvCdecl)])]
    public static void WindowBlockedInput(long id)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { HarmonyOSContext.RedirectBlockedInput(id); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    internal static int SendCommand(string kind, long requestId, string payload)
    {
        if (!HasExt || Ext.WebCommand is null) return -1;
        byte[] k = Encoding.UTF8.GetBytes(kind + "\0");
        byte[] p = Encoding.UTF8.GetBytes((payload ?? string.Empty) + "\0");
        fixed (byte* kp = k)
        fixed (byte* pp = p)
        {
            return Ext.WebCommand(kp, requestId, pp);
        }
    }

    public static bool HasExt => Volatile.Read(ref _hasExt);
    public static ref readonly MxuiOhosExtApiV1 Ext => ref _ext;

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_set_ext_api", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetExtApi(MxuiOhosExtApiV1* extApi)
    {
        if (extApi is null || extApi->AbiVersion != HarmonyOSAbiConstants.AbiVersion ||
            extApi->StructSize < (uint)sizeof(MxuiOhosExtApiV1))
            return;

        _ext = *extApi;
        Volatile.Write(ref _hasExt, true);
        HarmonyOSClipboard.Backend = new HostClipboardBackend();
        HarmonyOSHostCommands.Send = SendCommand;
        RegisterWebView();
    }
}

internal sealed unsafe class HostClipboardBackend : IOhosClipboardBackend
{
    public bool IsTextSupported => HostExtensionBridge.HasExt && HostExtensionBridge.Ext.ClipboardSetText is not null;
    public bool IsChangedNotificationSupported => false;
    public bool IsImageSupported => HostExtensionBridge.HasExt && HostExtensionBridge.Ext.WebCommand != null;
    public int SendImageRequest(bool write, long requestId, string payload)
        => HostExtensionBridge.SendCommand(write ? "clipboardSetImage" : Read("clipboardGetImage"), requestId, payload);
    public bool IsDataSupported => IsImageSupported;
    public int SendDataRequest(bool write, long requestId, string payload)
        => HostExtensionBridge.SendCommand(write ? "clipboardSetData" : Read("clipboardGetData"), requestId, payload);
    // The position after the colon allows the host to offer the system paste button there.
    private static string Read(string kind) => HarmonyOSClipboard.PastePromptPosition is { } position ? $"{kind}:{position}" : kind;

    public bool SetText(string? text)
    {
        if (!IsTextSupported || text is null) return false;
        byte[] utf8 = Encoding.UTF8.GetBytes(text + "\0");
        fixed (byte* ptr = utf8)
        {
            return HostExtensionBridge.Ext.ClipboardSetText(ptr) == 0;
        }
    }

    public string? GetText()
    {
        if (!HostExtensionBridge.HasExt || HostExtensionBridge.Ext.ClipboardGetText is null)
            return null;
        byte[] buf = new byte[4096];
        fixed (byte* ptr = buf)
        {
            int len = HostExtensionBridge.Ext.ClipboardGetText(ptr, buf.Length);
            if (len <= 0) return null;
            return Encoding.UTF8.GetString(buf, 0, Math.Min(len, buf.Length));
        }
    }

    public void StartWatching(Action changed) { }
    public void StopWatching() { }
}
