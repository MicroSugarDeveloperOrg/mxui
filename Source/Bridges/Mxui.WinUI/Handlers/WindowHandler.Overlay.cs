using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinRT.Interop;

namespace MicroSugar.Mxui.WinUI;

public partial class WindowHandler
{
    public IDisposable ShowOverlay(IView content, Rect clientBounds)
    {
        var owner = WindowPlatformView?.View ?? throw new InvalidOperationException("The owner has no native window.");
        if (_windowClosed) throw new InvalidOperationException("The owner window is closed.");
        if (!owner.DispatcherQueue.HasThreadAccess) throw new InvalidOperationException("Window overlays require the WinUI thread.");
        if (content is not IVirtualView { Handler.PlatformView.View: FrameworkElement child } || child.Parent is not null || child.XamlRoot is not null)
            throw new InvalidOperationException("Overlay content must have a detached native presenter.");
        var scale = DpiScale(owner);
        var origin = WindowOverlayInterop.ScreenOrigin(WindowNative.GetWindowHandle(owner), clientBounds, scale);
        var window = new Microsoft.UI.Xaml.Window();
        var root = new Grid { IsHitTestVisible = false };
        WindowOverlayInterop? native = null;
        OverlayLease? lease = null;
        try
        {
            var presenter = OverlappedPresenter.CreateForToolWindow();
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
            window.AppWindow.SetPresenter(presenter);
            SetShownInSwitchers(window.AppWindow, false);
            native = new WindowOverlayInterop(WindowNative.GetWindowHandle(window), WindowNative.GetWindowHandle(owner));
            lease = new OverlayLease(owner, window, root, child, content, native);
            root.Children.Add(child); window.Content = root;
            window.AppWindow.Move(new Windows.Graphics.PointInt32(origin.X, origin.Y));
            window.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(
                Math.Max(1,checked((int)Math.Round(clientBounds.Width*scale))), Math.Max(1,checked((int)Math.Round(clientBounds.Height*scale)))));
            content.Measure(clientBounds.Width,clientBounds.Height); content.Arrange(new Rect(0,0,clientBounds.Width,clientBounds.Height));
            window.AppWindow.Show(false); native.RaiseWithoutActivation(); lease.Load();
            return lease;
        }
        catch
        {
            if (lease is not null) lease.Dispose();
            else { native?.Dispose(); window.Close(); }
            throw;
        }
    }
    private sealed class OverlayLease : IDisposable
    {
        private readonly Microsoft.UI.Xaml.Window _owner;
        private Microsoft.UI.Xaml.Window? _window;
        private readonly Grid _root;
        private readonly FrameworkElement _child;
        private readonly IView _content;
        private readonly WindowOverlayInterop _native;
        private bool _loaded;
        internal OverlayLease(Microsoft.UI.Xaml.Window owner, Microsoft.UI.Xaml.Window window, Grid root, FrameworkElement child, IView content, WindowOverlayInterop native)
        {
            _owner=owner; _window=window; _root=root; _child=child; _content=content; _native=native;
            owner.Closed+=OwnerClosed; window.Closed+=OverlayClosed;
        }
        internal void Load() { _loaded=true; _content.OnLoaded(); }
        private void OwnerClosed(object sender, WindowEventArgs args) => Dispose();
        private void OverlayClosed(object sender, WindowEventArgs args) => Release(close:false);
        public void Dispose() => Release(close:true);
        private void Release(bool close)
        {
            var window=_window; _window=null; if(window is null) return;
            _owner.Closed-=OwnerClosed; window.Closed-=OverlayClosed;
            try { if(_loaded) _content.OnUnloaded(); }
            finally
            {
                try { _root.Children.Remove(_child); if(close) window.Content=null; }
                finally { _native.Dispose(); if(close) window.Close(); }
            }
        }
    }
}
