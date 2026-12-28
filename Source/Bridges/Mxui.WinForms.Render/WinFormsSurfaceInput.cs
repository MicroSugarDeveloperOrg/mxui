using System.Windows.Forms;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Rendering;

// Opt-in single-view binding. Keyboard events already route via WindowHandler's message filter.
internal sealed partial class WinFormsSurfaceInput : IRenderSurfaceInputFeature, IRenderSurfaceDirectInputFeature, IRenderSurfaceTextInputFeature, IKeyboardCompositionSource, ISoftKeyboardController
{
    private nint KeyboardWindow => !_control.IsDisposed && _control.IsHandleCreated && _control.FindForm() is { IsHandleCreated: true } form ? form.Handle : 0;
    public SoftKeyboardCapabilities SoftKeyboardCapabilities => Platform.WindowsInputPane.Capabilities(KeyboardWindow);
    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    { Check(); return _caretBounds is not null && _control.Focused ? Platform.WindowsInputPane.Request(KeyboardWindow, visible) : SoftKeyboardResult.NoFocusedEditor; }
    public void ResetSoftKeyboardPolicy() { }
    // IME can begin after focus but before the first paint has published a caret.
    // The native composition lifetime, not paint geometry, owns this flag.
    public bool IsComposing => _textBinding?.IsComposing == true;
    internal void OnImeMessage(Message message) => _textBinding?.OnImeMessage(message);
    private readonly Control _control;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Binding? _binding;
    private TextBinding? _textBinding;
    private Rect? _caretBounds;
    public WinFormsSurfaceInput(Control control) => _control = control;
    internal static ModifierKeys PointerModifiers(Keys keys) =>
        ((keys & Keys.Control) != 0 ? ModifierKeys.Ctrl : ModifierKeys.None) |
        ((keys & Keys.Shift) != 0 ? ModifierKeys.Shift : ModifierKeys.None) |
        ((keys & Keys.Alt) != 0 ? ModifierKeys.Alt : ModifierKeys.None);
    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Input requires the UI thread.");
        if (_control.IsDisposed) throw new ObjectDisposedException(nameof(WinFormsSurfaceInput));
    }
    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        Check();
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (_binding != null) throw new InvalidOperationException("Input already bound.");
        return BindInput(target, view.OnGotFocus, view.OnLostFocus);
    }
    public IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
    {
        Check();
        if (target == null) throw new ArgumentNullException(nameof(target));
        if (gotFocus == null) throw new ArgumentNullException(nameof(gotFocus));
        if (lostFocus == null) throw new ArgumentNullException(nameof(lostFocus));
        if (_binding != null) throw new InvalidOperationException("Input already bound.");
        return _binding = new Binding(this, target, gotFocus, lostFocus);
    }
    public void SetInputEnabled(bool enabled, bool focusable)
    { Check(); if (!enabled) _binding?.Cancel(); _control.Enabled = enabled; _control.TabStop = enabled && focusable; }
    public bool RequestFocus()
    {
        Check();
        return _control.FindForm() is not BufferedForm { AllowsActivation: false, Modal: false } &&
            _control.Focus();
    }
    public void ReleasePointer() { if (!_control.IsDisposed) { Check(); _binding?.Cancel(); } }
    public IDisposable BindTextInput(Action<TextInputEventArgs> committed, Action<TextCompositionEventArgs> composing)
    {
        Check();
        if (committed is null) throw new ArgumentNullException(nameof(committed));
        if (composing is null) throw new ArgumentNullException(nameof(composing));
        if (_textBinding != null) throw new InvalidOperationException("Text input already bound.");
        return _textBinding = new TextBinding(this, committed, composing);
    }
    public void SetCaretBounds(Rect? bounds)
    {
        Check();
        if (bounds is null)
        {
            _caretBounds = null;
            _textBinding?.ResetComposition();
            return;
        }
        var value = bounds.Value;
        if (!double.IsFinite(value.X) || !double.IsFinite(value.Y) ||
            !double.IsFinite(value.Width) || !double.IsFinite(value.Height) ||
            value.Width < 0 || value.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        _caretBounds = bounds;
        if (!_control.IsHandleCreated) return;
        var scale = _control.DeviceDpi / 96d;
        var context = ImmGetContext(_control.Handle);
        if (context == IntPtr.Zero) return;
        try
        {
            var point = new NativePoint((int)Math.Round(value.X * scale),
                (int)Math.Round(value.Y * scale));
            var form = new CompositionForm { Style = 0x0002, Position = point };
            ImmSetCompositionWindow(context, ref form);
        }
        finally { ImmReleaseContext(_control.Handle, context); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint
    {
        public int X, Y;
        public NativePoint(int x, int y) { X = x; Y = y; }
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct CompositionForm
    { public int Style; public NativePoint Position; public NativeRect Area; }
    [DllImport("imm32.dll")] private static extern IntPtr ImmGetContext(IntPtr hWnd);
    [DllImport("imm32.dll")] private static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);
    [DllImport("imm32.dll")] private static extern bool ImmSetCompositionWindow(IntPtr hIMC, ref CompositionForm form);
    [DllImport("imm32.dll", CharSet = CharSet.Unicode)]
    private static extern int ImmGetCompositionStringW(IntPtr hIMC, int index, IntPtr buffer, int length);

    private sealed class TextBinding : IDisposable
    {
        private readonly WinFormsSurfaceInput _owner;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        internal bool IsComposing { get; private set; }
        internal void ResetComposition() => IsComposing = false;
        private char? _pendingHighSurrogate;
        private bool _disposed;
        public TextBinding(WinFormsSurfaceInput owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner; _committed = committed; _composing = composing;
            // Binding text delivery must not select an IME conversion mode.
            // WinForms On forces native/full-shape conversion and can change the
            // user's shared input mode even before an editor receives focus.
            // Preserve the control/parent policy and subsequent user changes.
            owner._control.KeyPress += KeyPress;
            owner._control.LostFocus += LostFocus;
            owner._control.Disposed += Disposed;
        }
        private void KeyPress(object? sender, KeyPressEventArgs e)
        {
            if (_disposed || char.IsControl(e.KeyChar)) return;
            if (char.IsHighSurrogate(e.KeyChar))
            { _pendingHighSurrogate = e.KeyChar; e.Handled = true; return; }
            var value = char.IsLowSurrogate(e.KeyChar) && _pendingHighSurrogate is char high
                ? new string(new[] { high, e.KeyChar }) : e.KeyChar.ToString();
            _pendingHighSurrogate = null;
            var args = new TextInputEventArgs(value);
            _committed(args);
            e.Handled = args.Handled;
        }
        internal void OnImeMessage(Message message)
        {
            if (message.Msg == 0x010D) // WM_IME_STARTCOMPOSITION
            {
                IsComposing = true;
                _composing(new TextCompositionEventArgs(string.Empty));
                if (_owner._caretBounds is { } caret) _owner.SetCaretBounds(caret);
                return;
            }
            if (message.Msg == 0x010E) { IsComposing = false; _composing(new TextCompositionEventArgs(string.Empty)); return; }
            if (message.Msg != 0x010F || ((long)message.LParam & 0x0008) == 0) return;
            if (_owner._caretBounds is { } compositionCaret) _owner.SetCaretBounds(compositionCaret);
            var context = ImmGetContext(message.HWnd);
            if (context == IntPtr.Zero) return;
            try
            {
                var byteLength = ImmGetCompositionStringW(context, 0x0008, IntPtr.Zero, 0);
                if (byteLength < 0 || byteLength > 1024 * 1024 || (byteLength & 1) != 0) return;
                var memory = Marshal.AllocHGlobal(Math.Max(byteLength, 2));
                try
                {
                    if (byteLength > 0 && ImmGetCompositionStringW(context, 0x0008, memory, byteLength) < 0)
                        return;
                    _composing(new TextCompositionEventArgs(byteLength == 0 ? string.Empty :
                        Marshal.PtrToStringUni(memory, byteLength / 2) ?? string.Empty));
                }
                finally { Marshal.FreeHGlobal(memory); }
            }
            finally { ImmReleaseContext(message.HWnd, context); }
        }
        private void LostFocus(object? sender, EventArgs e)
        { IsComposing = false; _pendingHighSurrogate = null; _composing(new TextCompositionEventArgs(string.Empty)); }
        private void Disposed(object? sender, EventArgs e) => Dispose();
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var control = _owner._control;
            control.KeyPress -= KeyPress; control.LostFocus -= LostFocus; control.Disposed -= Disposed;
            _owner._textBinding = null;
        }
    }
    private sealed class Binding : IDisposable
    {
        private readonly WinFormsSurfaceInput _owner;
        private readonly Action<EventArgs> _gotFocus, _lostFocus;
        private readonly IPointerTarget _target;
        private readonly WinFormsPointerInput _native;
        private bool _disposed;
        private MouseButtons _buttonsDown;
        public Binding(WinFormsSurfaceInput owner, IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
        {
            _owner = owner; _target = target; _gotFocus = gotFocus; _lostFocus = lostFocus;
            _native = new(owner._control, ReportNative);
            var c = owner._control;
            c.MouseDown += Down; c.MouseMove += Move; c.MouseUp += Up; c.MouseWheel += Wheel;
            c.MouseEnter += Enter; c.MouseLeave += Exit; c.MouseCaptureChanged += CaptureChanged;
            c.GotFocus += GotFocus; c.LostFocus += LostFocus; c.Disposed += Disposed;
        }
        private PointerEventArgs Args(PointerPhase phase, MouseEventArgs e) => new(phase, PointerDeviceType.Mouse)
        {
            X = e.X / (_owner._control.DeviceDpi / 96d), Y = e.Y / (_owner._control.DeviceDpi / 96d),
            PointerId = 0, DeltaY = phase == PointerPhase.WheelChanged ? e.Delta : null,
            Modifiers = PointerModifiers(Control.ModifierKeys),
            Button = e.Button switch
            {
                MouseButtons.Left => MouseButton.Left,
                MouseButtons.Right => MouseButton.Right,
                MouseButtons.Middle => MouseButton.Middle,
                MouseButtons.XButton1 => MouseButton.X1,
                MouseButtons.XButton2 => MouseButton.X2,
                _ => MouseButton.None,
            }
        };
        private void Down(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.None || !_owner._control.Enabled || (_buttonsDown & e.Button) != 0) return;
            _buttonsDown |= e.Button;
            _owner._control.Capture = true;
            try { _target.OnPointerPressed(Args(PointerPhase.Pressed, e)); }
            catch { Cancel(); throw; }
        }
        private void Move(object? sender, MouseEventArgs e) => _target.OnPointerMoved(Args(PointerPhase.Moved, e));
        private void Wheel(object? sender, MouseEventArgs e) => _target.OnPointerWheelChanged(Args(PointerPhase.WheelChanged, e));
        private void Up(object? sender, MouseEventArgs e)
        {
            if ((_buttonsDown & e.Button) == 0) return;
            _buttonsDown &= ~e.Button;
            try { _target.OnPointerReleased(Args(PointerPhase.Released, e)); }
            finally { if (_buttonsDown == MouseButtons.None && !_owner._control.IsDisposed) _owner._control.Capture = false; }
        }
        private void Enter(object? sender, EventArgs e) => _target.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));
        private void Exit(object? sender, EventArgs e) => _target.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        // WinForms releases capture on each button-up; a button still held keeps the gesture (the input restores capture).
        private void CaptureChanged(object? sender, EventArgs e) { if (!_owner._control.Capture && !_native.ReleasingWithButtonsHeld) CancelMouse(); }
        private void GotFocus(object? sender, EventArgs e) => _gotFocus(e);
        private void LostFocus(object? sender, EventArgs e) { try { Cancel(); } finally { _lostFocus(e); } }
        internal void Cancel()
        { try { _native.Cancel(); } finally { CancelMouse(); } }
        private void CancelMouse()
        {
            var down = _buttonsDown != MouseButtons.None;
            _buttonsDown = MouseButtons.None;
            try { if (down) _target.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 0 }); }
            finally { if (!_owner._control.IsDisposed) _owner._control.Capture = false; }
        }
        private void ReportNative(PointerEventArgs args)
        {
            switch (args.Phase)
            {
                case PointerPhase.Pressed: _target.OnPointerPressed(args); break;
                case PointerPhase.Moved: _target.OnPointerMoved(args); break;
                case PointerPhase.Released: _target.OnPointerReleased(args); break;
                case PointerPhase.Entered: _target.OnPointerEntered(args); break;
                case PointerPhase.Exited: _target.OnPointerExited(args); break;
                case PointerPhase.WheelChanged: _target.OnPointerWheelChanged(args); break;
                case PointerPhase.Cancelled: _target.OnPointerCancelled(args); break;
            }
        }
        private void Disposed(object? sender, EventArgs e) => Dispose();
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var c = _owner._control;
            c.MouseDown -= Down; c.MouseMove -= Move; c.MouseUp -= Up; c.MouseWheel -= Wheel;
            c.MouseEnter -= Enter; c.MouseLeave -= Exit; c.MouseCaptureChanged -= CaptureChanged;
            c.GotFocus -= GotFocus; c.LostFocus -= LostFocus; c.Disposed -= Disposed;
            _owner._binding = null;
            try { Cancel(); } finally { try { _native.Dispose(); } finally { _lostFocus(EventArgs.Empty); } }
        }
    }
}
