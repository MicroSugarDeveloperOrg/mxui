using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<AppKit.NSWindow>>;

namespace MicroSugar.Mxui.macOS;

public partial class WindowHandler
{
    private bool _fullScreenTransition, _notifyingFullScreen;
    private WindowFullScreenTransition? _fullScreenOperation;
    private NSWindowCollectionBehavior? _windowedCollectionBehavior;
    static void MapFullScreen(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } window || !window.IsVisible || handler._notifyingFullScreen) return;
        handler._fullScreenOperation ??= new(v, MxuiApplication.SharedApplication.Dispatcher,
            () => (window.StyleMask & NSWindowStyle.FullScreenWindow) != 0,
            target => handler.ApplyFullScreen(window, target), observeAfterApply: false);
        handler._fullScreenOperation.Request();
    }
    private void ApplyFullScreen(NSWindow window, bool target)
    {
        if (target && (window.CollectionBehavior & NSWindowCollectionBehavior.FullScreenPrimary) == 0)
        {
            _windowedCollectionBehavior = window.CollectionBehavior;
            window.CollectionBehavior = (window.CollectionBehavior & ~NSWindowCollectionBehavior.FullScreenAuxiliary) | NSWindowCollectionBehavior.FullScreenPrimary;
        }
        _fullScreenTransition = true;
        window.ToggleFullScreen(null);
    }
    private void FullScreenCompleted(bool full, NSWindow window, bool failed = false)
    {
        _fullScreenTransition = false; _titleBarFullScreen = full;
        if (!full && _windowedCollectionBehavior is { } behavior)
        { _windowedCollectionBehavior = null; window.CollectionBehavior = behavior; }
        if (failed) _fullScreenOperation?.Fail("MXUIWIN012", "AppKit rejected the full-screen transition.");
        else _fullScreenOperation?.Observe(full);
        OnDidResize(window);
    }
    private void NotifyFullScreen(bool full)
    {
        if (_fullScreenOperation is { } operation) { operation.NativeTransition(full); return; }
        if (VirtualView is not { } model) return;
        _notifyingFullScreen = true;
        try { model.IsFullScreen = full; } finally { _notifyingFullScreen = false; }
    }
    static void MapTitleBarLayoutMode(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && h.PlatformView?.View is { } window)
        {
            if (v.FullScreenStatus.Phase == WindowFullScreenPhase.Failed)
            {
                handler._fullScreenTransition = false; handler._titleBarFullScreen = v.FullScreenStatus.Actual;
                if (!v.FullScreenStatus.Actual && handler._windowedCollectionBehavior is { } behavior)
                { handler._windowedCollectionBehavior = null; window.CollectionBehavior = behavior; }
            }
            handler.OnDidResize(window);
        }
    }
}
