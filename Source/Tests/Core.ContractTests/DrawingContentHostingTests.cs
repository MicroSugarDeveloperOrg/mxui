﻿using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod]
    public void DescendantFocusActivatesTheNativeSurfaceOnlyThroughItsScene()
    {
        var host = new Host { Available = true };
        using var providers = TestAppContext.OverrideProvider(_ =>
        { var provider = new Provider(); provider.RegisterDrawingContentViews(() => host); return provider; });
        using var scene = new DrawingScene(null); using var button = new DrawingButton();
        scene.Children.Add(button);
        using var view = new DrawingContentView(scene);
        var requests = 0;
        host.NativeFocusRequested = () => { requests++; view.OnGotFocus(EventArgs.Empty); };
        scene.OnGotFocus(EventArgs.Empty); button.Focus();
        Assert.AreEqual(0, requests, "A descendant request must not re-activate the drawing surface after the scene handled it.");
        scene.OnLostFocus(EventArgs.Empty); button.Focus();
        Assert.AreEqual(1, requests, "An inactive scene still requests native activation exactly once.");
        Assert.AreSame(button, scene.FocusedElement);
    }

    private sealed class AsyncPopupProvider(List<IPopup> popups) : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
            => typeof(IPopup).IsAssignableFrom(type) ? new AsyncPopupHandler(popups) : null;
    }
    private sealed class AsyncPopupHandler(List<IPopup> popups) : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) { VirtualView=view; popups.Add((IPopup)view); }
        public void UpdateValue(string property) { }
        internal Action? Disconnecting;
        public void DisconnectHandler() => Disconnecting?.Invoke();
        public bool Invoke(string command, object? args=null)
        {
            if (args is PopupSupportRequest supported) { supported.TrySetResult(true); return true; }
            if (VirtualView is not IPopup popup) return false;
            if (command == PopupCommands.Open) { popup.OnOpened(EventArgs.Empty); return true; }
            if (command == PopupCommands.Close) { popup.OnClosed(EventArgs.Empty); return true; }
            return false;
        }
    }
    private class QueuedPopupContent : DrawingElement, IDrawingContent, IDrawingFrameScheduler
    {
        private readonly List<Work> _pending = new();
        internal QueuedPopupContent() { Focusable=true; }
        public IRenderSurfaceRenderer CreateRenderer() => new EmptyPopupRenderer();
        public IDisposable AcquirePresentation() => new Work(static () => { }, null);
        public IDisposable ScheduleBeforeRender(Action callback, Action? cancelled=null)
        { var work=new Work(callback,cancelled); _pending.Add(work); return work; }
        internal void Advance()
        { var work=_pending.ToArray(); _pending.Clear(); foreach(var entry in work) entry.Run(); }
        private sealed class Work(Action callback,Action? cancelled) : IDisposable
        {
            private Action? _callback=callback, _cancelled=cancelled;
            internal void Run() { var run=_callback; _callback=_cancelled=null; run?.Invoke(); }
            public void Dispose() { var cancel=_cancelled; _callback=_cancelled=null; cancel?.Invoke(); }
        }
        internal sealed class EmptyPopupRenderer : IRenderSurfaceRenderer
        {
            public void Attach(IRenderSurface surface) { }
            public void Resize(RenderSurfaceInfo info) { }
            public void Render(RenderFrame frame) { }
            public void Detach() { }
        }
    }
    private sealed class NonActivatingPopup : DrawingPopup
    { public override bool TakesFocusOnOpen => false; }

    private sealed class RetiringContent : QueuedPopupContent, IDrawingPopupSurfaceSource
    {
        internal Action<IDrawingPopupSurfaceHost?>? PopupHostChanged;
        internal Action? Cancelled;
        internal IDrawingPopupSurfaceHost? PopupHost;
        public void SetPopupSurfaceHost(IDrawingPopupSurfaceHost? host)
        { PopupHost=host; PopupHostChanged?.Invoke(host); }
        public override void OnPointerCancelled(PointerEventArgs? e=null)
        { Cancelled?.Invoke(); base.OnPointerCancelled(e); }
    }

    // A retired native input feature rejects every subsequent access, as the
    // real WinUI input does after a popup closes during StateChanged.
    private sealed class RetirementHost : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceInputFeature
    {
        internal readonly Host Native=new() { Available=true };
        internal int PointerReleases, RetiredCalls;
        internal Action? InputEnabled;
        private void CheckInput()
        { if(Native.IsDisposed) { RetiredCalls++; throw new ObjectDisposedException(nameof(RetirementHost)); } }
        public IRenderSurface Surface=>this;
        public IPlatformView PlatformView=>Native;
        public bool IsVisible=>Native.IsVisible;
        public bool IsAvailable=>Native.IsAvailable;
        public RenderSurfaceInfo Info=>Native.Info;
        public event EventHandler? StateChanged { add=>Native.StateChanged+=value; remove=>Native.StateChanged-=value; }
        public event EventHandler? Frame { add=>Native.Frame+=value; remove=>Native.Frame-=value; }
        public void SetFrame(Rect bounds)=>Native.SetFrame(bounds);
        public void RequestFrame()=>Native.RequestFrame();
        public void CancelFrame()=>Native.CancelFrame();
        public void Dispose()=>Native.Dispose();
        public T? GetFeature<T>() where T:class,IRenderSurfaceFeature
        { CheckInput(); return this is T feature?feature:Native.GetFeature<T>(); }
        public IDisposable BindInput(IView view,IPointerTarget target)=>Native.BindInput(view,target);
        public bool RequestFocus() { CheckInput(); return true; }
        public void ReleasePointer() { CheckInput(); PointerReleases++; }
        public void SetInputEnabled(bool enabled,bool focusable)
        { CheckInput(); Native.SetInputEnabled(enabled,focusable); InputEnabled?.Invoke(); }
    }

    [TestMethod]
    [DataRow("HiddenHost")]
    [DataRow("PointerCancel")]
    [DataRow("ReadyHost")]
    [DataRow("ReadyGeometry")]
    [DataRow("InputEnabled")]
    [DataRow("LostFocus")]
    public void NativeStateAndInputCallbacksStopAfterTheyRetireTheirOwnHost(string callback)
    {
        var host=new RetirementHost();
        using var providers=TestAppContext.OverrideProvider(_=>
        {
            var provider=new Provider(); provider.RegisterDrawingContentViews(()=>host); return provider;
        });
        using var content=new RetiringContent(); using var view=new DrawingContentView(content);
        view.Focus();
        if(callback.StartsWith("Ready",StringComparison.Ordinal))
        { host.Native.VisibleOverride=true; host.Native.Available=false; host.Native.NotifyStateChanged(); }
        switch(callback)
        {
            case "HiddenHost": content.PopupHostChanged=next=> { if(next is null) view.Dispose(); }; break;
            case "PointerCancel": content.Cancelled=view.Dispose; break;
            case "ReadyHost": content.PopupHostChanged=next=> { if(next is not null) view.Dispose(); }; break;
            case "ReadyGeometry": content.PopupHost!.GeometryChanged+=(_,_)=>view.Dispose(); break;
            case "InputEnabled": host.InputEnabled=view.Dispose; break;
            case "LostFocus": view.LostFocus+=(_,_)=>view.Dispose(); break;
        }
        if(callback is "InputEnabled" or "LostFocus")
        { content.Focusable=false; content.InvalidateVisual(); }
        else
        {
            var ready=callback.StartsWith("Ready",StringComparison.Ordinal);
            host.Native.VisibleOverride=ready; host.Native.Available=ready; host.Native.NotifyStateChanged();
        }
        Assert.IsTrue(view.IsDisposed,"The callback must actually retire the active host.");
        Assert.AreEqual(0,host.RetiredCalls,"An obsolete callback must not touch the retired native input or read its features.");
        Assert.AreEqual(1,host.Native.Disposals); Assert.AreEqual(1,host.Native.LeaseDisposals);
        Assert.IsFalse(content.IsDisposed,"The adapter continues to borrow its content.");
    }

    [TestMethod]
    public void ANewNativeStateSupersedesTheOuterHiddenCallbackWithoutCancellingRecoveredInput()
    {
        var host=new RetirementHost();
        using var providers=TestAppContext.OverrideProvider(_=>
        {
            var provider=new Provider(); provider.RegisterDrawingContentViews(()=>host); return provider;
        });
        using var content=new RetiringContent(); using var view=new DrawingContentView(content);
        view.Focus(); var cancelled=0; content.Cancelled=()=>cancelled++;
        var releases=host.PointerReleases;
        content.PopupHostChanged=next=>
        {
            if(next is not null) return;
            content.PopupHostChanged=null;
            host.Native.VisibleOverride=true; host.Native.Available=true; host.Native.NotifyStateChanged();
        };
        host.Native.VisibleOverride=false; host.Native.Available=false; host.Native.NotifyStateChanged();
        Assert.IsTrue(view.IsFocused); Assert.IsFalse(view.IsDisposed);
        Assert.IsTrue(host.IsVisible); Assert.IsTrue(host.IsAvailable);
        Assert.AreEqual(releases,host.PointerReleases,"The stale hide must not release input recovered by the nested state.");
        Assert.AreEqual(0,cancelled); Assert.AreEqual(0,host.RetiredCalls);
    }

    [TestMethod]
    public void InitialNativeAllocationKeepsNestedPopupCapabilityUntilAnActualReadySurfaceIsHidden()
    {
        var popups=new List<IPopup>(); var hosts=new List<Host>();
        using var providers=TestAppContext.OverrideProvider(_=>
        {
            var provider=new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(()=>
            { var host=new Host { Available=hosts.Count==0 }; hosts.Add(host); return host; });
            return provider;
        });
        using var owner=new QueuedPopupContent(); using var anchor=new DrawingContentView(owner);
        using var bridge=new NativeDrawingPopupHost(anchor,_=>new QueuedPopupContent.EmptyPopupRenderer());
        using var parentScene=new DrawingScene(null);
        using var trigger=new DrawingBorder { Width=100,Height=30,Focusable=true };
        parentScene.Children.Add(trigger);
        using var parentPopup=new DrawingPopup();
        using var parent=bridge.CreatePopup(parentScene,parentPopup,static()=>{});
        parent.Present(new Rect(0,0,100,30),new Size(300,160));
        var parentView=(DrawingContentView)popups[0].Child!;
        Assert.IsFalse(((DrawingContentViewHandler)parentView.Handler!).IsInputSurfaceReady);
        Assert.IsNotNull(parentScene.PopupSurfaceHost);

        hosts[1].NotifyStateChanged(); // A native SizeChanged arrives before Loaded.
        Assert.IsNotNull(parentScene.PopupSurfaceHost,"Initial unavailability must not revoke an already configured native bridge.");
        using var nested=new DrawingPopup
        {
            PresentationMode=DrawingPopupPresentationMode.Native,PlacementTarget=trigger,
            Content=new DrawingBorder { Width=60,Height=24 }
        };
        nested.IsOpen=true;
        Assert.IsTrue(nested.IsOpen); Assert.AreSame(parentScene,nested.MountedHost);
        Assert.HasCount(2,popups,"A nested native request is valid before its parent's first native Loaded.");

        hosts[1].Available=true; hosts[1].NotifyStateChanged();
        hosts[2].Available=true; hosts[2].NotifyStateChanged();
        hosts[1].VisibleOverride=false; hosts[1].Available=false; hosts[1].NotifyStateChanged();
        Assert.IsNull(parentScene.PopupSurfaceHost,"Hiding a surface that was ready must still withdraw native popup hosting.");
        Assert.IsFalse(nested.IsOpen); Assert.AreEqual(1,hosts[2].Disposals);
        Assert.IsFalse(trigger.IsDisposed,"Native descendants remain borrowed when their surface is hidden.");
    }

    [TestMethod]
    public void NonActivatingPendingPopupDoesNotProtectItsOwnersLostFocus()
    {
        var popups=new List<IPopup>();
        using var providers=TestAppContext.OverrideProvider(_ =>
        {
            var provider=new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => new Host());
            return provider;
        });
        using var owner=new QueuedPopupContent(); using var anchor=new DrawingContentView(owner);
        using var bridge=new NativeDrawingPopupHost(anchor,null);
        using var content=new QueuedPopupContent(); using var source=new NonActivatingPopup();
        anchor.Focus(); var closed=0; IDrawingPopupSurface? native=null;
        using var surface=native=bridge.CreatePopup(content,source,() => { closed++; native!.Dispose(); });
        surface.Present(new Rect(0,0,100,30),new Size(300,120));
        anchor.OnLostFocus(EventArgs.Empty); owner.Advance();
        Assert.AreEqual(1,closed,"A hover popup never requested a native focus handoff.");
    }

    [TestMethod]
    public void NativePopupLogicalFocusBeforeLoadedDoesNotDismissPendingRootOrChild()
    {
        var popups=new List<IPopup>(); var hosts=new List<Host>();
        using var providers=TestAppContext.OverrideProvider(_ =>
        {
            var provider=new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => { var host=new Host { Available=hosts.Count==0 }; hosts.Add(host); return host; });
            return provider;
        });
        using var owner=new QueuedPopupContent(); using var anchor=new DrawingContentView(owner);
        using var bridge=new NativeDrawingPopupHost(anchor,null);
        using var rootContent=new QueuedPopupContent(); using var source=new DrawingPopup();
        var closed=0; IDrawingPopupSurface? root=null;
        using var rootSurface=root=bridge.CreatePopup(rootContent,source,() => { closed++; root!.Dispose(); });
        rootSurface.Present(new Rect(0,0,100,30),new Size(300,120));
        var rootView=(DrawingContentView)popups[0].Child!;
        Assert.IsTrue(rootView.IsFocused,"Core acknowledges the request before native Loaded.");
        Assert.IsFalse(((DrawingContentViewHandler)rootView.Handler!).IsInputSurfaceReady);
        hosts[1].NotifyStateChanged(); owner.Advance();
        Assert.AreEqual(0,closed,"Initial native allocation must not turn the early logical focus receipt into a dismissal.");
        hosts[1].Available=true; hosts[1].NotifyStateChanged(); rootView.OnGotFocus(EventArgs.Empty); owner.Advance();
        Assert.AreEqual(0,closed);

        using var childBridge=new NativeDrawingPopupHost(rootView,null);
        using var childContent=new QueuedPopupContent(); using var childSource=new DrawingPopup();
        var childClosed=0; IDrawingPopupSurface? child=null;
        using var childSurface=child=childBridge.CreatePopup(childContent,childSource,() => { childClosed++; child!.Dispose(); });
        childSurface.Present(new Rect(0,0,100,30),new Size(200,80));
        var childView=(DrawingContentView)popups[1].Child!;
        hosts[2].NotifyStateChanged(); owner.Advance(); rootContent.Advance();
        Assert.AreEqual(0,closed,"A pending child handoff belongs to the same native popup family.");
        Assert.AreEqual(0,childClosed);
        hosts[2].Available=true; hosts[2].NotifyStateChanged(); childView.OnGotFocus(EventArgs.Empty); owner.Advance();
        hosts[2].Available=false; hosts[2].NotifyStateChanged(); owner.Advance();
        Assert.AreEqual(1,closed,"After readiness, a real family focus loss must dismiss again.");
        Assert.AreEqual(1,childClosed);
        Assert.AreEqual(1,hosts[1].Disposals); Assert.AreEqual(1,hosts[2].Disposals);
    }

    [TestMethod]
    public void NestedNativeSurfacesTranslateTheSamePaneThroughActualFrames()
    {
        var popups = new List<IPopup>();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => new Host { Available = true });
            return provider;
        });
        using var owner = new QueuedPopupContent();
        using var anchor = new DrawingContentView(owner);
        using var bridge = new NativeDrawingPopupHost(anchor, null);
        using var content = new QueuedPopupContent();
        using var source = new DrawingPopup();
        using var parent = (IDrawingNestedPopupSurface)bridge.CreatePopup(content, source, static () => { });
        var anchorBounds = new Rect(450, 80, 60, 20);
        var pane = new Rect(420, 0, 400, 600);
        var size = new Size(180, 140);
        parent.Present(anchorBounds, size, pane);
        var parentReport = (IPopupPlacementFeedback)popups[0];
        parentReport.OnPlacementResolved(new(anchorBounds, new Rect(510, 100, 180, 140), PopupPlacement.Bottom));

        using var children = new NativeDrawingPopupHost((DrawingContentView)popups[0].Child!, null);
        using var childContent = new QueuedPopupContent();
        using var childSource = new DrawingPopup();
        using var child = (IDrawingNestedPopupSurface)children.CreatePopup(childContent, childSource, static () => { });
        var childAnchor = new Rect(5, 20, 160, 32);
        var childSize = new Size(160, 90);
        Assert.AreEqual(new Rect(-90, -100, 400, 600), child.InheritedPlacementRegion);
        void PresentChild(object? sender, EventArgs args) => child.Present(childAnchor, childSize, child.InheritedPlacementRegion);
        children.GeometryChanged += PresentChild;
        PresentChild(null, EventArgs.Empty);
        ((IPopupPlacementFeedback)popups[1]).OnPlacementResolved(new(childAnchor, new Rect(-80, 20, 160, 90), PopupPlacement.Left));

        using var grandchildren = new NativeDrawingPopupHost((DrawingContentView)popups[1].Child!, null);
        using var grandContent = new QueuedPopupContent();
        using var grandSource = new DrawingPopup();
        using var grandchild = (IDrawingNestedPopupSurface)grandchildren.CreatePopup(grandContent, grandSource, static () => { });
        Assert.AreEqual(new Rect(-10, -120, 400, 600), grandchild.InheritedPlacementRegion);

        parent.Present(anchorBounds, size, new Rect(420, 0, 400, 385));
        Assert.AreEqual(new Rect(-10, -120, 400, 385), grandchild.InheritedPlacementRegion);
        parentReport.OnPlacementResolved(new(anchorBounds, new Rect(535, 120, 180, 140), PopupPlacement.Bottom));
        Assert.AreEqual(new Rect(-35, -140, 400, 385), grandchild.InheritedPlacementRegion);
        parent.Present(anchorBounds, size, null);
        Assert.IsNull(child.InheritedPlacementRegion);
        Assert.IsNull(grandchild.InheritedPlacementRegion);
        var movements = 0;
        grandchildren.GeometryChanged += (_, _) => movements++;
        parentReport.OnPlacementResolved(new(anchorBounds, new Rect(205, 142, 180, 140), PopupPlacement.Bottom));
        Assert.AreEqual(1, movements, "Translating the parent after unfolding must still move the third surface.");
        parentReport.OnPlacementResolved(new(anchorBounds, new Rect(205, 142, 180, 140), PopupPlacement.Bottom));
        Assert.AreEqual(1, movements, "Repeating the same mapped frame must remain idle.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeChildLightDismissCarriesFocusReturnToTheWholeFamily(bool focusMovedOutside)
    {
        var popups = new List<IPopup>();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => new Host { Available = true });
            return provider;
        });
        using var owner = new QueuedPopupContent();
        using var anchor = new DrawingContentView(owner);
        using var bridge = new NativeDrawingPopupHost(anchor, null);
        using var parentContent = new QueuedPopupContent();
        using var parentSource = new DrawingPopup();
        using var outside = new DrawingContentView(new QueuedPopupContent());
        var rootCalls = 0;
        var restore = false;
        IDrawingNativePopupSurface? family = null;
        using var root = family = (IDrawingNativePopupSurface)bridge.CreatePopup(parentContent, parentSource, () =>
        {
            rootCalls++;
            restore = family!.RestoreFocusAfterDismissal;
            family.Dispose();
        });
        root.Present(new Rect(0, 0, 60, 25), new Size(200, 120));
        var rootView = (DrawingContentView)popups[0].Child!;
        using var childBridge = new NativeDrawingPopupHost(rootView, null);
        using var childContent = new QueuedPopupContent();
        using var childSource = new DrawingPopup();
        using var child = childBridge.CreatePopup(childContent, childSource, static () => { });
        child.Present(new Rect(0, 0, 60, 25), new Size(150, 100));
        var childView = (DrawingContentView)popups[1].Child!;
        rootView.OnLostFocus(EventArgs.Empty);
        childView.OnLostFocus(EventArgs.Empty);
        popups[1].OnClosed(EventArgs.Empty);
        if (focusMovedOutside) outside.Focus();
        owner.Advance();
        parentContent.Advance();
        Assert.AreEqual(1, rootCalls);
        Assert.AreEqual(!focusMovedOutside, restore);
    }

    [TestMethod]
    public void NativePopupRetriesNativeFocusOnceWhenItsSurfaceBecomesReady()
    {
        var popups=new List<IPopup>(); var hosts=new List<Host>();
        using var providers=TestAppContext.OverrideProvider(_ =>
        {
            var provider=new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => { var host=new Host { Available=hosts.Count==0 }; hosts.Add(host); return host; });
            return provider;
        });
        using var owner=new QueuedPopupContent(); using var anchor=new DrawingContentView(owner);
        using var bridge=new NativeDrawingPopupHost(anchor,null);
        using var content=new QueuedPopupContent(); using var source=new DrawingPopup();
        var closed=0; IDrawingPopupSurface? native=null;
        using var surface=native=bridge.CreatePopup(content,source,() => { closed++; native!.Dispose(); });
        surface.Present(new Rect(0,0,100,30),new Size(300,120));
        var child=(DrawingContentView)popups[0].Child!;
        child.OnLostFocus(EventArgs.Empty); owner.Advance(); Assert.AreEqual(0,closed);
        var requests=0;
        hosts[1].NativeFocusRequested=() => { requests++; child.OnGotFocus(EventArgs.Empty); };
        hosts[1].Available=true; hosts[1].NotifyStateChanged(); owner.Advance();
        Assert.AreEqual(1,requests); Assert.IsTrue(child.IsFocused); Assert.AreEqual(0,closed);
        hosts[1].NotifyStateChanged(); owner.Advance();
        Assert.AreEqual(1,requests,"Settled readiness does not poll or steal focus again.");
        child.OnLostFocus(EventArgs.Empty); owner.Advance();
        Assert.AreEqual(1,closed,"A later genuine focus loss still dismisses the popup.");
    }

    [TestMethod]
    public void NativePopupReadinessCompletesARefusedFocusHandoffWithoutPolling()
    {
        var popups=new List<IPopup>(); var hosts=new List<Host>();
        using var providers=TestAppContext.OverrideProvider(_ =>
        {
            var provider=new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => { var host=new Host(); hosts.Add(host); return host; });
            return provider;
        });
        using var owner=new QueuedPopupContent(); using var anchor=new DrawingContentView(owner);
        using var bridge=new NativeDrawingPopupHost(anchor,null);
        using var content=new QueuedPopupContent(); using var source=new DrawingPopup();
        var closed=0; IDrawingPopupSurface? native=null;
        using var surface=native=bridge.CreatePopup(content,source,() => { closed++; native!.Dispose(); });
        surface.Present(new Rect(0,0,100,30),new Size(300,120));
        hosts[1].NotifyStateChanged(); owner.Advance(); Assert.AreEqual(0,closed);
        hosts[1].Available=true; hosts[1].NotifyStateChanged(); // The native host is ready but denies focus.
        owner.Advance(); Assert.AreEqual(1,closed);
        hosts[1].NotifyStateChanged(); owner.Advance();
        Assert.AreEqual(1,closed); Assert.AreEqual(1,hosts[1].Disposals);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeCloseAndOwnerRetirementDoNotWaitForPopupSurfaceReadiness(bool nativeDismissal)
    {
        var popups=new List<IPopup>(); var hosts=new List<Host>();
        using var providers=TestAppContext.OverrideProvider(_ =>
        {
            var provider=new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => { var host=new Host(); hosts.Add(host); return host; });
            return provider;
        });
        using var owner=new QueuedPopupContent(); using var anchor=new DrawingContentView(owner);
        using var bridge=new NativeDrawingPopupHost(anchor,null);
        using var content=new QueuedPopupContent(); using var source=new DrawingPopup();
        var closed=0; IDrawingPopupSurface? native=null;
        using var surface=native=bridge.CreatePopup(content,source,() => { closed++; native!.Dispose(); });
        surface.Present(new Rect(0,0,100,30),new Size(300,120));
        ((DrawingContentView)popups[0].Child!).OnLostFocus(EventArgs.Empty); // A focus check is pending.
        if (nativeDismissal) popups[0].OnClosed(EventArgs.Empty);
        else surface.Dispose(); // The owner closes its borrowed native surface before Loaded.
        owner.Advance();
        Assert.AreEqual(nativeDismissal ? 1 : 0,closed); Assert.AreEqual(1,hosts[1].Disposals);
        surface.Dispose(); anchor.Dispose(); owner.Advance();
        Assert.AreEqual(nativeDismissal ? 1 : 0,closed,"A late queued focus check after owner teardown must not close twice.");
    }

    [TestMethod]
    public void NativePopupRetiresContentBeforeDisconnectingItsNativeWindow()
    {
        var popups = new List<IPopup>();
        var hosts = new List<Host>();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new AsyncPopupProvider(popups);
            provider.RegisterDrawingContentViews(() => { var host = new Host(); hosts.Add(host); return host; });
            return provider;
        });
        using var owner = new QueuedPopupContent(); using var anchor = new DrawingContentView(owner);
        using var bridge = new NativeDrawingPopupHost(anchor, null);
        using var content = new QueuedPopupContent(); using var source = new DrawingPopup();
        using var surface = bridge.CreatePopup(content, source, static () => { });
        surface.Present(new Rect(0, 0, 100, 30), new Size(300, 120));
        var child = (DrawingContentView)popups[0].Child!;
        var disconnected = 0;
        ((AsyncPopupHandler)popups[0].Handler!).Disconnecting = () =>
        {
            disconnected++;
            Assert.IsTrue(child.IsDisposed, "Input/IME must disconnect before GTK destroys its native popup window.");
            Assert.AreEqual(1, hosts[1].Disposals, "Platform popup listeners must tolerate an already retired child.");
        };
        surface.Dispose(); surface.Dispose();
        Assert.AreEqual(1, disconnected);
        Assert.AreEqual(1, hosts[1].Disposals);
        Assert.IsFalse(content.IsDisposed, "The caller's drawing content remains borrowed.");
    }

    [TestMethod]
    public void NativeDrawingAdapterStretchesByDefaultAndHonorsExplicitDimensions()
    {
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => new Host());
            return provider;
        });
        using var content = new IndependentContent();
        using var view = new DrawingContentView(content);
        Assert.AreEqual(0d, view.Width); Assert.AreEqual(0d, view.Height);
        void Layout(double width, double height)
        {
            view.Measure(width, height); view.Arrange(new Rect(0, 0, width, height));
            Assert.AreEqual(view.LayoutRect.Width, content.LayoutRect.Width);
            Assert.AreEqual(view.LayoutRect.Height, content.LayoutRect.Height);
        }
        Layout(1000, 700);
        Assert.AreEqual(new Rect(0, 0, 1000, 700), view.LayoutRect);
        Layout(640, 480);
        Assert.AreEqual(new Rect(0, 0, 640, 480), view.LayoutRect);
        view.Width = 320; view.Height = 200;
        Layout(1000, 700);
        // A Stretch view held smaller than its slot is centred (WPF ArrangeCore).
        Assert.AreEqual(new Rect(340, 250, 320, 200), view.LayoutRect);
        view.Width = 0; view.Height = 0;
        Layout(1000, 700);
        Assert.AreEqual(new Rect(0, 0, 1000, 700), view.LayoutRect);
    }

    [TestMethod]
    public void NativeSurfaceDisposalDisconnectsBeforeSceneTreeInvalidation()
    {
        using var fixture = new Fixture();
        fixture.Host.SimulateNativeDisposal();
        Assert.IsNull(fixture.Adapter.Handler);
        Assert.AreEqual(1, fixture.Host.Disposals);
        Assert.AreEqual(1, fixture.Host.LeaseDisposals);
        fixture.Scene.Children.Remove(fixture.Button);
        fixture.Scene.Children.Add(fixture.Button);
        fixture.Scene.Dispose();
    }

    private sealed class IndependentContent : DrawingElement, IDrawingContent, IDrawingDamageSource
    {
        public bool Presented;
        public int RendererCreations;
        public Exception? RendererFailure;
        public Rect? PendingDamage { get; set; }
        public IndependentContent() { Focusable = true; }
        public IRenderSurfaceRenderer CreateRenderer()
        { RendererCreations++; if (RendererFailure != null) throw RendererFailure; return new EmptyRenderer(); }
        public IDisposable AcquirePresentation()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(IndependentContent));
            if (Presented) throw new InvalidOperationException("Already presented.");
            Presented = true; return new Presentation(this);
        }
        private sealed class Presentation(IndependentContent content) : IDisposable
        {
            private bool _disposed;
            public void Dispose() { if (_disposed) return; _disposed = true; content.Presented = false; }
        }
        private sealed class EmptyRenderer : IRenderSurfaceRenderer
        {
            public void Attach(IRenderSurface surface) { }
            public void Resize(RenderSurfaceInfo info) { }
            public void Render(RenderFrame frame) { }
            public void Detach() { }
        }
    }

    [TestMethod]
    public void GenericContentRoutesLayoutInputAndCanBeRemountedAfterViewDisposal()
    {
        // 容器替身只认识 DrawingContentView，不认识的类型由旧容器兜底
        // （见 TestAppContext.OverrideProvider）。using 保证断言失败抛异常时也会还原，
        // 所以这里不再需要手写 try/finally —— 手写那版正是把"还原"写成了"把主容器追加到自己身上"。
        var hosts = new List<Host>();
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => { var host = new Host(); hosts.Add(host); return host; });
            return provider;
        });

        using var content = new IndependentContent();
        using var view = new DrawingContentView(content);
        Assert.IsFalse(typeof(DrawingScene).IsAssignableFrom(content.GetType()));
        Assert.AreSame(content, hosts[0].Target);
        var presses = 0; content.PointerPressed += (_, _) => presses++;
        hosts[0].Target!.OnPointerPressed(Pointer(PointerPhase.Pressed));
        Assert.AreEqual(1, presses);
        view.Arrange(new Rect(5, 6, 80, 40));
        Assert.AreEqual(80d, content.LayoutRect.Width);
        Assert.AreEqual(0d, content.LayoutRect.X);
        var keys = 0; content.KeyDown += (_, _) => keys++;
        view.OnGotFocus(EventArgs.Empty); Assert.IsTrue(content.IsFocused);
        view.OnKeyDown(new(Key.Space)); Assert.AreEqual(1, keys);
        content.Focusable = false;
        content.InvalidateVisual();
        Assert.IsFalse(hosts[0].Focusable);
        content.Focusable = true;
        content.InvalidateVisual();
        Assert.IsTrue(hosts[0].Focusable);
        Assert.AreEqual(1, content.RendererCreations);
        Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingContentView(content));
        Assert.AreEqual(1, hosts[1].Disposals);
        Assert.IsTrue(content.Presented);
        view.Dispose();
        Assert.IsFalse(content.IsDisposed); Assert.IsFalse(content.IsFocused); Assert.IsFalse(content.Presented);
        Assert.AreEqual(1, hosts[0].Disposals); Assert.AreEqual(1, hosts[0].LeaseDisposals);
        using var remount = new DrawingContentView(content);
        Assert.IsTrue(content.Presented);
        content.Dispose();
        Assert.IsNull(remount.Handler); Assert.IsFalse(content.Presented);
        Assert.AreEqual(1, hosts[2].Disposals);
    }

    [TestMethod]
    public void HostingBelongsToRenderWithoutDrawControlsImplementationDependency()
    {
        var render = typeof(IRenderSurface).Assembly;
        Assert.AreSame(render, typeof(IDrawingContent).Assembly);
        Assert.AreSame(render, typeof(DrawingContentView).Assembly);
        Assert.IsFalse(render.GetReferencedAssemblies().Any(a => a.Name is "Mxui.DrawControls" or "Mxui.Controls"));
        Assert.AreEqual(typeof(IDrawingContent), typeof(DrawingContentView).GetProperty("Content")!.PropertyType);
    }

    [TestMethod]
    public void ContentViewCanDecorateRendererWithoutDependingOnItsBackend()
    {
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => new Host());
            return provider;
        });
        using var content = new IndependentContent();
        var calls = 0;
        using var view = new DrawingContentView(content, renderer =>
        {
            calls++;
            return renderer;
        });
        Assert.AreEqual(1, calls);
        Assert.IsTrue(content.Presented);
    }

    [TestMethod]
    public void ContentViewForwardsDamageToSupportingHost()
    {
        Host? host = null;
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host = new Host { Available = true });
            return provider;
        });
        using var content = new IndependentContent();
        using var view = new DrawingContentView(content);
        Assert.IsNotNull(host);
        Assert.IsNull(host.LastDamage); // First frame must repaint the whole surface.
        host.EmitFrame();

        var damage = new Rect(7, 8, 9, 10);
        content.PendingDamage = damage;
        content.InvalidateVisual();
        Assert.AreEqual(damage, host.LastDamage);
        host.EmitFrame();

        content.PendingDamage = null;
        content.InvalidateVisual();
        Assert.IsNull(host.LastDamage);
    }
}
