using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using NativeWindow = Microsoft.UI.Xaml.Window;

namespace MicroSugar.Mxui.WinUI;

public partial class WindowHandler
{
    private readonly WindowCloseRequest _closeRequest = new();

    private void RequestWindowClose(NativeWindow window, IWindow view)
    {
        if (!IsCurrentWindow(window, view)) return;
        var request = _closeRequest.Approve(view.OnClosing, () => IsCurrentWindow(window, view));
        if (request == 0) return;
        try { window.Close(); }
        finally { _closeRequest.Finish(request); }
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (e.Cancel || _closeRequest.IsApproved || !ReferenceEquals(sender, _connectedAppWindow) ||
            VirtualWindow is not { } view || WindowPlatformView?.View is not { } window || _windowClosed) return;

        var request = _closeRequest.Approve(view.OnClosing, () => IsCurrentWindow(window, view));
        if (request == 0)
        {
            e.Cancel = true;
            return;
        }

        // Other native subscribers may still cancel. Expire consent once the native close has had a chance to complete.
        window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => _closeRequest.Finish(request));
    }

    private bool IsCurrentWindow(NativeWindow window, IWindow view) =>
        !_windowClosed && ReferenceEquals(window, WindowPlatformView?.View) && ReferenceEquals(view, VirtualWindow);

    private void DetachAppWindowEvents()
    {
        var appWindow = _connectedAppWindow;
        _connectedAppWindow = null;
        if (appWindow is null) return;
        appWindow.Changed -= AppWindow_Changed;
        appWindow.Closing -= AppWindow_Closing;
    }
}

internal sealed class WindowCloseRequest
{
    private bool _notifying;
    private long _next, _approved;

    internal bool IsApproved => _approved != 0;

    internal long Approve(Action<WindowClosingEventArgs> closing, Func<bool> isCurrent)
    {
        if (_notifying || IsApproved) return 0;
        _notifying = true;
        try
        {
            var args = new WindowClosingEventArgs(isCancelable: true);
            closing(args);
            return args.Cancel || !isCurrent() ? 0 : _approved = ++_next;
        }
        finally { _notifying = false; }
    }

    internal void Finish(long request)
    {
        if (_approved == request) Reset();
    }

    internal void Reset() => _approved = 0;
}
