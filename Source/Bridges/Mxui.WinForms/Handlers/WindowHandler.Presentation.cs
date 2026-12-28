using System.Windows.Forms;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Form>>;

namespace MicroSugar.Mxui.WinForms;

public partial class WindowHandler
{
    private bool _fullScreen, _fullScreenApplying;
    private System.Drawing.Rectangle _fullScreenRestoreBounds;
    private FormWindowState _fullScreenRestoreState;
    private nint _windowedNativeStyle;
    private WindowFullScreenTransition? _fullScreenTransition;
    static void MapFullScreen(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is null) return;
        handler._fullScreenTransition ??= new(v, MxuiApplication.SharedApplication.Dispatcher,
            () => handler._fullScreen, target => ApplyFullScreen(h, v, target));
        handler._fullScreenTransition.Request();
    }
    static void ApplyFullScreen(IWindowHandler h, IWindow v, bool target)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } form || handler._fullScreenApplying || handler._fullScreen == target) return;
        handler._fullScreenApplying = true;
        try
        {
            handler._fullScreen = target;
            if (form is BufferedForm buffered) buffered.FullScreenMode = target;
            if (target)
            {
                handler._windowedNativeStyle = User32Interop.GetWindowLongPtr(form.Handle, -16);
                handler._fullScreenRestoreState = form.WindowState;
                handler._fullScreenRestoreBounds = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
                form.WindowState = FormWindowState.Normal;
                form.FormBorderStyle = FormBorderStyle.None;
                User32Interop.SetWindowLongPtr(form.Handle, -16, User32Interop.GetWindowLongPtr(form.Handle, -16) & ~(nint)0x00C70000);
                form.MinimumSize = System.Drawing.Size.Empty; form.MaximumSize = System.Drawing.Size.Empty;
                form.Bounds = Screen.FromControl(form).Bounds;
            }
            else
            {
                User32Interop.SetWindowLongPtr(form.Handle, -16, handler._windowedNativeStyle);
                ApplyWindowChrome(h, v);
                if (handler._titleBarRoot is not null) form.FormBorderStyle = FormBorderStyle.None;
                form.Bounds = handler._fullScreenRestoreBounds;
                MapMinSize(h, v); MapMaxSize(h, v);
            }
            if (form.IsHandleCreated) User32Interop.RefreshFrame(form.Handle);
            if (handler._titleBarRoot is not null) handler.RefreshTitleBarMetrics(form, v);
            handler.Form_ClientSizeChanged(form, EventArgs.Empty);
            if (!target) form.WindowState = handler._fullScreenRestoreState;
        }
        catch
        {
            handler._fullScreen = !target;
            if (form is BufferedForm buffered) buffered.FullScreenMode = !target;
            throw;
        }
        finally { handler._fullScreenApplying = false; }
    }
    static void MapTitleBarLayoutMode(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } form) return;
        if (handler._titleBarRoot is not null) handler.RefreshTitleBarMetrics(form, v);
        handler.Form_ClientSizeChanged(form, EventArgs.Empty);
    }
}
