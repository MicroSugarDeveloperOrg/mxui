#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
using PopupWidget = Gtk.Popover;
using MicroSugar.Mxui.GTK4.Rendering;
using SoftwarePopupHost = MicroSugar.Mxui.GTK4.Rendering.Gtk4RenderSurfaceHost;
#else
using MicroSugar.Mxui.GTK;
using PopupWidget = MicroSugar.Mxui.GTK.Native.Gtk.Popover;
using MicroSugar.Mxui.GTK.Rendering;
using SoftwarePopupHost = MicroSugar.Mxui.GTK.Rendering.GtkRenderSurfaceHost;
#endif
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void NativePopupCanOpenAfterAnAttemptWithoutAnAnchor()
    {
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        try
        {
#if MXUI_TEST_GTK4
            var app = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK4().Build();
#else
            var app = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK().Build();
#endif
            app.ExitMode = AppExitMode.Never;
            using var anchor = new Button { Content = "Open" };
            using var window = new Window { Content = anchor, Width = 320, Height = 240 };
            using var child = new TextBlock { Text = "Popup" };
            using var popup = new Popup { Child = child };
            var opened = 0;
            popup.Opened += (_, _) => opened++;
            window.Show();
            try
            {
                Pump();
                popup.Open();
                Assert.IsFalse(popup.IsOpen);
                Assert.AreEqual(0, opened);
                popup.PlacementTarget = anchor;
                popup.Open();
                Pump();
                Assert.IsTrue(popup.IsOpen);
                Assert.AreEqual(1, opened);
                popup.Close();
                Pump();
            }
            finally { window.Close(); }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private sealed class ObservedPopup(IPopup view, Gtk.Popover popover)
    {
        internal IPopup View => view;
        internal Gtk.Popover Popover => popover;
    }
    private sealed class PopupProbeHandler(Action<IPopup,Gtk.Popover> observe) : PopupHandler
    {
        protected override void ConnectHandler(IPopup view, PlatformView<PopupWidget> platform)
        {
            base.ConnectHandler(view,platform);
#if MXUI_TEST_GTK4
            if(platform.View is { } popover) observe(view,popover);
#else
            if (platform.View is not null) observe(view, (Gtk.Popover)((IPlatformView)platform).View!);
#endif
        }
    }
    private sealed class PopupProbeProvider(Action<IPopup,Gtk.Popover> observe) : ViewHandlerProvider
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
            => typeof(IPopup).IsAssignableFrom(type)?new PopupProbeHandler(observe):base.OnCreateViewHandler(type);
    }

    [TestMethod,TestCategory("GtkDisplay")]
    [DataRow(DrawingPopupPresentationMode.Scene,false,false)]
    [DataRow(DrawingPopupPresentationMode.Native,false,false)]
#if !MXUI_TEST_GTK4
    [DataRow(DrawingPopupPresentationMode.Scene,true,false)]
    [DataRow(DrawingPopupPresentationMode.Native,true,false)]
    [DataRow(DrawingPopupPresentationMode.Native,true,true)]
#endif
    public void NativeDrawingMenuKeepsItsAncestorsMappedAndChromeTransparentAcrossKeyboardSubmenus(DrawingPopupPresentationMode mode,bool nativeKeys,bool activateSourceBeforeKeys)
        => VerifyNativeDrawingMenu(mode, nativeKeys, activateSourceBeforeKeys, DrawingMenuOpenTrigger.Click);

#if !MXUI_TEST_GTK4
    [TestMethod, TestCategory("GtkDisplay")]
    public void HoverMenuKeepsItsPopupWhenFocusReturnsToTheSource()
        => VerifyNativeDrawingMenu(DrawingPopupPresentationMode.Native, true, true, DrawingMenuOpenTrigger.Hover);
#endif

    private void VerifyNativeDrawingMenu(DrawingPopupPresentationMode mode, bool nativeKeys,
        bool activateSourceBeforeKeys, DrawingMenuOpenTrigger trigger)
    {
        if(!OperatingSystem.IsWindows()) Assert.Inconclusive("This native pointer/GDK event probe requires the Windows GTK runtime.");
        InitializeToolkit();
        var previous=MxuiApplication.SharedApplication;
        var popups=new List<ObservedPopup>(); var events=new List<string>();
        var lifecycle=new ApplicationLifeCycle();
        ApplicationBuilder.UseMxuiApp(()=>new RenderSampleApp()).UseTestRenderHost(()=>new SoftwarePopupHost()).Use(()=>lifecycle).UseDispatcher<MxuiDispatcher>()
            .UseViewHandler(()=>
            {
                var provider=new PopupProbeProvider((view,popover)=>
                {
                    var id=popups.Count; popups.Add(new(view,popover));
                    view.Opened+=(_,_)=>events.Add($"{id}: opened stays={view.StaysOpen}");
                    view.Closed+=(_,_)=>events.Add($"{id}: closed stays={view.StaysOpen}");
                });
                return provider;
            }).Build();
        using var scene=new DrawingScene(null); using var styles=AntDesignStyles.Attach(scene);
        var menu=new DrawingMenu { SubMenuTrigger = trigger }; var file=new DrawingMenuItem { Header="File" }; var next=new DrawingButton { Content="After" };
        var export=new DrawingMenuItem { Header="Export" }; var format=new DrawingMenuItem { Header="Image format" }; var png=new DrawingMenuItem { Header="PNG" };
        var calls=0; png.Command=new Command(()=>calls++); format.Items.Add(png); export.Items.Add(format);
        file.Items.Add(new DrawingMenuItem { Header="New" }); file.Items.Add(export); menu.Items.Add(file);
        var edit=new DrawingMenuItem { Header="Edit" }; edit.Items.Add(new DrawingMenuItem { Header="Execute" }); menu.Items.Add(edit);
        var panel=new DrawingStack { PopupPresentationMode=mode }; panel.Children.Add(menu); panel.Children.Add(next); scene.Content=panel;
        using var view=new DrawingContentView(scene); using var shell=new Window { Title="GTK native Popup contract",Width=1200,Height=800,Content=view };
        var window=(Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            ShowWindow(window); Settle();
#if MXUI_TEST_GTK4
            file.Focus(); file.OnClick(new ClickEventArgs(isKeyboardOriginated:true)); Settle();
#else
            var rootHost=(MicroSugar.Mxui.Rendering.IRenderSurfaceHost)view.Handler!.GetType().GetField("_host",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(view.Handler)!;
            var point=new Point(file.LayoutRect.Width/2,file.LayoutRect.Height/2);
            for(IDrawingElement? node=file;node is not null&&!ReferenceEquals(node,scene);node=node.VisualParent) point=new(point.X+node.LayoutRect.X,point.Y+node.LayoutRect.Y);
            NativePointerClick(rootHost,window,point); Settle();
#endif
            Assert.AreEqual(mode==DrawingPopupPresentationMode.Native?1:0,popups.Count); Assert.IsTrue(file.IsSubMenuOpen);
            var first=popups.FirstOrDefault(); var chrome=first is null?default:ObservePopoverChrome(first.Popover);
            TestContext.WriteLine($"{chrome}");
            if(first is not null) Assert.IsFalse(NativeDismiss(first.Popover),"Core owns drawing-family light dismissal before and after nested surfaces are mapped.");
#if !MXUI_TEST_GTK4
            if(first?.Popover.Window is { } popupWindow)
            {
                using var pixels=new Gdk.Pixbuf(Capture(popupWindow.Handle,0,0,first.Popover.AllocatedWidth,first.Popover.AllocatedHeight));
                var path=Path.Combine(TestContext.TestRunResultsDirectory!,$"gtk3-popup-{mode}-{nativeKeys}-{activateSourceBeforeKeys}.png");
                pixels.Save(path,"png"); TestContext.AddResultFile(path);
            }
#endif
            void Key(Key key)
            {
                if(activateSourceBeforeKeys) { window.Present(); view.Focus(); Settle(); }
#if !MXUI_TEST_GTK4
                if(nativeKeys) NativePopupKey(window,key);
                else
#endif
                { shell.OnKeyDown(new(key)); shell.OnKeyUp(new(key)); }
                Settle();
            }
            if (trigger == DrawingMenuOpenTrigger.Hover)
            {
                Assert.IsNotNull(first);
                Assert.IsTrue(first.View.StaysOpen);
                window.Present();
                view.Focus();
                Settle();
                Assert.AreSame(view, shell.FocusedView);
                Assert.IsTrue(scene.IsFocused);
                Assert.IsTrue(file.IsSubMenuOpen);
                Assert.IsTrue(first.View.IsOpen);
                return;
            }
            Key(MicroSugar.Mxui.Input.Key.End);
            if(activateSourceBeforeKeys)
            {
                Assert.IsFalse(file.IsSubMenuOpen,"Moving native focus back to the source surface deliberately ends its transient popup family.");
                Assert.IsTrue(popups.All(item=>!item.View.IsOpen));
                return;
            }
            Assert.AreSame(export,((DrawingScene)((DrawingContentView)shell.FocusedView!).Content!).FocusedElement);
            if(first is not null) TestContext.WriteLine($"Before child: rootStays={first.View.StaysOpen}; nativeDismiss={NativeDismiss(first.Popover)}");
            Key(MicroSugar.Mxui.Input.Key.Right);
            if(first is not null) TestContext.WriteLine($"After child: rootOpen={first.View.IsOpen}; rootStays={first.View.StaysOpen}; nativeDismiss={NativeDismiss(first.Popover)}; events={string.Join("; ",events)}");
            Assert.IsTrue(file.IsSubMenuOpen,"Opening a child must not retire its owning native menu.");
            Assert.IsTrue(export.IsSubMenuOpen);
            if(first is not null) { Assert.IsTrue(first.View.IsOpen); Assert.AreEqual(2,popups.Count); }
            Key(MicroSugar.Mxui.Input.Key.Right);
            Assert.IsTrue(file.IsSubMenuOpen); Assert.IsTrue(export.IsSubMenuOpen); Assert.IsTrue(format.IsSubMenuOpen);
            Key(MicroSugar.Mxui.Input.Key.Return); Assert.AreEqual(1,calls); Assert.IsFalse(file.IsSubMenuOpen);
            file.OnClick(new ClickEventArgs(isKeyboardOriginated:true)); Settle(); Key(MicroSugar.Mxui.Input.Key.Tab);
            Assert.IsFalse(file.IsSubMenuOpen); Assert.AreSame(next,scene.FocusedElement);
#if !MXUI_TEST_GTK4
            if(first is not null)
            {
                Assert.IsTrue(chrome.TransparentBackground,"A drawing Popup must not inherit an opaque native background.");
                Assert.AreEqual(0,chrome.BottomBorder,"The native tail uses the popover's computed bottom border.");
            }
#endif
        }
        finally
        {
            TestContext.WriteLine(string.Join(Environment.NewLine,events));
            HideWindow(window); window.Destroy();
            ((IApplicationLifeCycle)lifecycle).OnStopped().GetAwaiter().GetResult();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null,previous);
        }
    }

#if MXUI_TEST_GTK4
    private static bool NativeDismiss(Gtk.Popover popover)=>popover.GetAutohide();
    private static string ObservePopoverChrome(Gtk.Popover popover)=>$"GTK4: autohide={popover.GetAutohide()}; hasArrow={popover.GetHasArrow()}";
#else
    private static bool NativeDismiss(Gtk.Popover popover)=>gtk_popover_get_modal(popover.Handle) != 0;
    private static void NativePopupKey(Gtk.Window window,Key key)
    {
        var template=(Gdk.EventKey)Gdk.EventHelper.New(Gdk.EventType.KeyPress);
        template.Window=window.Focus?.Window??window.Window;
        var input=(Gdk.EventKey)Gdk.EventHelper.Copy(template); template.Window=null; Gdk.EventHelper.Free(template);
        try
        {
            input.KeyValue=(uint)(key switch { Key.End=>Gdk.Key.End,Key.Right=>Gdk.Key.Right,Key.Return=>Gdk.Key.Return,Key.Tab=>Gdk.Key.Tab,_=>throw new ArgumentOutOfRangeException(nameof(key)) });
            SetDevice(input.Handle,Gdk.Display.Default.DefaultSeat.Keyboard.Handle);
            MainDoEvent(input.Handle); input.Type=Gdk.EventType.KeyRelease; MainDoEvent(input.Handle);
        }
        finally { Gdk.EventHelper.Free(input); }
    }
    private readonly record struct PopoverChrome(bool TransparentBackground,int BottomBorder,string Classes);
    private static PopoverChrome ObservePopoverChrome(Gtk.Popover popover)
    {
        var style=popover.StyleContext; var state=popover.StateFlags;
        return new(style.BackgroundAlpha(state)==0,style.BorderBottom(state),string.Join(",",style.ListClasses()));
    }
#endif
}
