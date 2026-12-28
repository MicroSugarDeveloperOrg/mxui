using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Keeps input away from one system window while a dialog is open. The host covers the page with a layer that takes
/// touches, the mouse and drags; keys are dropped before the window dispatches them.
/// </summary>
internal static unsafe class OhosWindowInputBlock
{
    internal static void Apply(long windowId, bool blocked)
    {
        HarmonyOSHostCommands.Post("windowBlock", string.Create(CultureInfo.InvariantCulture, $"{windowId},{(blocked ? 1 : 0)}"));
        if (!HarmonyOSContext.HasHostApi) return;
        try
        {
            var error = blocked
                ? Abi.OH_NativeWindowManager_RegisterKeyEventFilter((int)windowId, (nint)(delegate* unmanaged[Cdecl]<void*, byte>)&DropKey)
                : Abi.OH_NativeWindowManager_UnregisterKeyEventFilter((int)windowId);
            if (error != 0) HarmonyOSErrors.Log(new InvalidOperationException($"The key filter of window {windowId} could not be changed ({error})."));
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { HarmonyOSErrors.Log(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte DropKey(void* keyEvent) => 1;
}
