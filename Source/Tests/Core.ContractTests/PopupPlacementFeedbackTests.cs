using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class PopupPlacementFeedbackTests
{
    private IMxuiApplication? _application;
    [TestInitialize] public void SaveApplication() => _application=MxuiApplication.SharedApplication;
    [TestCleanup] public void RestoreApplication() => MxuiApplication.SharedApplication=_application!;
    private sealed class Receipt : Popup, IPopupAnchorBounds, IPopupPlacementFeedback
    {
        public Rect? AnchorBounds { get; set; }
        public PopupPlacementResult? Result;
        public void OnPlacementResolved(PopupPlacementResult result) => Result=result;
    }
    [TestMethod]
    public void ReportsMeasuredLocalGeometryAndActualNativeSideOnlyWhileOpen()
    {
        _=TestAppContext.EnsureInitialized();
        using var popup=new Receipt { AnchorBounds=new Rect(-300,140,80,30),Placement=PopupPlacement.Bottom };
        var actual=new Rect(-340,-40,180,160);
        PopupPlacementFeedback.Report(popup,actual); Assert.IsNull(popup.Result);
        popup.OnOpened(EventArgs.Empty); PopupPlacementFeedback.Report(popup,actual);
        Assert.AreEqual(new PopupPlacementResult(popup.AnchorBounds.Value,actual,PopupPlacement.Top),popup.Result);
        PopupPlacementFeedback.Report(popup,new Rect(0,0,0,0)); Assert.AreEqual(new Rect(-340,-40,180,160),popup.Result!.Value.ContentBounds);
        PopupPlacementFeedback.Report(popup,actual,PopupPlacement.Left); Assert.AreEqual(PopupPlacement.Left,popup.Result!.Value.Placement);
        popup.OnClosed(EventArgs.Empty); popup.Result=null; PopupPlacementFeedback.Report(popup,actual); Assert.IsNull(popup.Result);
    }
    [TestMethod]
    [DataRow(PopupPlacement.Bottom,0,-120,PopupPlacement.Top)]
    [DataRow(PopupPlacement.Top,0,40,PopupPlacement.Bottom)]
    [DataRow(PopupPlacement.Right,-200,0,PopupPlacement.Left)]
    [DataRow(PopupPlacement.Left,80,0,PopupPlacement.Right)]
    [DataRow(PopupPlacement.Bottom,-140,40,PopupPlacement.Bottom)]
    [DataRow(PopupPlacement.Bottom,0,-80,PopupPlacement.Top)]
    public void SlidingAndFlippingPreserveTheCorrectAxis(PopupPlacement requested,int x,int y,PopupPlacement expected)
        => Assert.AreEqual(expected,PopupPlacementFeedback.ResolveSide(new Rect(0,0,80,40),new Rect(x,y,160,120),requested));
    [TestMethod]
    public void ExplicitNativePositionFlipsWithTheSameGapAndClampsNegativeOriginWorkAreas()
    {
        var anchor=new Rect(-300,850,100,40); var requested=new Rect(-320,902,240,180); var work=new Rect(-600,0,600,1000);
        var actual=PopupAnchorPlacement.Fit(anchor,requested,work,PopupPlacement.Bottom,true);
        Assert.AreEqual(new Rect(-320,658,240,180),actual);
        Assert.AreEqual(12d,anchor.Top-actual.Bottom);
        Assert.AreEqual(new Rect(-320,820,240,180),PopupAnchorPlacement.Fit(anchor,requested,work,PopupPlacement.Bottom,false));
    }

    private sealed class Host : IDrawingPopupSurfaceHost
    {
        public event EventHandler? GeometryChanged { add { } remove { } }
        public Size Size;
        public Action? OnPresent;
        public bool Transparent;
        public IDrawingPopupSurface CreatePopup(IDrawingContent content,IDrawingPopupPresentation popup,Action closed)
        { Transparent=popup is IDrawingNativePopupTransparency {IsEnableTransparent:true}; return new Surface(this,content); }
        private sealed class Surface(Host host,IDrawingContent content) : IDrawingPopupSurface
        {
            public void Present(Rect anchorBounds,Size size) { host.Size=size; content.OnLoaded(); host.OnPresent?.Invoke(); }
            public void Dispose() => content.OnUnloaded();
        }
    }
    [TestMethod]
    public void TransparencyDefaultsOnSupportsStyleAndLocalOverrideAndReopensWithNewConfiguration()
    {
        using var scene=new DrawingScene(null); var host=new Host(); scene.SetPopupSurfaceHost(host);
        var anchor=new DrawingButton { Width=100,Height=40,Theme=null }; scene.Content=anchor;
        scene.Measure(1200,800); scene.Arrange(new Rect(0,0,1200,800)); scene.OnLoaded();
        using var popup=new DrawingFlyout { Width=200,Height=80,PresentationMode=DrawingPopupPresentationMode.Native };
        Assert.IsTrue(popup.IsEnableTransparent);
        var sheet=new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPopup>(),
            [new DrawingStyleSetter(DrawingPopup.IsEnableTransparentProperty,false)])]);
        using(var lease=sheet.AttachScope(popup))
        {
            Assert.IsFalse(popup.IsEnableTransparent);
            popup.IsEnableTransparent=true; Assert.IsTrue(popup.IsEnableTransparent);
            popup.ClearValue(DrawingPopup.IsEnableTransparentProperty); Assert.IsFalse(popup.IsEnableTransparent);
        }
        Assert.IsTrue(popup.IsEnableTransparent);
        Assert.IsTrue(popup.ShowAt(anchor)); Assert.IsTrue(host.Transparent);
        popup.IsEnableTransparent=false; Assert.IsFalse(popup.IsOpen);
        Assert.IsTrue(popup.ShowAt(anchor)); Assert.IsFalse(host.Transparent);
        popup.CloseImmediately();
    }
    [TestMethod]
    public void FirstNativePaintMetricsAreNotLostDuringPlacement()
    {
        using var scene=new DrawingScene(null); var host=new Host(); scene.SetPopupSurfaceHost(host);
        var anchor=new DrawingButton { Width=100,Height=40,Theme=null }; scene.Content=anchor;
        scene.Measure(1200,800); scene.Arrange(new Rect(0,0,1200,800)); scene.OnLoaded();
        using var popup=new DrawingFlyout { Width=40,Height=30,PresentationMode=DrawingPopupPresentationMode.Native };
        host.OnPresent=()=>{ host.OnPresent=null; popup.Width=200; };
        Assert.IsTrue(popup.ShowAt(anchor));
        Assert.AreEqual(200d,host.Size.Width,"A synchronous native paint may publish the first intrinsic metrics while Present is running.");
        Assert.AreEqual(200d,popup.LayoutRect.Width);
        popup.CloseImmediately();
    }

    [TestMethod]
    public void NativeSelectReservesShadowSpaceWithoutWideningItsContent()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        var host = new Host();
        scene.SetPopupSurfaceHost(host);
        using var select = new DrawingComboBox
        {
            Width = 250,
            ItemsSource = new[] { "Alpha", "Alpine", "Beta" },
            PopupPresentationMode = DrawingPopupPresentationMode.Native
        };
        scene.Content = select;
        scene.Measure(1200, 800);
        scene.Arrange(new Rect(0, 0, 1200, 800));
        scene.OnLoaded();

        select.IsDropDownOpen = true;
        var popup = select.DropDownPopup;
        Assert.IsTrue(host.Transparent);
        Assert.AreEqual(new Thickness(16, 12, 16, 20), popup.NativeSurfacePadding);
        Assert.AreEqual(select.LayoutRect.Width, popup.LayoutRect.Width);
        Assert.AreEqual(popup.LayoutRect.Width + 32, host.Size.Width);
        Assert.AreEqual(popup.LayoutRect.Height + 32, host.Size.Height);
        Assert.AreEqual(new Point(16, 12), new Point(popup.LayoutRect.X, popup.LayoutRect.Y));

        popup.CloseImmediately();
        popup.IsEnableTransparent = false;
        select.IsDropDownOpen = true;
        Assert.IsFalse(host.Transparent);
        Assert.AreEqual(default, popup.NativeSurfacePadding);
        Assert.AreEqual(popup.LayoutRect.Size, host.Size);
    }
    [TestMethod]
    public void NativeArrowUsesActualBoundsDeduplicatesAndReleasesThemePadding()
    {
        using var scene=new DrawingScene(null); var host=new Host(); scene.SetPopupSurfaceHost(host);
        var anchor=new DrawingButton { Width=100,Height=40,Theme=null }; scene.Content=anchor;
        scene.Measure(1200,800); scene.Arrange(new Rect(0,0,1200,800)); scene.OnLoaded();
        using var styles=AntDesignStyles.Attach(scene);
        using var menu=new DrawingMenuFlyout { Width=240,MenuPlacement=DrawingDropdownPlacement.BottomRight,PresentationMode=DrawingPopupPresentationMode.Native };
        menu.Items.Add(new DrawingMenuItem { Header="Export" }); DropdownAssist.SetShowArrow(menu,true);
        Assert.IsTrue(menu.ShowAt(anchor));
        Assert.AreEqual(new Thickness(10),menu.NativeSurfacePadding); Assert.AreEqual(260d,host.Size.Width);
        Assert.AreEqual(10d,menu.LayoutRect.X);
        var observer=(IDrawingNativePopupPlacementObserver)menu; var count=0; menu.PlacementChanged+=(_,_)=>count++;
        var receipt=new PopupPlacementResult(new Rect(500,640,100,40),new Rect(450,400,240,200),PopupPlacement.Top);
        observer.OnNativePopupPlaced(receipt); observer.OnNativePopupPlaced(receipt);
        Assert.AreEqual(1,count); Assert.AreEqual(receipt,menu.NativePlacementResult);
        Assert.AreEqual(DrawingDropdownPlacement.TopRight,menu.ActualPlacement); Assert.AreEqual(menu.LayoutRect.Height,menu.AnchorPoint.Y);
        Assert.IsTrue(menu.AnchorPoint.X>=14 && menu.AnchorPoint.X<=menu.LayoutRect.Width-14);
        DropdownAssist.SetShowArrow(menu,false); Assert.AreEqual(default,menu.NativeSurfacePadding); Assert.AreEqual(240d,host.Size.Width);
        menu.CloseImmediately(); Assert.IsNull(menu.NativePlacementResult);
        observer.OnNativePopupPlaced(receipt); Assert.IsNull(menu.NativePlacementResult);
        Assert.IsTrue(menu.ShowAt(anchor)); Assert.IsNull(menu.NativePlacementResult); menu.CloseImmediately();
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void PlacementReceiptsHaveBoundedCostAndNoAllocationInTheBridgeGeometryHelper()
    {
        _=TestAppContext.EnsureInitialized();
        using var receipt=new Receipt { AnchorBounds=new Rect(600,700,120,40) }; receipt.OnOpened(EventArgs.Empty);
        var bounds=new Rect(560,430,240,250);
        for(var i=0;i<100;i++) PopupPlacementFeedback.Report(receipt,bounds);
        var before=GC.GetAllocatedBytesForCurrentThread(); var start=Stopwatch.GetTimestamp();
        for(var i=0;i<100_000;i++) PopupPlacementFeedback.Report(receipt,bounds);
        var elapsed=Stopwatch.GetElapsedTime(start); var bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Console.WriteLine($"100000 native placement receipts: {elapsed.TotalMilliseconds:F3}ms, allocation={bytes} bytes; geometry only, no native paint.");
        Assert.IsLessThan(100d,elapsed.TotalMilliseconds); Assert.AreEqual(0L,bytes);
    }
}
