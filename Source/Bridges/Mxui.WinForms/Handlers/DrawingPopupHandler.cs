using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Native popup semantics with the existing per-pixel software/GPU window presenter.
/// This is not an IWindow and is never registered with the application window manager.</summary>
internal sealed class DrawingPopupHandler : ViewHandler<IPopup,PlatformView<Form>>, IMessageFilter, IPopupOwnerFocusPolicy
{
    private bool _filter;
    // Reactivating the owner can precede a pointer press on its still-visible
    // owned window. Leave hit testing to Windows and light dismiss to the scene.
    bool IPopupOwnerFocusPolicy.KeepOpenWhileOwnerFocused =>
        PlatformView?.View is { Visible: true, Owner: { } owner } &&
        VirtualView?.PlacementTarget?.Handler?.PlatformView?.View is Control { Focused: true } anchor &&
        ReferenceEquals(anchor.FindForm(), owner);

    internal DrawingPopupHandler() : base(Mapper,Commands) { }
    private static readonly PropertyMapper<IPopup,DrawingPopupHandler> Mapper=new(ViewHandler.ViewMapper)
    { [nameof(IPopup.Child)]=static (h,v)=>h.SetChild(v) };
    private static readonly CommandMapper<IPopup,DrawingPopupHandler> Commands=new(ViewHandler.ViewCommandMapper)
    {
        [PopupCommands.Open]=static (h,v,_)=>h.Open(v),
        [PopupCommands.Close]=static (h,_,_)=>h.PlatformView?.View?.Hide(),
        [nameof(IPopup.IsPopupSupported)]=static (_,_,args)=>{if(args is PopupSupportRequest request)request.TrySetResult(true);}
    };
    protected override PlatformView<Form> CreatePlatformElement()
    {
        var form=new BufferedForm { FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
            AutoScaleMode=AutoScaleMode.None,MinimizeBox=false,MaximizeBox=false };
        return new(form,form.Handle,form.Dispose);
    }
    protected override void ConnectHandler(IPopup view,PlatformView<Form> platform)
    {
        if(platform.View is not { } form)return;
        ((BufferedForm)form).SetPerPixelAlpha(view is IPopupDrawingSurface {IsEnableTransparent:true},1);
        form.VisibleChanged+=Visibility; form.LocationChanged+=Geometry; form.SizeChanged+=Geometry;
    }
    protected override void DisconnectHandler(IPopup view,PlatformView<Form> platform)
    {
        StopFilter();
        if(platform.View is not { } form)return;
        form.VisibleChanged-=Visibility; form.LocationChanged-=Geometry; form.SizeChanged-=Geometry;
        // Content remains owned by DrawingContentView; disconnect before disposing the native wrapper.
        form.Controls.Clear(); form.Hide();
    }
    private void StopFilter(){if(_filter){_filter=false;System.Windows.Forms.Application.RemoveMessageFilter(this);}}
    private void Visibility(object? sender,EventArgs args)
    {
        if(PlatformView?.View?.Visible==false){StopFilter();VirtualView?.OnClosed(EventArgs.Empty);}
    }
    private void SetChild(IPopup view)
    {
        if(PlatformView?.View is not { } form || view.Child?.Handler?.PlatformView?.View is not Control child)return;
        if(child.Parent!=form){form.Controls.Clear();form.Controls.Add(child);}
        child.Location=System.Drawing.Point.Empty;
    }
    private void Open(IPopup view)
    {
        if(PlatformView?.View is not BufferedForm form || view.PlacementTarget?.Handler?.PlatformView?.View is not Control anchor)return;
        SetChild(view);
        form.PopupNoActivate=view is IDrawingPopupInputPolicy {TakesFocusOnOpen:false};
        var origin=anchor.PointToScreen(System.Drawing.Point.Empty);
        var target=(view as IPopupAnchorBounds)?.AnchorBounds ?? new Rect(0,0,Dpi.ToLogical(anchor,anchor.ClientSize.Width),Dpi.ToLogical(anchor,anchor.ClientSize.Height));
        var point=PopupAnchorPlacement.Place(target,new Size(view.Width,view.Height),view.Placement,view.HorizontalOffset,view.VerticalOffset);
        var screenAnchor=new Rect(origin.X+Dpi.ToDevice(anchor,target.X),origin.Y+Dpi.ToDevice(anchor,target.Y),Dpi.ToDevice(anchor,target.Width),Dpi.ToDevice(anchor,target.Height));
        var bounds=new Rect(origin.X+Dpi.ToDevice(anchor,point.X),origin.Y+Dpi.ToDevice(anchor,point.Y),Dpi.ToDevice(anchor,view.Width),Dpi.ToDevice(anchor,view.Height));
        var work=Screen.FromRectangle(new System.Drawing.Rectangle((int)screenAnchor.X,(int)screenAnchor.Y,(int)screenAnchor.Width,(int)screenAnchor.Height)).WorkingArea;
        var area = new Rect(work.X, work.Y, work.Width, work.Height);
        if (view is IPopupPlacementRegion { PlacementRegion: Rect region })
        {
            var screenRegion = new Rect(origin.X + Dpi.ToDevice(anchor, region.X), origin.Y + Dpi.ToDevice(anchor, region.Y),
                Dpi.ToDevice(anchor, region.Width), Dpi.ToDevice(anchor, region.Height));
            var intersection = WindowEnvironmentSnapshot.Intersect(area, screenRegion);
            area = intersection.IsEmpty ? screenRegion : intersection;
        }
        bounds=PopupAnchorPlacement.Fit(screenAnchor,bounds,area,view.Placement,view.FlipOnOverflow);
        form.Bounds=new System.Drawing.Rectangle((int)bounds.X,(int)bounds.Y,(int)bounds.Width,(int)bounds.Height);
        if(view.Child?.Handler?.PlatformView?.View is Control content)content.Bounds=new System.Drawing.Rectangle(System.Drawing.Point.Empty,form.ClientSize);
        var opening=!form.Visible;
        // An owned window does not join its owner's topmost band by itself: a topmost window would cover its popups.
        if(opening)form.SetMappedTopMost(anchor.FindForm() is { IsHandleCreated:true } owner && PlatformInput.WindowsTopMostBand.IsTopMost(owner.Handle));
        if(opening)form.PreparePopupPresentation();
        if(opening)form.Show(anchor.FindForm());
        view.OnOpened(EventArgs.Empty);
        // Form.Show does not paint its child synchronously as ToolStrip.Show does.
        // Complete the first backend text preparation before returning focus to
        // the menu; its intrinsic size may reconfigure this borrowed surface.
        if(opening && view.Child?.Handler?.PlatformView?.View is Control firstContent)firstContent.Refresh();
        if(!_filter){_filter=true;System.Windows.Forms.Application.AddMessageFilter(this);}
        Report();
    }
    private void Geometry(object? sender,EventArgs args)=>Report();
    private void Report()
    {
        if(VirtualView is not {IsOpen:true} view || view.Child?.Handler?.PlatformView?.View is not Control child ||
            view.PlacementTarget?.Handler?.PlatformView?.View is not Control anchor || !child.IsHandleCreated)return;
        var at=anchor.PointToClient(child.PointToScreen(System.Drawing.Point.Empty));
        PopupPlacementFeedback.Report(view,new Rect(Dpi.ToLogical(anchor,at.X),Dpi.ToLogical(anchor,at.Y),Dpi.ToLogical(anchor,child.ClientSize.Width),Dpi.ToLogical(anchor,child.ClientSize.Height)));
    }
    public bool PreFilterMessage(ref Message message)=>VirtualView is { } view && PlatformView?.View is { } form && PopupHandler.RouteKeyboard(ref message,view,form);
}
