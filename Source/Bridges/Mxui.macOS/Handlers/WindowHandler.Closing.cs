using AppKit;
using CoreFoundation;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<AppKit.NSWindow>>;

namespace MicroSugar.Mxui.macOS;

public partial class WindowHandler
{
    private readonly MacWindowCloseRequest _closeRequest = new();

    private bool IsCurrentWindow(NSWindow window, IWindow view, MxuiWindowDelegate? windowDelegate) =>
        windowDelegate is not null && ReferenceEquals(windowDelegate, _delegate) &&
        ReferenceEquals(window, ((IWindowHandler)this).PlatformView?.View) &&
        ReferenceEquals(view, VirtualView) && window.Handle != IntPtr.Zero;

    private void RequestWindowClose(NSWindow window, IWindow view)
    {
        var windowDelegate = _delegate;
        if (!IsCurrentWindow(window, view, windowDelegate)) return;
        _closeRequest.Request(view.OnClosing, () => IsCurrentWindow(window, view, windowDelegate), () =>
        {
            DetachFromOwner(window);
            window.Close();
        });
    }

    private bool OnWindowShouldClose(NSWindow window)
    {
        var windowDelegate = _delegate;
        if (VirtualView is not { } view || !IsCurrentWindow(window, view, windowDelegate)) return false;
        if (_closeRequest.IsApproved) return true;
        if (window is IModalHost { BlockedBy: not null }) return false;

        var request = _closeRequest.Approve(view.OnClosing, () => IsCurrentWindow(window, view, windowDelegate));
        if (request == 0) return false;

        // AppKit normally closes immediately after this delegate returns. Expire consent if it does not.
        DispatchQueue.MainQueue.DispatchAsync(() => _closeRequest.Finish(request));
        return true;
    }
}
