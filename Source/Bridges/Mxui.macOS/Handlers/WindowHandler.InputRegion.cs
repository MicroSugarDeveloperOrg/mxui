using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<AppKit.NSWindow>>;
using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

public partial class WindowHandler
{
    private interface IModalHost
    {
        IWindow? BlockedBy { get; set; }
    }

    // Keep the native hit target intact so clicks never fall through to a window behind it.
    private static bool RejectInput(IWindow? dialog, NSEvent e)
    {
        if (dialog is null) return false;
        switch (e.Type)
        {
            case NSEventType.AppKitDefined:
            case NSEventType.SystemDefined:
            case NSEventType.ApplicationDefined:
            case NSEventType.Periodic:
                return false;
            case NSEventType.LeftMouseDown:
            case NSEventType.RightMouseDown:
            case NSEventType.OtherMouseDown:
                dialog.Activate();
                break;
        }
        return true;
    }

    // Borderless widget windows must still be able to focus their text editors.
    private sealed class MxuiWindow : NSWindow, IModalHost
    {
        public IWindow? BlockedBy { get; set; }

        public override void SendEvent(NSEvent e)
        {
            if (!RejectInput(BlockedBy, e)) base.SendEvent(e);
        }

        public override bool PerformKeyEquivalent(NSEvent e) =>
            BlockedBy is null && base.PerformKeyEquivalent(e);

        public override void PerformMiniaturize(NSObject? sender)
        {
            if (BlockedBy is null) base.PerformMiniaturize(sender);
        }

        public MxuiWindow() : base(new CoreGraphics.CGRect(0, 0, 800, 600),
            NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
            NSBackingStore.Buffered, false) { }
        internal bool AllowsKeyboardFocus { get; set; } = true;
        public override bool CanBecomeKeyWindow => AllowsKeyboardFocus && BlockedBy is null;
        public override bool CanBecomeMainWindow => BlockedBy is null && base.CanBecomeMainWindow;
    }
    // AppKit chooses the panel's activation policy when it creates the native window.
    private sealed class MxuiNonactivatingPanel : NSPanel, IModalHost
    {
        public IWindow? BlockedBy { get; set; }

        public override void SendEvent(NSEvent e)
        {
            if (!RejectInput(BlockedBy, e)) base.SendEvent(e);
        }

        public override bool PerformKeyEquivalent(NSEvent e) =>
            BlockedBy is null && base.PerformKeyEquivalent(e);

        public override void PerformMiniaturize(NSObject? sender)
        {
            if (BlockedBy is null) base.PerformMiniaturize(sender);
        }

        public MxuiNonactivatingPanel() : base(new CoreGraphics.CGRect(0, 0, 800, 600),
            NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable |
            NSWindowStyle.Resizable | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
        {
            HidesOnDeactivate = false;
        }

        public override bool CanBecomeKeyWindow => false;
        public override bool CanBecomeMainWindow => false;
    }

    private static readonly NSString InputVisibilityNotification = new("NSWindowDidChangeOcclusionStateNotification");
    private NSObject? _inputVisibilityMonitor;
    void WatchInputRegionVisibility(NSWindow window)
    {
        RemoveInputRegionVisibility();
        _inputVisibilityMonitor = NSNotificationCenter.DefaultCenter.AddObserver(
            InputVisibilityNotification, _ => ConfigureInputRegion(), window);
    }
    void RemoveInputRegionVisibility()
    {
        var observer = _inputVisibilityMonitor; _inputVisibilityMonitor = null;
        if (observer is null) return;
        NSNotificationCenter.DefaultCenter.RemoveObserver(observer); observer.Dispose();
    }
    private NSTimer? _inputRegionTimer;
    private NSObject? _inputLocalMonitor, _inputGlobalMonitor;
    private readonly MacMouseInputRegionState _inputSequence = new();
    static void MapInputRegion(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler) handler.ConfigureInputRegion();
    }
    void ConfigureInputRegion()
    {
        if (VirtualView is not { } inputView || PlatformView?.View is not { } window)
        { StopInputRegion(); return; }
        if (window is MxuiWindow own) own.AllowsKeyboardFocus = !inputView.IsInputTransparent &&
            inputView is not IWindowActivationPolicy { CanActivate: false };
        RefreshInputRegion();
        if (inputView.IsInputTransparent || !window.IsVisible || window.IsMiniaturized ||
            WindowInputRegions.GetEffective(inputView) is null && !_inputSequence.HasOwnedButtons || _inputLocalMonitor is not null) return;
        // Motion monitors keep the state current both inside and outside this
        // application. The common-mode timer also covers a stationary pointer
        // while the window is moved, resized, or a region is replaced.
        var mask = NSEventMask.MouseMoved | NSEventMask.LeftMouseDragged | NSEventMask.RightMouseDragged |
            NSEventMask.OtherMouseDragged | NSEventMask.LeftMouseDown | NSEventMask.LeftMouseUp |
            NSEventMask.RightMouseDown | NSEventMask.RightMouseUp | NSEventMask.OtherMouseDown | NSEventMask.OtherMouseUp | NSEventMask.ScrollWheel;
        var epoch = _inputSequence.BeginMonitoring();
        try
        {
            _inputLocalMonitor = NSEvent.AddLocalMonitorForEventsMatchingMask(mask, e =>
            { if (_inputSequence.IsCurrentMonitor(epoch)) ObserveInputRegionEvent(e, local: true); return e; });
            _inputGlobalMonitor = NSEvent.AddGlobalMonitorForEventsMatchingMask(mask, e =>
            { if (_inputSequence.IsCurrentMonitor(epoch)) ObserveInputRegionEvent(e, local: false); });
            _inputRegionTimer = NSTimer.CreateRepeatingTimer(.016, _ =>
            { if (_inputSequence.IsCurrentMonitor(epoch)) RefreshInputRegion(); });
            NSRunLoop.Main.AddTimer(_inputRegionTimer, NSRunLoopMode.Common);
        }
        catch { StopInputRegion(); throw; }
    }
    void ObserveInputRegionEvent(NSEvent e, bool local)
    {
        var pressed = (ulong)NSEvent.CurrentPressedMouseButtons;
        if (e.Type is NSEventType.LeftMouseDown or NSEventType.RightMouseDown or NSEventType.OtherMouseDown or
            NSEventType.LeftMouseUp or NSEventType.RightMouseUp or NSEventType.OtherMouseUp)
        {
            var button = (int)e.ButtonNumber;
            var bit = MacMouseInputRegionState.ButtonMask(button);
            var down = e.Type is NSEventType.LeftMouseDown or NSEventType.RightMouseDown or NSEventType.OtherMouseDown;
            if (down)
            {
                var owns = local && e.Window is { } target && PlatformView?.View is { } window &&
                    target.Handle == window.Handle && VirtualView?.IsInputTransparent == false;
                _inputSequence.Down(button, owns); pressed |= bit;
            }
            else { _inputSequence.Up(button); pressed &= ~bit; }
        }
        RefreshInputRegion(pressed);
    }
    void RefreshInputRegion(ulong? eventButtons = null)
    {
        if (VirtualView is not { } view || PlatformView?.View is not { } window) return;
        if (window is MxuiWindow own) own.AllowsKeyboardFocus = !view.IsInputTransparent &&
            view is not IWindowActivationPolicy { CanActivate: false };
        if (view.IsInputTransparent) { StopInputRegion(); window.IgnoresMouseEvents = true; return; }
        if (!window.IsVisible || window.IsMiniaturized) { StopInputRegion(); return; }
        var pressed = eventButtons ?? (ulong)NSEvent.CurrentPressedMouseButtons;
        _inputSequence.Reconcile(pressed);
        if (WindowInputRegions.GetEffective(view) is not { } input)
        {
            window.IgnoresMouseEvents = !_inputSequence.Accepts(pressed, geometryAccepts: true);
            if (!_inputSequence.HasOwnedButtons) { StopInputRegion(); window.IgnoresMouseEvents = false; }
            return;
        }
        var client = _contentHost ?? window.ContentView;
        var accepts = false;
        var point = NSEvent.CurrentMouseLocation;
        var frame = window.Frame;
        if (client is not null)
        {
            var local = client.ConvertPointFromView(window.ConvertPointFromScreen(point), null);
            var bounds = client.Bounds;
            accepts = MacInputRegionProjection.Contains(input, new Point(point.X, point.Y),
                new Rect(frame.X, frame.Y, frame.Width, frame.Height), new Point(local.X, local.Y),
                new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), client.IsFlipped);
        }
        window.IgnoresMouseEvents = !_inputSequence.Accepts(pressed, accepts);
    }
    void StopInputRegion()
    {
        _inputSequence.EndMonitoring();
        var timer = _inputRegionTimer; _inputRegionTimer = null;
        timer?.Invalidate(); timer?.Dispose();
        var local = _inputLocalMonitor; _inputLocalMonitor = null;
        var global = _inputGlobalMonitor; _inputGlobalMonitor = null;
        if (local is not null) NSEvent.RemoveMonitor(local);
        if (global is not null) NSEvent.RemoveMonitor(global);
    }
}
