using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformInput;

/// <summary>Refuses user input for one native window while a dialog is open, as WPF and Windows Forms do for their dialogs.</summary>
internal sealed class WindowsInputBlock
{
    private const uint WM_SETCURSOR = 0x20;
    private const int HTERROR = -2;

    private WindowsSubclass? _subclass;
    private IWindow? _dialog;
    private bool _disabled; // the application may have disabled the window itself

    /// <summary>Applies the request. Call it again after the native window was recreated.</summary>
    internal void Apply(nint window, IWindow? dialog)
    {
        _dialog = dialog;
        if (dialog is null) { Release(window); return; }
        if (window == 0) return;
        if (_subclass is null || _subclass.Handle != window)
        {
            _subclass?.Dispose();
            _subclass = new WindowsSubclass(window, OnMessage);
            _disabled = false;
        }
        if (!IsWindowEnabled(window)) return;
        EnableWindow(window, false);
        _disabled = true;
    }

    /// <summary>Restores the block on a new native window.</summary>
    internal void Reapply(nint window) { if (_dialog is { } dialog) Apply(window, dialog); }

    /// <summary>The native window goes away; nothing is left to enable.</summary>
    internal void Detach() { _subclass?.Dispose(); _subclass = null; _dialog = null; _disabled = false; }

    private void Release(nint window)
    {
        _subclass?.Dispose(); _subclass = null;
        if (!_disabled) return;
        _disabled = false;
        if (window != 0) EnableWindow(window, true);
    }

    private void OnMessage(ref WindowsSubclass.Message message)
    {
        // A disabled window receives no mouse messages, only this one. Windows itself brings a dialog forward only for its
        // owner; the other windows of the application have to ask for it.
        if (message.Msg == WM_SETCURSOR && (short)message.LParam == HTERROR &&
            (message.LParam >> 16 & 0xFFFF) is 0x201 or 0x204 or 0x207 && _dialog is { } dialog)
        {
            message.Result = 1;
            try { dialog.Activate(); }
            catch (Exception error) { Trace.TraceError(error.ToString()); }
            return;
        }
        message.Forward();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnableWindow(nint window, [MarshalAs(UnmanagedType.Bool)] bool enable);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(nint window);
}
