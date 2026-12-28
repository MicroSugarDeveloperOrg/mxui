using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>A hidden top-level HWND receives broadcasts; HWND_MESSAGE would not.
/// No WinForms dependency, no replacement of any application window's WndProc.</summary>
internal sealed unsafe class WindowsUiPreferenceWatch : IDisposable
{
    readonly Action _changed;
    internal WindowsUiPreferenceWatch(Action changed) => _changed = changed;
    readonly string _name = "Mxui.UiPreferences." + Guid.NewGuid().ToString("N");
    nint _window, _instance;
    ushort _atom;
    GCHandle _lease;
    internal void Start()
    {
        _instance = GetModuleHandleW(null);
        var definition = new WindowClass { Proc = Marshal.GetFunctionPointerForDelegate(Callback), Instance = _instance, Name = _name };
        _atom = RegisterClassW(ref definition);
        if (_atom == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        _lease = GCHandle.Alloc(this);
        _window = CreateWindowExW(0, (nint)_atom, "", 0x80000000, 0, 0, 0, 0, 0, 0, _instance, GCHandle.ToIntPtr(_lease));
        if (_window == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Dispose()
    {
        if (_window != 0)
        {
            // Do not free callback data while a live HWND can still call it.
            if (!DestroyWindow(_window)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            _window = 0;
        }
        if (_lease.IsAllocated) _lease.Free();
        if (_atom != 0) { UnregisterClassW(_name, _instance); _atom = 0; }
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate nint Procedure(nint window, uint message, nuint wParam, nint lParam);
    static readonly Procedure Callback = WindowProc;
    static nint WindowProc(nint window, uint message, nuint wParam, nint lParam)
    {
        if (message == 0x0081) SetData(window, Marshal.ReadIntPtr(lParam)); // CREATESTRUCT.lpCreateParams
        var data = GetData(window);
        if (data != 0 && (message == 0x001A || message == 0x031A))
        {
            try { ((WindowsUiPreferenceWatch)GCHandle.FromIntPtr(data).Target!)._changed(); }
            catch (Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
        }
        if (message == 0x0082) SetData(window, 0);
        return DefWindowProcW(window, message, wParam, lParam);
    }
    static nint GetData(nint hwnd) => IntPtr.Size == 8 ? GetWindowLongPtrW(hwnd, -21) : (nint)GetWindowLongW(hwnd, -21);
    static void SetData(nint hwnd, nint value) { if (IntPtr.Size == 8) SetWindowLongPtrW(hwnd, -21, value); else SetWindowLongW(hwnd, -21, (int)value); }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass
    {
        public uint Style;
        public nint Proc;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Menu;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Name;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassW(ref WindowClass value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool UnregisterClassW(string name, nint instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint CreateWindowExW(uint ex, nint name, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern nint DefWindowProcW(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(nint hwnd, int index, int value);
}
