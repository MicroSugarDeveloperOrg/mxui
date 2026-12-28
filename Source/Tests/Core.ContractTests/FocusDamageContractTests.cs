using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class FocusDamageContractTests
{
    private sealed class CustomIndicator : DrawingCheckIndicator { }
    [TestMethod]
    public void IndicatorBoundsFollowLayoutAndPreserveUnknownDerivedPainters()
    {
        using var indicator = new DrawingCheckIndicator { ClipToBounds = false };
        indicator.Arrange(new Rect(10, 20, 16, 16));
        Assert.AreEqual(new Rect(0, 0, 16, 16), indicator.LocalInkBounds);
        indicator.Arrange(new Rect(10, 20, 24, 18));
        Assert.AreEqual(new Rect(0, 0, 24, 18), indicator.LocalInkBounds);
        using var custom = new CustomIndicator { ClipToBounds = false };
        custom.Arrange(new Rect(0, 0, 16, 16));
        Assert.IsNull(custom.LocalInkBounds);
        custom.LocalInkBounds = new Rect(-4, -4, 24, 24);
        Assert.AreEqual(new Rect(-4, -4, 24, 24), custom.LocalInkBounds);
    }
    [TestMethod]
    public void UnclippedGridHasBoundedOwnInkWithoutTrimmingChildOverflow()
    {
        using var scene = new DrawingScene(null);
        using var grid = new DrawingGrid { ClipToBounds = false };
        using var halo = new DrawingPanel { ClipToBounds = false, LocalInkBounds = new Rect(-8, -8, 116, 56) };
        scene.Children.Add(grid); grid.Children.Add(halo);
        scene.Arrange(new Rect(0, 0, 400, 300)); grid.Arrange(new Rect(30, 40, 100, 40));
        halo.Arrange(new Rect(0, 0, 100, 40));
        Assert.AreEqual(new Rect(0, 0, 100, 40), grid.LocalInkBounds);
        var tracker = new DrawingDamageTracker(); tracker.Capture(scene, tracker.Version); tracker.Record(scene, grid);
        Assert.AreEqual(new Rect(22, 32, 116, 56), tracker.Pending, "Known layout ink must include overflowing child decoration.");
        halo.LocalInkBounds = null; tracker.Capture(scene, tracker.Version); tracker.Record(scene, grid);
        Assert.IsNull(tracker.Pending, "A third-party unbounded child must retain full-paint fallback.");
        grid.LocalInkBounds = new Rect(-12, -10, 124, 60);
        Assert.AreEqual(new Rect(-12, -10, 124, 60), grid.LocalInkBounds, "Explicit application ink declarations still win.");
    }

    private sealed class StatePanel : DrawingPanel
    {
        public int OwnInvalidations;
        public DrawingButton? Watched;
        public override void InvalidateVisual() { OwnInvalidations++; base.InvalidateVisual(); }
        protected override IEnumerable<string> GetStyleStates()
        { foreach(var state in base.GetStyleStates()) yield return state; if(Watched?.IsFocused==true) yield return "child-active"; }
    }
    [TestMethod]
    public void CommonAncestorsKeepDamageButRefreshThirdPartyStateAndDescendantSelectors()
    {
        using var scene=new DrawingScene(null); using var parent=new StatePanel(); using var a=new DrawingButton();using var b=new DrawingButton();using var observer=new DrawingRectangle();
        scene.Children.Add(parent);parent.Children.Add(a);parent.Children.Add(b);parent.Children.Add(observer);parent.Watched=b;
        using var styles=new DrawingStyleSheet(new[]{new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingRectangle>().DescendantOf(DrawingStyleSelector.ForState("child-active")),new[]{new DrawingStyleSetter(DrawingShape.FillProperty,Brushes.Blue)})}).AttachScope(parent);
        scene.Arrange(new(0,0,600,400));parent.Arrange(new(0,0,600,400));a.Arrange(new(10,10,60,30));b.Arrange(new(90,10,60,30));observer.Arrange(new(200,20,40,40));
        scene.OnGotFocus(EventArgs.Empty);Assert.IsTrue(a.IsFocused);parent.OwnInvalidations=0;
        b.Focus();Assert.IsTrue(b.IsFocused);Assert.IsTrue(DrawingFocus.IsFocusWithin(parent));
        Assert.AreEqual(0,parent.OwnInvalidations,"An unchanged focus-within ancestor must not invalidate its entire subtree.");
        Assert.AreSame(Brushes.Blue,observer.Fill,"Third-party state dependencies still refresh across elements.");
        a.Focus();Assert.IsNull(observer.Fill);Assert.AreEqual(0,parent.OwnInvalidations);
    }
    [TestMethod]
    public void ReentrantFocusWinnerAndFinalBranchStatesArePreserved()
    {
        using var scene=new DrawingScene(null);using var parent=new DrawingPanel();using var left=new DrawingPanel();using var right=new DrawingPanel();using var a=new DrawingButton();using var b=new DrawingButton();using var c=new DrawingButton();
        scene.Children.Add(parent);parent.Children.Add(left);parent.Children.Add(right);left.Children.Add(a);left.Children.Add(b);right.Children.Add(c);
        scene.OnGotFocus(EventArgs.Empty);Assert.IsTrue(a.IsFocused);
        a.LostFocus+=(_,_)=>c.Focus();b.Focus();
        Assert.AreSame(c,scene.FocusedElement);Assert.IsTrue(c.IsFocused);Assert.IsFalse(a.IsFocused);Assert.IsFalse(b.IsFocused);
        Assert.IsFalse(DrawingFocus.IsFocusWithin(left));Assert.IsTrue(DrawingFocus.IsFocusWithin(right));
    }
    private sealed class CustomButton : DrawingButton { }
    [TestMethod]
    public void LayoutInkDeclarationIsExactTypeAndDoesNotClipTemplateOverflow()
    {
        using var scene=new DrawingScene(null);using var button=new DrawingButton {ClipToBounds=false};scene.Children.Add(button);
        scene.Arrange(new(0,0,400,200));button.Arrange(new(20,30,100,40));
        using var halo=new DrawingPanel {ClipToBounds=false,LocalInkBounds=new Rect(-8,-8,116,56)};button.Children.Add(halo);halo.Arrange(new(0,0,100,40));
        Assert.AreEqual(new Rect(0,0,100,40),button.LocalInkBounds);
        var tracker=new DrawingDamageTracker();tracker.Capture(scene,tracker.Version);tracker.Record(scene,button);
        Assert.AreEqual(new Rect(12,22,116,56),tracker.Pending,"Owner bounds do not trim child halos.");
        halo.LocalInkBounds=null;tracker.Capture(scene,tracker.Version);tracker.Record(scene,button);
        Assert.IsNull(tracker.Pending,"A third-party unbounded template still requires conservative full repaint.");
        halo.LocalInkBounds=new(-8,-8,116,56);
        button.Arrange(new(20,30,150,40));Assert.AreEqual(new Rect(0,0,150,40),button.LocalInkBounds);
        button.LocalInkBounds=new(-20,-10,200,60);Assert.AreEqual(new Rect(-20,-10,200,60),button.LocalInkBounds);
        scene.Children.Remove(button);using var custom=new CustomButton {ClipToBounds=false};scene.Children.Add(custom);custom.Arrange(new(10,10,100,40));
        Assert.IsNull(custom.LocalInkBounds,"Unknown derived painters must not inherit an unsafe bounds declaration.");tracker.Capture(scene,tracker.Version);tracker.Record(scene,custom);Assert.IsNull(tracker.Pending);
        custom.LocalInkBounds=new(-10,-10,120,60);tracker.Capture(scene,tracker.Version);tracker.Record(scene,custom);Assert.IsNotNull(tracker.Pending);
    }
}
