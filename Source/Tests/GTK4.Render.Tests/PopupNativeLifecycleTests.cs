using System.Reflection;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void NativePopupResizeCloseReopenAndOwnerDisposalKeepRendererAndAllocationValid(bool animations)
    {
        InitializeToolkit();
        var previous=MxuiApplication.SharedApplication; var phase="initialize";
        var warnings=new List<string>(); var nativeEvents=new List<string>(); var popups=new List<ObservedPopup>();
        var drawingMutations=new List<string>(); DrawingContentView? ownerView=null;
        var popupFrames=new Dictionary<IPopup,int>();
        var nativeUnmaps=new HashSet<IPopup>();
        var ownerFrames=0; IRenderSurfaceHost? ownerHost=null, closingHost=null;
        EventHandler ownerFrame=(_,_)=>ownerFrames++;
        EventHandler? closeFromChildFrame=null;
        var renderFailures=new List<string>();
        using var diagnostics=RenderPerformanceDiagnostics.Subscribe(sample=>
        { if(sample.Stage=="Surface.Failed") renderFailures.Add($"{phase}: {sample.Subject}"); });
        GLib.LogFunc capture=(domain,level,message)=>
        { lock(warnings) warnings.Add($"{phase}: {domain}/{level}: {message}"); };
        var domains=new[]{"Gtk","Gsk","Gdk","GLib-GObject"};
        var handlers=domains.Select(domain=>GLib.Functions.LogSetHandler(domain,GLib.LogLevelFlags.LevelWarning|GLib.LogLevelFlags.LevelCritical,capture)).ToArray();
        ApplicationBuilder.UseMxuiApp(()=>new RenderSampleApp()).UseTestRenderHost(()=>new Gtk4RenderSurfaceHost())
            .Use(()=>new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
            .UseViewHandler(()=>
            {
                var provider=new PopupProbeProvider((popup,native)=>
                {
                    var id=popups.Count; popups.Add(new(popup,native));
                    popup.Opened+=(_,_)=>
                    {
                        nativeEvents.Add($"{DateTime.Now:HH:mm:ss.fff} {phase}: {id} native=0x{native.Handle.DangerousGetHandle():x} opened parent={native.GetParent()?.GetType().Name} mapped={native.GetMapped()} allocation={native.GetWidth()}x{native.GetHeight()}");
                        if(!popupFrames.ContainsKey(popup) && PopupSurfaceHost(popup.Child as DrawingContentView) is { } host)
                        { popupFrames.Add(popup,0); host.Frame+=(_,_)=>popupFrames[popup]++; }
                    };
                    popup.Closed+=(_,_)=>nativeEvents.Add($"{DateTime.Now:HH:mm:ss.fff} {phase}: {id} closed mapped={native.GetMapped()}");
                    void NativeChange(string action)
                    {
                        var entry=$"{DateTime.Now:HH:mm:ss.fff} {phase}: {id} native {action}; ownerDrawing={PopupSurfaceIsDrawing(ownerView)} childDrawing={PopupSurfaceIsDrawing(popup.Child as DrawingContentView)}";
                        nativeEvents.Add(entry);
                        if(PopupSurfaceIsDrawing(ownerView)||PopupSurfaceIsDrawing(popup.Child as DrawingContentView)) drawingMutations.Add(entry);
                    }
                    native.OnMap+=(_,_)=>NativeChange("map");
                    native.OnUnmap+=(_,_)=> { NativeChange("unmap"); nativeUnmaps.Add(popup); };
                });
                return provider;
            }).Build();
        using var scene=new DrawingScene(null) { AnimationsEnabled=animations };
        using var styles=AntDesignStyles.Attach(scene);
        var anchor=new DrawingButton { Content="Open",Width=240,Height=44 };
        var panel=new DrawingStack(); panel.Children.Add(anchor); scene.Content=panel;
        using var view=new DrawingContentView(scene); ownerView=view;
        using var shell=new Window { Width=1200,Height=800,Content=view,Title="GTK4 popup native lifecycle" };
        var window=(Gtk.Window)shell.Handler!.PlatformView!.View!;
        ownerHost=PopupSurfaceHost(view)!; ownerHost.Frame+=ownerFrame;
        var label=new DrawingTextBlock { Text="Initial popup content",Wrapping=TextLayoutWrapping.Wrap };
        var content=new DrawingStack(); content.Children.Add(label); content.Children.Add(new DrawingTextBox { Height=44 });
        using var popup=new DrawingFlyout { PresentationMode=DrawingPopupPresentationMode.Native,Content=content,Width=300,MaxPopupHeight=320 };
        try
        {
            phase="show owner"; ShowWindow(window); Settle();
            for(var cycle=0;cycle<2;cycle++)
            {
                phase=$"{cycle} open"; Assert.IsTrue(popup.ShowAt(anchor)); Settle(); Assert.IsTrue(popup.IsOpen);
                phase=$"{cycle} mapped resize";
                popup.Width=300+cycle*20; popup.HorizontalOffset=cycle*7;
                label.Text=string.Join(" ",Enumerable.Repeat("Wrapping popup content",cycle+2)); Settle();
                Assert.IsTrue(popup.IsOpen); Assert.IsTrue(popups.Last().Popover.GetMapped());
                phase=$"{cycle} close"; popup.Close(); Settle(); Assert.IsFalse(popup.IsOpen);
                phase=$"{cycle} immediate reopen"; Assert.IsTrue(popup.ShowAt(anchor)); popup.CloseImmediately();
                Assert.IsTrue(popup.ShowAt(anchor)); Settle(); Assert.IsTrue(popup.IsOpen);
                phase=$"{cycle} immediate close"; popup.CloseImmediately(); Settle();
            }
            scene.ScheduleBeforeRender(()=>{ phase="beforeRender open"; Assert.IsTrue(popup.ShowAt(anchor)); });
            Settle(); Assert.IsTrue(popup.IsOpen);
            scene.ScheduleBeforeRender(()=>
            {
                phase="beforeRender resize/reanchor"; popup.Width=380; popup.HorizontalOffset=18;
                label.Text="Changed by the ordinary scene preparation queue before its next native presentation.";
            });
            Settle(); Assert.IsTrue(popup.IsOpen);
            scene.ScheduleBeforeRender(()=>{ phase="beforeRender close"; popup.CloseImmediately(); });
            Settle(); Assert.IsFalse(popup.IsOpen);
            using(var menu=new DrawingContextMenu { PresentationMode=DrawingPopupPresentationMode.Native })
            {
                menu.Items.Add(new DrawingMenuItem { Header="Animated native context menu" });
                phase="animated menu open"; Assert.IsTrue(menu.Open(anchor)); Settle();
                var nativeMenu=popups.Last().View; Assert.IsTrue(popupFrames[nativeMenu]>0,"The child GTK draw callback must have produced real frames before closing.");
                var framesBeforeClose=ownerFrames+popupFrames[nativeMenu];
                phase="animated menu close request"; menu.Close();
                Assert.AreEqual(animations,menu.IsClosing,"The animated branch must hold a real theme closing deferral until its render frames complete.");
                phase="animated menu frames"; Settle(); Assert.IsFalse(menu.IsOpen);
                if(animations) Assert.IsTrue(ownerFrames+popupFrames[nativeMenu]>framesBeforeClose,"The closing deferral must complete through actual owner or child GTK draw callbacks.");
            }
            phase="child draw close setup"; Assert.IsTrue(popup.ShowAt(anchor)); Settle();
            var childPopup=popups.Last();
            closingHost=PopupSurfaceHost(childPopup.View.Child as DrawingContentView)!;
            var closedDuringChildDraw=false;
            closeFromChildFrame=(_,_)=>
            {
                closingHost.Frame-=closeFromChildFrame;
                phase="child draw close callback";
                Assert.IsTrue(PopupSurfaceIsDrawing(childPopup.View.Child as DrawingContentView),"The native drawing callback must still be borrowing the child renderer.");
                closedDuringChildDraw=true;
                nativeEvents.Add($"{DateTime.Now:HH:mm:ss.fff} {phase}: actual childDrawing=True");
                popup.CloseImmediately();
                Assert.IsFalse(popup.IsOpen,"Managed popup retirement must remain synchronous.");
                Assert.IsTrue(childPopup.Popover.GetMapped(),"Native unmapping must wait until the borrowing draw callback returns.");
            };
            closingHost.Frame+=closeFromChildFrame;
            closingHost.RequestFrame(); Settle();
            Assert.IsTrue(closedDuringChildDraw,"A real native child draw callback must execute the close operation.");
            Assert.IsFalse(popup.IsOpen);
            Assert.IsTrue(nativeUnmaps.Contains(childPopup.View),"The queued native close must finish after the child draw callback returns.");
            phase="owner disposal while open"; Assert.IsTrue(popup.ShowAt(anchor)); Settle();
            window.SetVisible(false); window.Destroy(); Settle();
            lock(warnings)
                Assert.IsFalse(warnings.Any(message=>message.Contains("GSK_IS_RENDERER",StringComparison.Ordinal)||message.Contains("without a current allocation",StringComparison.Ordinal)),string.Join(Environment.NewLine,warnings));
            Assert.AreEqual(0,renderFailures.Count,string.Join(Environment.NewLine,renderFailures));
            Assert.AreEqual(0,drawingMutations.Count,"Native popup mapping must occur outside GTK's draw/snapshot callback."+Environment.NewLine+string.Join(Environment.NewLine,drawingMutations));
        }
        finally
        {
            phase="cleanup"; window.SetVisible(false); window.Destroy(); Pump();
            foreach(var entry in warnings) TestContext.WriteLine(entry);
            foreach(var entry in nativeEvents) TestContext.WriteLine(entry);
            foreach(var entry in renderFailures) TestContext.WriteLine(entry);
            TestContext.WriteLine($"Actual owner GTK frames: {ownerFrames}; popup GTK frames: {string.Join(",",popupFrames.Values)}");
            if(ownerHost is not null) ownerHost.Frame-=ownerFrame;
            if(closingHost is not null && closeFromChildFrame is not null) closingHost.Frame-=closeFromChildFrame;
            for(var index=0;index<domains.Length;index++) GLib.Functions.LogRemoveHandler(domains[index],handlers[index]);
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null,previous);
            GC.KeepAlive(capture);
        }
    }

    private static bool PopupSurfaceIsDrawing(DrawingContentView? view)
    {
        var host=PopupSurfaceHost(view);
        return host?.GetType().GetField("_drawing",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(host) is true;
    }

    private static IRenderSurfaceHost? PopupSurfaceHost(DrawingContentView? view) => view?.Handler is { } handler
        ? handler.GetType().GetField("_host",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(handler) as IRenderSurfaceHost : null;
}
