using AppKit;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.macOS;

/// <summary>A transparent native popup panel borrowing the selected drawing surface.
/// Avoids NSPopover's opaque bubble; no IWindow or application-window registration.</summary>
internal sealed class DrawingPopupHandler : ViewHandler<IPopup,PlatformView<NSPanel>>
{
    private sealed class Panel : NSPanel
    {
        internal Panel() : base(CGRect.Empty,NSWindowStyle.Borderless,NSBackingStore.Buffered,false) { }
        public override bool CanBecomeKeyWindow => true;
        public override bool CanBecomeMainWindow => false;
    }
    private NSObject? _move,_resize,_keys;
    private NSWindow? _owner;
    internal DrawingPopupHandler() : base(Mapper,Commands) { }
    private static readonly PropertyMapper<IPopup,DrawingPopupHandler> Mapper=new(ViewHandler.ViewMapper)
    { [nameof(IPopup.Child)]=static (h,v)=>h.SetChild(v) };
    private static readonly CommandMapper<IPopup,DrawingPopupHandler> Commands=new(ViewHandler.ViewCommandMapper)
    {
        [PopupCommands.Open]=static (h,v,_)=>h.Open(v),
        [PopupCommands.Close]=static (h,v,_)=>h.Close(v),
        [nameof(IPopup.IsPopupSupported)]=static (_,_,args)=>{if(args is PopupSupportRequest request)request.TrySetResult(true);}
    };
    protected override PlatformView<NSPanel> CreatePlatformElement()
    {
        var panel=new Panel { IsOpaque=false,BackgroundColor=NSColor.Clear,HasShadow=false,HidesOnDeactivate=false };
        return new(panel,panel.Handle,panel.Dispose);
    }
    protected override void ConnectHandler(IPopup view,PlatformView<NSPanel> platform)
    {
        if(platform.View is not { } panel)return;
        var transparent=view is IPopupDrawingSurface {IsEnableTransparent:true};
        panel.IsOpaque=!transparent;
        panel.BackgroundColor=transparent ? NSColor.Clear : NSColor.WindowBackground;
        _move=NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.DidMoveNotification,_=>PopupHandler.ReportContentPlacement(view),panel);
        _resize=NSNotificationCenter.DefaultCenter.AddObserver(NSWindow.DidResizeNotification,_=>PopupHandler.ReportContentPlacement(view),panel);
        // A panel has no WindowHandler: that handler deliberately filters events to its own NSWindow.
        // Route this surface's keys before AppKit dispatch, including while its text proxy owns focus.
        _keys=NSEvent.AddLocalMonitorForEventsMatchingMask(NSEventMask.KeyDown|NSEventMask.KeyUp,OnLocalKeyEvent);
    }
    protected override void DisconnectHandler(IPopup view,PlatformView<NSPanel> platform)
    {
        if(_keys is { } keys){_keys=null;NSEvent.RemoveMonitor(keys);keys.Dispose();}
        if(_move is not null){NSNotificationCenter.DefaultCenter.RemoveObserver(_move);_move.Dispose();_move=null;}
        if(_resize is not null){NSNotificationCenter.DefaultCenter.RemoveObserver(_resize);_resize.Dispose();_resize=null;}
        if(platform.View is not { } panel)return;
        _owner?.RemoveChildWindow(panel);_owner=null;panel.OrderOut(null);panel.ContentView=null;
    }
    private NSEvent OnLocalKeyEvent(NSEvent e)
    {
        if(PlatformView?.View is not { IsVisible:true } panel || !ReferenceEquals(e.Window,panel) ||
            VirtualView is not { IsOpen:true,Child:IView child })return e;
        var key=MacKeyMap.ToKey(e.KeyCode);
        if(key==Input.Key.None)return e;
        var down=e.Type==NSEventType.KeyDown;
        var args=new KeyEventArgs(key,MacKeyMap.ToModifiers(e.ModifierFlags),down&&e.IsARepeat)
        {IsComposing=panel.FirstResponder is NSTextView {HasMarkedText:true}};
        if(down)child.OnKeyDown(args);else child.OnKeyUp(args);
        return args.Handled ? null! : e;
    }
    private void SetChild(IPopup view)
    {
        if(PlatformView?.View is { } panel && view.Child?.Handler?.PlatformView?.View is NSView child && !ReferenceEquals(panel.ContentView,child))panel.ContentView=child;
    }
    private void Open(IPopup view)
    {
        if(PlatformView?.View is not { } panel || view.PlacementTarget?.Handler?.PlatformView?.View is not NSView anchor || anchor.Window is not { } owner)return;
        SetChild(view);
        var part=(view as IPopupAnchorBounds)?.AnchorBounds ?? new Rect(0,0,(double)anchor.Bounds.Width,(double)anchor.Bounds.Height);
        var local=new CGRect((nfloat)part.X,(nfloat)(anchor.IsFlipped ? part.Y : (double)anchor.Bounds.Height-part.Bottom),(nfloat)part.Width,(nfloat)part.Height);
        var rect=owner.ConvertRectToScreen(anchor.ConvertRectToView(local,null));
        var a=new Rect((double)rect.X,-(double)rect.GetMaxY(),(double)rect.Width,(double)rect.Height);
        var point=PopupAnchorPlacement.Place(a,new Size(view.Width,view.Height),view.Placement,view.HorizontalOffset,view.VerticalOffset);
        var b=new Rect(point.X,point.Y,view.Width,view.Height);
        var screen=owner.Screen ?? NSScreen.MainScreen;
        if(screen is not null){var work=screen.VisibleFrame;b=PopupAnchorPlacement.Fit(a,b,new Rect((double)work.X,-(double)work.GetMaxY(),(double)work.Width,(double)work.Height),view.Placement,view.FlipOnOverflow);}
        panel.SetFrame(new CGRect((nfloat)b.X,(nfloat)(-b.Bottom),(nfloat)b.Width,(nfloat)b.Height),true);
        if(!ReferenceEquals(_owner,owner)){_owner?.RemoveChildWindow(panel);_owner=owner;owner.AddChildWindow(panel,NSWindowOrderingMode.Above);}
        if(!panel.IsVisible)
        {if(view is IDrawingPopupInputPolicy {TakesFocusOnOpen:false})panel.OrderFront(null);else panel.MakeKeyAndOrderFront(null);}
        view.OnOpened(EventArgs.Empty);PopupHandler.ReportContentPlacement(view);
    }
    private void Close(IPopup view)
    {
        if(PlatformView?.View is { } panel){_owner?.RemoveChildWindow(panel);_owner=null;panel.OrderOut(null);}
        view.OnClosed(EventArgs.Empty);
    }
}
