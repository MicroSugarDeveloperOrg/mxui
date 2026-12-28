using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

internal sealed class ControlPlatformView<T> : PlatformView<T> where T : Control
{
    internal ControlPlatformView(T control) : this(control, control.Dispose) { }
    internal ControlPlatformView(T control, Action dispose) : base(control, control.Handle, dispose) { }
    public override nint Handle => !IsDisposed && View is { IsDisposed: false, IsHandleCreated: true } current
        ? current.Handle : nint.Zero;
}
