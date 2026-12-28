using System.ComponentModel;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Platform;

/// <summary>Desktop HWND-based InputPane ABI; no WinRT projection or RCW is required.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static unsafe partial class WindowsInputPane
{
    private static readonly Guid InteropId = new("75CF2C57-9195-4931-8332-F0B409E916AF");
    private static readonly Guid PaneId = new("8A6B3F26-7090-4793-944C-C3F2CDE26276");
    public static SoftKeyboardCapabilities Capabilities(nint hwnd) => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) && hwnd != 0
        ? SoftKeyboardCapabilities.Show | SoftKeyboardCapabilities.HideKeepingFocus : SoftKeyboardCapabilities.None;
    public static SoftKeyboardResult Request(nint hwnd, bool visible)
    {
        if (Capabilities(hwnd) == SoftKeyboardCapabilities.None) return SoftKeyboardResult.Unsupported;
        var focus = GetFocus();
        if (IsWindow(hwnd) == 0 || GetForegroundWindow() != hwnd || focus == 0 ||
            focus != hwnd && IsChild(hwnd, focus) == 0 || GetWindowThreadProcessId(hwnd, null) != GetCurrentThreadId())
            return SoftKeyboardResult.NoFocusedEditor;
        nint name = 0, factory = 0;
        var initialized = false;
        try
        {
            var hr = RoInitialize(0);
            initialized = hr >= 0;
            if (hr < 0 && hr != unchecked((int)0x80010106)) return SoftKeyboardResult.Rejected;
            const string runtimeClass = "Windows.UI.ViewManagement.InputPane";
            fixed (char* chars = runtimeClass)
                if (WindowsCreateString(chars, (uint)runtimeClass.Length, &name) < 0) return SoftKeyboardResult.Rejected;
            var iid = InteropId;
            if (RoGetActivationFactory(name, &iid, &factory) < 0 || factory == 0) return SoftKeyboardResult.Unsupported;
            return Submit(factory, hwnd, visible);
        }
        catch (DllNotFoundException) { return SoftKeyboardResult.Unsupported; }
        catch (EntryPointNotFoundException) { return SoftKeyboardResult.Unsupported; }
        finally
        {
            Release(factory);
            if (name != 0) WindowsDeleteString(name);
            if (initialized) RoUninitialize();
        }
    }
    // Both interfaces derive from IInspectable: slots 0-2 IUnknown, 3-5 IInspectable.
    internal static SoftKeyboardResult Submit(nint factory, nint hwnd, bool visible)
    {
        nint pane = 0;
        try
        {
            var iid = PaneId;
            var get = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(nint**)factory)[6];
            if (get(factory, hwnd, &iid, &pane) < 0 || pane == 0) return SoftKeyboardResult.Unsupported;
            byte submitted = 0; // WinRT boolean is one byte, not Win32 BOOL.
            var request = (delegate* unmanaged[Stdcall]<nint, byte*, int>)(*(nint**)pane)[visible ? 6 : 7];
            return request(pane, &submitted) >= 0 && submitted != 0 ? SoftKeyboardResult.Submitted : SoftKeyboardResult.Rejected;
        }
        finally { Release(pane); }
    }
    private static void Release(nint instance)
    { if (instance != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)instance)[2])(instance); }
    [LibraryImport("combase.dll")] private static partial int RoInitialize(uint kind);
    [LibraryImport("combase.dll")] private static partial void RoUninitialize();
    [LibraryImport("combase.dll")] private static partial int WindowsCreateString(char* text, uint length, nint* value);
    [LibraryImport("combase.dll")] private static partial int WindowsDeleteString(nint value);
    [LibraryImport("combase.dll")] private static partial int RoGetActivationFactory(nint name, Guid* iid, nint* factory);
    [LibraryImport("user32.dll")] private static partial int IsWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial nint GetFocus();
    [LibraryImport("user32.dll")] private static partial int IsChild(nint parent, nint child);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, uint* processId);
    [LibraryImport("kernel32.dll")] private static partial uint GetCurrentThreadId();
}
