using AppKit;
using CoreGraphics;
using Foundation;

namespace MicroSugar.Mxui.macOS;

public partial class WindowHandler
{
    public IDisposable ShowOverlay(IView content, Rect clientBounds)
    {
        if (!NSThread.IsMain) throw new InvalidOperationException("Window overlays require the AppKit main thread.");
        var owner = PlatformView?.View ?? throw new InvalidOperationException("The owner has no native window.");
        var target = _contentHost ?? owner.ContentView ?? throw new InvalidOperationException("The owner has no content view.");
        if(content is not IVirtualView { Handler.PlatformView.View: NSView child } || child.Superview is not null || child.Window is not null)
            throw new InvalidOperationException("Overlay content must have a detached native presenter.");
        var local=WindowOverlayGeometry.ContentRect(clientBounds,target.Bounds.Height,target.IsFlipped);
        var baseRect=target.ConvertRectToView(new CGRect(local.X,local.Y,local.Width,local.Height),null);
        var screen=owner.ConvertRectToScreen(baseRect);
        var panel=new NSPanel(screen,NSWindowStyle.Borderless|NSWindowStyle.NonactivatingPanel,NSBackingStore.Buffered,false) {
            IgnoresMouseEvents=true, HidesOnDeactivate=false, FloatingPanel=true,
            BecomesKeyOnlyIfNeeded=true, Level=NSWindowLevel.Floating, HasShadow=false };
        OverlayLease? lease=null;
        try
        {
            panel.ReleaseWhenClosed(false);
            panel.ContentView!.AddSubview(child);
            content.Measure(clientBounds.Width,clientBounds.Height); content.Arrange(new Rect(0,0,clientBounds.Width,clientBounds.Height));
            child.Frame=new CGRect(0,0,clientBounds.Width,clientBounds.Height);
            owner.AddChildWindow(panel,NSWindowOrderingMode.Above);
            panel.OrderFrontRegardless(); // Never MakeKeyAndOrderFront / ActivateIgnoringOtherApps.
            lease=new OverlayLease(owner,panel,child,content);
            lease.Load(); return lease;
        }
        catch
        {
            if(lease is not null) lease.Dispose();
            else { child.RemoveFromSuperview(); owner.RemoveChildWindow(panel); panel.OrderOut(null); panel.Close(); panel.Dispose(); }
            throw;
        }
    }
    private sealed class OverlayLease : IDisposable
    {
        private readonly NSWindow _owner;
        private readonly NSView _child;
        private readonly IView _content;
        private readonly AppleApplicationAppearance _appearance;
        private NSPanel? _panel;
        private NSObject? _closing;
        private bool _loaded;
        internal OverlayLease(NSWindow owner,NSPanel panel,NSView child,IView content)
        {
            _appearance = new AppleApplicationAppearance(dark => panel.Appearance = AppearanceFor(dark));
            _owner=owner; _panel=panel; _child=child; _content=content;
            // The main window already has a delegate. Observe its notification rather than replacing that delegate.
            _closing=NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.WillCloseNotification,_=>Dispose(),owner);
        }
        internal void Load() { _loaded=true; _content.OnLoaded(); }
        public void Dispose()
        {
            var value=_panel; _panel=null; if(value is null) return;
            _appearance.Dispose();
            var closing=_closing; _closing=null;
            if(closing is not null) { NSNotificationCenter.DefaultCenter.RemoveObserver(closing); closing.Dispose(); }
            try { if(_loaded) _content.OnUnloaded(); }
            finally
            {
                _child.RemoveFromSuperview(); _owner.RemoveChildWindow(value);
                value.OrderOut(null); value.Close(); value.Dispose();
            }
        }
    }
}
