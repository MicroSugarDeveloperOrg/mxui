using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass,DoNotParallelize]
public sealed class CssBackgroundListMotionTests
{
    private sealed class Fixture:IDisposable
    {
        internal readonly DrawingScene Scene=new(null){FontSize=10};
        internal readonly DrawingBorder Box=new(){Theme=null,Width=200,Height=100,FontSize=20};
        internal Fixture(){Scene.Content=Box;Scene.OnLoaded();Layout();}
        internal void Layout(){Box.Measure(600,400);Box.Arrange(new(0,0,600,400));}
        internal void Advance(double ms)=>Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(ms));
        internal IDisposable Attach(string css)=>DrawingCssMotionContractTests.Compile(css).Attach(Box);
        internal DrawingBrushList<DrawingBrushPosition> Positions=>Box.GetValue(DrawingCssBackground.PositionProperty);
        internal DrawingBrushList<DrawingBrushSize> Sizes=>Box.GetValue(DrawingCssBackground.SizeProperty);
        public void Dispose()=>Scene.Dispose();
    }
    [TestMethod]
    public void NativePaintListsRepeatToLcmAndPreserveRelativeCoefficients()
    {
        var a=new DrawingBrushList<DrawingBrushPosition>(new(new(10),new(0)),new(new(30),new(0)));
        var b=new DrawingBrushList<DrawingBrushPosition>(new(new(.2,true),new(10)),new(new(.4,true),new(20)),new(new(.6,true),new(30)));
        var mixed=DrawingBrushInterpolation.Positions(a,b,.5);
        Assert.AreEqual(6,mixed.Count);
        var expected=new[]{15d,35d,35d,25d,25d,45d};
        for(var i=0;i<6;i++)Assert.AreEqual(expected[i],mixed[i].X.Resolve(100),1e-8);
        Assert.AreEqual(25d,mixed[0].X.Resolve(200),1e-8,"Percent remains a coefficient, not a frozen pixel offset.");
        Assert.AreSame(a,DrawingBrushInterpolation.Positions(a,b,0));Assert.AreSame(b,DrawingBrushInterpolation.Positions(a,b,1));
    }
    [TestMethod]
    public void ComputedExpansionHasABoundedBudgetEvenAfterRepeatedInterruptions()
    {
        DrawingBrushList<DrawingBrushPosition> List(int count)=>new(Enumerable.Range(0,count).Select(i=>new DrawingBrushPosition(new(i,false,0,1,0),new(0))).ToArray());
        var full=DrawingBrushInterpolation.Positions(List(15),List(16),.5);Assert.AreEqual(240,full.Count);
        var next=List(13);Assert.IsFalse(DrawingBrushInterpolation.CanInterpolatePositions(full,next));
        Assert.AreSame(full,DrawingBrushInterpolation.Positions(full,next,.49));Assert.AreSame(next,DrawingBrushInterpolation.Positions(full,next,.5));
        Assert.ThrowsExactly<ArgumentException>(()=>List(17));
        using var f=new Fixture();f.Box.Background=new DrawingLayoutBrush(Brushes.Red,new DrawingBrushOptions(position:full));
        var drawing=new CssBackgroundBoxCompatibilityTests.Recording();f.Box.Draw(drawing);
        Assert.IsTrue(drawing.Fills.Count>0,"Expanded client paint lists must still resolve font units through the common Brush pipeline.");
    }
    [TestMethod]
    public void KeyframeListsKeepPhaseAcrossFontResizePauseFillAndWithdrawal()
    {
        using var f=new Fixture();var sheet=f.Attach("""
            @keyframes paint { from { background-position:0px 0px,20px 0px; background-size:20px 10px; }
              to { background-position:calc(50% + 1em) 1rem,calc(100% - 1rem) 0,1em 0; background-size:calc(50% + 1em) 2rem,60px 20px; } }
            DrawingBorder { background:linear-gradient(red,blue) no-repeat; animation:paint 1s linear forwards; }
            DrawingBorder.paused { animation-play-state:paused; }
            """);
        f.Advance(500);Assert.AreEqual(6,f.Positions.Count);Assert.AreEqual(2,f.Sizes.Count);
        Assert.AreEqual(60d,f.Positions[0].X.Resolve(200));Assert.AreEqual(5d,f.Positions[0].Y.Resolve(100));
        Assert.AreEqual(70d,f.Sizes[0].Width!.Value.Resolve(200));Assert.AreEqual(15d,f.Sizes[0].Height!.Value.Resolve(100));
        f.Box.StyleClasses.Add("paused");f.Advance(500);f.Box.FontSize=30;f.Scene.FontSize=20;
        Assert.AreEqual(65d,f.Positions[0].X.Resolve(200));Assert.AreEqual(10d,f.Positions[0].Y.Resolve(100));
        f.Box.Width=400;f.Layout();Assert.AreEqual(115d,f.Positions[0].X.Resolve(400));
        f.Box.StyleClasses.Remove("paused");f.Advance(500);Assert.AreEqual(3,f.Positions.Count);
        Assert.AreEqual(230d,f.Positions[0].X.Resolve(400));f.Box.FontSize=40;Assert.AreEqual(240d,f.Positions[0].X.Resolve(400));
        sheet.Dispose();Assert.AreEqual(1,f.Positions.Count);Assert.AreEqual(0d,f.Positions[0].X.Resolve(400));Assert.IsNull(f.Sizes[0].Width);
    }
    [TestMethod]
    [DataRow("auto 20px","40px 60px")]
    [DataRow("cover","contain")]
    [DataRow("20px 20px,auto 20px","40px 40px,40px 20px")]
    public void IncompatibleSizeKeyframesSwitchTheWholeListAtHalf(string from,string to)
    {
        using var f=new Fixture();using var sheet=f.Attach($"@keyframes paint {{ from {{ background-size:{from}; }} to {{ background-size:{to}; }} }} DrawingBorder {{ animation:paint 1s linear forwards; }}");
        var before=f.Sizes;f.Advance(499);Assert.AreEqual(before,f.Sizes);
        f.Advance(1);Assert.AreNotEqual(before,f.Sizes);
        if(from.Contains(','))Assert.AreEqual(40d,f.Sizes[0].Width!.Value.Resolve(100),"One incompatible pair makes the entire property discrete.");
    }
    [TestMethod]
    public void CompatibleAutoAxisAndUnchangedCoverAllowOtherValuesToInterpolate()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            @keyframes paint { from { background-size:auto 20px,cover; } to { background-size:auto 60px,cover; } }
            DrawingBorder { animation:paint 1s linear forwards; }
            """);
        f.Advance(500);Assert.IsNull(f.Sizes[0].Width);Assert.AreEqual(40d,f.Sizes[0].Height!.Value.Resolve(100));Assert.AreEqual(DrawingBrushSizeMode.Cover,f.Sizes[1].Mode);
    }
    [TestMethod]
    public void TransitionsRepeatListsRetargetFromCurrentPaintAndHonorPerPropertyTiming()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            DrawingBorder { background-position:0px 0px,20px 0px; background-size:20px 20px;
              transition:background-position 1s linear,background-size 2s linear; }
            DrawingBorder.moved { background-position:100px 0px,200px 0px,300px 0px; background-size:60px 60px,100px 100px; }
            DrawingBorder.retarget { background-position:200px 0px; }
            """);
        f.Advance(2000); // Finish the style-attachment change before testing the next transition.
        Assert.AreEqual(2,f.Positions.Count);
        f.Box.StyleClasses.Add("moved");
        Assert.AreEqual(0d,f.Positions[0].X.Resolve(100),$"Transition should start at old paint, count={f.Positions.Count}, source={f.Box.GetValueSource(DrawingCssBackground.PositionProperty)}");
        f.Advance(500);
        Assert.AreEqual(6,f.Positions.Count);Assert.AreEqual(50d,f.Positions[0].X.Resolve(100));Assert.AreEqual(30d,f.Sizes[0].Width!.Value.Resolve(100));
        f.Box.StyleClasses.Add("retarget");Assert.AreEqual(50d,f.Positions[0].X.Resolve(100));f.Advance(500);
        Assert.AreEqual(125d,f.Positions[0].X.Resolve(100));Assert.AreEqual(40d,f.Sizes[0].Width!.Value.Resolve(100));
        f.Scene.AnimationsEnabled=false;Assert.AreEqual(200d,f.Positions[0].X.Resolve(100));Assert.AreEqual(60d,f.Sizes[0].Width!.Value.Resolve(100));
    }
    [TestMethod]
    public void IncompatibleSizeTransitionAppliesImmediatelyDespiteItsDelay()
    {
        using var f=new Fixture();using var sheet=f.Attach("DrawingBorder {background-size:20px 20px;transition:background-size 1s linear 1s;} DrawingBorder.changed {background-size:cover;}");
        f.Box.StyleClasses.Add("changed");Assert.AreEqual(DrawingBrushSizeMode.Cover,f.Sizes[0].Mode);f.Advance(500);Assert.AreEqual(DrawingBrushSizeMode.Cover,f.Sizes[0].Mode);
    }
    [TestMethod]
    public void LocalBrushAndLocalProtocolValuesKeepTheirPriority()
    {
        using var f=new Fixture();var brush=new LinearGradientBrush(Colors.Green,Colors.Blue);f.Box.Background=brush;
        f.Box.SetValue(DrawingCssBackground.PositionProperty,new DrawingBrushList<DrawingBrushPosition>(new DrawingBrushPosition(new(7),new(9))));
        using var sheet=f.Attach("@keyframes paint {to{background-position:100px 100px;}} DrawingBorder {background:linear-gradient(red,blue);animation:paint 1s linear forwards;}");
        f.Advance(500);Assert.AreEqual(7d,f.Positions[0].X.Resolve(100));Assert.AreSame(brush,f.Box.Background);
        f.Box.ClearValue(DrawingCssBackground.PositionProperty);f.Advance(0);Assert.AreEqual(50d,f.Positions[0].X.Resolve(100));Assert.AreSame(brush,f.Box.Background);
    }
    [TestMethod,DataRow("all"),DataRow("background")]
    public void TransitionAllIncludesPaintListsAndRetainsRelativeEndpointsDuringFontChanges(string property)
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            DrawingBorder { background:linear-gradient(red,blue) no-repeat; background-position:0 0; background-size:20px 20px; transition:PROPERTY 1s linear; }
            DrawingBorder.changed { background-position:calc(100% + 1em) 1rem; background-size:4em 2rem; }
            """.Replace("PROPERTY",property));
        f.Advance(1000);f.Box.StyleClasses.Add("changed");f.Advance(250);
        Assert.AreEqual(30d,f.Positions[0].X.Resolve(100));Assert.AreEqual(35d,f.Sizes[0].Width!.Value.Resolve(100));
        var record=new CssBackgroundBoxCompatibilityTests.Recording();f.Box.Draw(record);
        Assert.AreEqual(new Rect(46.25,2.5,35,20),record.Fills.Single().Bounds,"The derived Background must not hide its animated CSS longhands.");
        f.Box.FontSize=40;f.Scene.FontSize=20;
        Assert.AreEqual(40d,f.Box.FontSize);
        Assert.AreEqual(35d,f.Positions[0].X.Resolve(100));Assert.AreEqual(55d,f.Sizes[0].Width!.Value.Resolve(100));
        Assert.AreEqual(5d,f.Positions[0].Y.Resolve(100));
        f.Box.Width=400;f.Layout();Assert.AreEqual(110d,f.Positions[0].X.Resolve(400));
    }
    [TestMethod]
    [DataRow("background-position:auto")]
    [DataRow("background-position:left right")]
    [DataRow("background-size:-2em 10px")]
    [DataRow("background-size:cover contain")]
    public void InvalidAnimatedListValuesFailDuringStaticCompilation(string value)
    {
        var result=BuiltInCompilerMetadataContractTests.Compile("@keyframes invalid {to{"+value+";}} DrawingBorder {animation:invalid 1s;}",extension:".mxcss");
        Assert.AreNotEqual(0,result.Code);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ReplaceMovingPage(DrawingScene scene)
    {
        var page=new DrawingBorder {Width=200,Height=100};
        page.Styles.Add(DrawingCssMotionContractTests.Compile("@keyframes paint {to{background-position:1em 1rem,100% 100%;background-size:4em 2rem;}} DrawingBorder {animation:paint 1s linear infinite;}"));
        scene.Content=page;scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(250));
        var weak=new WeakReference(page);scene.Content=new DrawingBorder();return weak;
    }
    [TestMethod]
    public void InfinitePaintMotionAndFontObserversRetireWithoutApplicationDisposal()
    {
        using var scene=new DrawingScene(null);scene.OnLoaded();var weak=ReplaceMovingPage(scene);
        for(var i=0;i<3&&weak.IsAlive;i++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
        Assert.IsFalse(weak.IsAlive);scene.FontSize=30;scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100));GC.KeepAlive(scene);
    }
}
