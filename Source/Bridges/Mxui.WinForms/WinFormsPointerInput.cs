using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Platform;

namespace MicroSugar.Mxui.WinForms;

// One HWND lease, shared by factory panels and all drawing backends. Windows
// implicitly captures each touch/pen contact after WM_POINTERDOWN. Consume the
// whole stream so DefWindowProc cannot also promote it to mouse/WM_GESTURE.
internal sealed class WinFormsPointerInput : NativeWindow, IDisposable
{
    private readonly Control _control;
    private readonly Action<PointerEventArgs> _report;
    private readonly WindowsPointerContacts _contacts = new();
    private bool _disposed;
    private Form? _form;
    internal WinFormsPointerInput(Control control, Action<PointerEventArgs> report)
    {
        _control = control; _report = report;
        control.HandleCreated += Created; control.HandleDestroyed += Destroyed;
        control.EnabledChanged += Enabled; control.LostFocus += LostFocus; control.Disposed += Closed;
        control.VisibleChanged += Visibility; control.ParentChanged += ParentChanged;
        if (control.IsHandleCreated) AssignHandle(control.Handle);
        RebindForm();
    }
    private void Created(object? sender, EventArgs args) { if (!_disposed) { AssignHandle(_control.Handle); RebindForm(); } }
    private void Destroyed(object? sender, EventArgs args) { try { Cancel(); } finally { ReleaseHandle(); } }
    private void Enabled(object? sender, EventArgs args) { if (!_control.Enabled) Cancel(); }
    private void LostFocus(object? sender, EventArgs args) => Cancel();
    private void Visibility(object? sender, EventArgs args) { if (!_control.Visible) Cancel(); }
    private void ParentChanged(object? sender, EventArgs args) { Cancel(); RebindForm(); }
    private void Deactivated(object? sender, EventArgs args) => Cancel();
    private void RebindForm()
    {
        var form = _control.FindForm(); if (ReferenceEquals(form, _form)) return;
        if (_form is not null) _form.Deactivate -= Deactivated;
        _form = form; if (_form is not null) _form.Deactivate += Deactivated;
    }
    private void Closed(object? sender, EventArgs args) => Dispose();
    internal void Cancel() => _contacts.Cancel(null, _report);
    // MK_LBUTTON, MK_RBUTTON, MK_MBUTTON, MK_XBUTTON1, MK_XBUTTON2: the buttons still down after a button-up message.
    private const nint HeldButtons = 0x73;
    /// <summary>True while WinForms handles one button's release and another button still holds the press. Control.WmMouseUp
    /// releases mouse capture on every button-up; the press that remains keeps its implicit capture (WPF, Avalonia).</summary>
    internal bool ReleasingWithButtonsHeld { get; private set; }
    private void ReleaseWithButtonsHeld(ref Message message)
    {
        var captured = _control.Capture;
        ReleasingWithButtonsHeld = true;
        try { base.WndProc(ref message); }
        finally
        {
            ReleasingWithButtonsHeld = false;
            if (captured && !_disposed && !_control.IsDisposed && _control.IsHandleCreated && !_control.Capture) _control.Capture = true;
        }
    }
    internal static bool IsPromotedMouse(int message, nuint extraInfo) =>
        message is >= 0x0200 and <= 0x020E && (extraInfo & 0xFFFFFF00u) == 0xFF515700u;
    protected override void WndProc(ref Message message)
    {
        if (_disposed) { base.WndProc(ref message); return; }
        if (IsPromotedMouse(message.Msg, unchecked((nuint)GetMessageExtraInfo()))) { message.Result = 0; return; }
        if (message.Msg == 0x020E) // WM_MOUSEHWHEEL has no WinForms MouseWheel event.
        {
            if (_control.Enabled && ReportHorizontalWheel(message)) message.Result = 0;
            else base.WndProc(ref message);
            return;
        }
        if (message.Msg is 0x0202 or 0x0205 or 0x0208 or 0x020C && ((nint)message.WParam & HeldButtons) != 0)
        {
            ReleaseWithButtonsHeld(ref message);
            return;
        }
        if (message.Msg == 0x001F) Cancel(); // WM_CANCELMODE (not a successful release)
        if (message.Msg == 0x024C) // WM_POINTERCAPTURECHANGED: packet may already be unavailable.
        {
            _contacts.Cancel((int)((nuint)message.WParam & 0xFFFF), _report);
            message.Result = 0; return;
        }
        var phase = message.Msg switch
        {
            0x0245 => PointerPhase.Moved, 0x0246 => PointerPhase.Pressed, 0x0247 => PointerPhase.Released,
            0x0249 => PointerPhase.Entered, 0x024A => PointerPhase.Exited, _ => (PointerPhase?)null
        };
        if (phase is null) { base.WndProc(ref message); return; }
        var id = (uint)((nuint)message.WParam & 0xFFFF);
        if (!GetPointerType(id, out var type) || type is not (2 or 3)) { base.WndProc(ref message); return; }
        message.Result = 0;
        if (!GetPointerInfo(id, out var info)) { _contacts.Cancel((int)id, _report); return; }
        if ((info.Flags & 0x8000) != 0 || !_control.Enabled) { _contacts.Cancel((int)id, _report); return; }
        var location = _control.PointToClient(new System.Drawing.Point(info.Pixel.X, info.Pixel.Y));
        var scale = _control.DeviceDpi / 96d;
        TouchInfo? touch = type == 2 && GetPointerTouchInfo(id, out var t) ? t : null;
        PenInfo? pen = type == 3 && GetPointerPenInfo(id, out var p) ? p : null;
        var button = _contacts.TryGet((int)id, out var press) ? press.Button :
            pen is { Flags: var flags } && (flags & 7) != 0 ? MouseButton.Right : MouseButton.Left;
        var args = Map(info, touch, pen, phase.Value, location.X / scale, location.Y / scale, scale, button, Modifiers());
        _contacts.Deliver(args, _report);
        if (phase == PointerPhase.Exited && (info.Flags & 0x0004) == 0) _contacts.Cancel((int)id, _report);
    }
    private bool ReportHorizontalWheel(Message message)
    {
        var packed = unchecked((int)message.LParam);
        var screen = new System.Drawing.Point(unchecked((short)packed), (short)(packed >> 16));
        var client = _control.PointToClient(screen);
        var scale = _control.DeviceDpi / 96d;
        var flags = (int)(message.WParam & 0xffff);
        var args = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
        {
            PointerId = 0, X = client.X / scale, Y = client.Y / scale,
            // Windows reports right as positive. Mxui uses content-motion deltas.
            DeltaX = -unchecked((short)(message.WParam >> 16)),
            Modifiers = ((flags & 4) != 0 ? ModifierKeys.Shift : 0)
                | ((flags & 8) != 0 ? ModifierKeys.Ctrl : 0)
                | (GetKeyState(0x12) < 0 ? ModifierKeys.Alt : 0)
        };
        _report(args);
        return args.Handled;
    }
    internal static PointerEventArgs Map(PointerInfo info, TouchInfo? touch, PenInfo? pen, PointerPhase phase,
        double x, double y, double scale, MouseButton button, ModifierKeys modifiers) => new(phase,
            info.Type == 2 ? PointerDeviceType.Touch : pen is { Flags: var flags } && (flags & 6) != 0 ? PointerDeviceType.Eraser : PointerDeviceType.Pen)
    {
        PointerId = (int)info.Id, X = x, Y = y, Timestamp = info.Time, Modifiers = modifiers,
        Button = phase is PointerPhase.Pressed or PointerPhase.Released ? button : MouseButton.None,
        Pressure = touch is { Mask: var tm } t && (tm & 4) != 0 ? Math.Clamp(t.Pressure / 1024d, 0, 1) :
            pen is { Mask: var pm } p && (pm & 1) != 0 ? Math.Clamp(p.Pressure / 1024d, 0, 1) : null,
        ContactWidth = touch is { Mask: var wm } w && (wm & 1) != 0 ? Math.Max(0, w.Contact.Right - w.Contact.Left) / scale : null,
        ContactHeight = touch is { Mask: var hm } h && (hm & 1) != 0 ? Math.Max(0, h.Contact.Bottom - h.Contact.Top) / scale : null,
        Twist = pen is { Mask: var rm } r && (rm & 2) != 0 ? r.Rotation : null,
        TiltX = pen is { Mask: var xm } px && (xm & 4) != 0 ? px.TiltX : null,
        TiltY = pen is { Mask: var ym } py && (ym & 8) != 0 ? py.TiltY : null
    };
    private static ModifierKeys Modifiers() =>
        (GetKeyState(0x10) < 0 ? ModifierKeys.Shift : 0) | (GetKeyState(0x11) < 0 ? ModifierKeys.Ctrl : 0) | (GetKeyState(0x12) < 0 ? ModifierKeys.Alt : 0);
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _control.HandleCreated -= Created; _control.HandleDestroyed -= Destroyed;
        _control.EnabledChanged -= Enabled; _control.LostFocus -= LostFocus; _control.Disposed -= Closed;
        _control.VisibleChanged -= Visibility; _control.ParentChanged -= ParentChanged;
        if (_form is not null) _form.Deactivate -= Deactivated;
        _form = null;
        try { Cancel(); } finally { ReleaseHandle(); }
    }
    [StructLayout(LayoutKind.Sequential)] internal struct NativePoint { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct NativeRect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct PointerInfo
    {
        internal uint Type, Id, Frame, Flags;
        internal nint Source, Target;
        internal NativePoint Pixel, Himetric, PixelRaw, HimetricRaw;
        internal uint Time, History;
        internal int InputData;
        internal uint KeyStates;
        internal ulong PerformanceCount;
        internal uint ButtonChange;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct TouchInfo
    { internal PointerInfo Pointer; internal uint Flags, Mask; internal NativeRect Contact, ContactRaw; internal uint Orientation, Pressure; }
    [StructLayout(LayoutKind.Sequential)] internal struct PenInfo
    { internal PointerInfo Pointer; internal uint Flags, Mask, Pressure, Rotation; internal int TiltX, TiltY; }
    [DllImport("user32.dll")] private static extern nint GetMessageExtraInfo();
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetPointerType(uint id, out uint type);
    [DllImport("user32.dll")] private static extern bool GetPointerInfo(uint id, out PointerInfo info);
    [DllImport("user32.dll")] private static extern bool GetPointerTouchInfo(uint id, out TouchInfo info);
    [DllImport("user32.dll")] private static extern bool GetPointerPenInfo(uint id, out PenInfo info);
}
