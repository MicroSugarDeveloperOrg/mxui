namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class PopupLayoutBoundaryTests
{
    private sealed class LayoutProbe : Panel
    {
        public int Measures, Arranges;
        protected override Size MeasureOverride(Size available) { Measures++; return base.MeasureOverride(available); }
        protected override void ArrangeOverride(Size size) { Arranges++; base.ArrangeOverride(size); }
    }
    private static void CheckBoundary(Action<Popup,LayoutProbe> invalidate)
    {
        TestAppContext.EnsureInitialized();
        using var windowContent=new LayoutProbe { Width=1200,Height=800 };
        using var child=new LayoutProbe { Width=160,Height=80 };
        using var popup=new Popup { Parent=windowContent,PlacementTarget=windowContent,Width=380,Height=180,Child=child };
        windowContent.Measure(1200,800); windowContent.Arrange(new Rect(0,0,1200,800));
        popup.Measure(380,180); popup.Arrange(new Rect(0,0,380,180));
        var measured=windowContent.Measures; var arranged=windowContent.Arranges;
        var popupChildArranges=child.Arranges;
        invalidate(popup,child);
        Assert.AreEqual(measured,windowContent.Measures,"Popup ancestry provides ownership/context, not a parent layout slot.");
        Assert.AreEqual(arranged,windowContent.Arranges,"Native Popup geometry must not re-arrange the anchor's application window.");
        Assert.IsTrue(child.Arranges>popupChildArranges,"Popup content must still receive its own layout update.");
        Assert.AreSame(windowContent,popup.Parent,"Keep logical ancestry for resources and nested popup ownership.");
    }
    [TestMethod]
    public void PopupChildMeasurementDoesNotReenterItsAnchorWindow()
        => CheckBoundary((_,child)=>child.Width=200);
    [TestMethod]
    public void PopupChildArrangementDoesNotReenterItsAnchorWindow()
        => CheckBoundary((_,child)=>child.InvalidateArrange());
    [TestMethod]
    public void PopupInitializationSettlesOnlyItsOwnLayout()
        => CheckBoundary((popup,_)=>{popup.BeginInit();popup.Width=400;popup.Height=200;popup.EndInit();});
    [TestMethod]
    public void PopupDensityReplayStopsAtThePopupBoundary()
        => CheckBoundary((popup,_)=>popup.InvalidateLayoutForDensityChange());
}
