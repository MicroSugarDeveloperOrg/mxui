using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Gtk.Window>>;

namespace MicroSugar.Mxui.GTK4;

public partial class WindowHandler
{
    private bool _clientTitleBar;
    private Gtk.Overlay? _titleOverlay;
    private Gtk.Box? _titleBarSlot;
    private Gtk.Label? _defaultTitleLabel;
    private bool _syncingTitleOverlay;
    private WindowFullScreenTransition? _fullScreenTransition;
    static void MapFullScreen(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || GetWindow(h) is not { } window) return;
        if (!window.GetMapped()) return;
        handler._fullScreenTransition ??= new(v, MxuiApplication.SharedApplication.Dispatcher,
            window.IsFullscreen, target => { if (target) window.Fullscreen(); else window.Unfullscreen(); });
        handler._fullScreenTransition.Request();
        handler.SyncTitleBarOverlay(window, v); handler.RefreshTitleBarGeometry();
    }
    private void FullScreenChanged(bool full, IWindow model)
    {
        if (_fullScreenTransition is { } transition) transition.Observe(full);
        else if (!model.IsFullScreen && full) { model.IsFullScreen = full; MapFullScreen(this, model); }
    }
    static void MapTitleBarLayoutMode(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || GetWindow(h) is not { } window) return;
        handler.SyncTitleBarOverlay(window, v); handler.RefreshTitleBarGeometry();
    }
    private void SyncTitleBarOverlay(Gtk.Window window, IWindow model)
    {
        if (_syncingTitleOverlay || _titleBarHandle is not { } bar || _contentHost is not { } body) return;
        _syncingTitleOverlay = true;
        try
        {
            var visible = WindowTitleBarPolicy.IsVisible(model) && (model.TitleBarContent is not null ||
                WindowTitleBarPolicy.Visibility(model) == WindowTitleBarVisibility.Visible || model.WindowStyle != WindowStyle.None);
            var overlayMode = _clientTitleBar || model.TitleBarContent is not null && model.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay;
            if (overlayMode)
            {
                if (_titleOverlay is null)
                {
                    _titleBarSlot?.Remove(bar); window.SetChild(null);
                    var overlay = _titleOverlay = Gtk.Overlay.New();
                    overlay.SetChild(ContentRoot(body)); overlay.AddOverlay(bar);
                    bar.Valign = Gtk.Align.Start; bar.Halign = Gtk.Align.Fill;
                    window.SetChild(overlay);
                }
            }
            else if (_titleOverlay is not null)
            {
                ReleaseTitleBarOverlay(window);
                bar.Valign = Gtk.Align.Fill; _titleBarSlot?.Append(bar);
            }
            _titleBarSlot?.SetVisible(!overlayMode && visible);
            bar.SetVisible(visible);
            ContentRoot(body).MarginTop = _clientTitleBar && visible && model.TitleBarLayoutMode == WindowTitleBarLayoutMode.Separate
                ? Math.Max(bar.GetAllocatedHeight(), Dpi.ToGtkSize(Math.Max(32, model.RequestedTitleBarHeight), bar)) : 0;
            if (_clientTitleBar) window.Decorated = false;
        }
        finally { _syncingTitleOverlay = false; }
    }
    private void ReleaseTitleBarOverlay(Gtk.Window window)
    {
        if (_titleOverlay is not { } overlay) return;
        _titleOverlay = null;
        if (_titleBarHandle is { } bar) overlay.RemoveOverlay(bar);
        overlay.SetChild(null); window.SetChild(null);
        if (_contentHost is { } body) window.SetChild(ContentRoot(body));
        overlay.Dispose();
    }
}
