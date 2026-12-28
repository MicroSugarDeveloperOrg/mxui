using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass,DoNotParallelize]
public sealed class CssClosureContractTests
{
    private sealed class Fixture:IDisposable
    {
        internal readonly DrawingScene Scene=new(null){FontSize=10};
        internal readonly DrawingBorder Box=new(){Theme=null,FontSize=20};
        internal Fixture(){Scene.Children.Add(Box);Scene.OnLoaded();Viewport(800,600);}
        internal void Viewport(double width,double height){Scene.Measure(width,height);Scene.Arrange(new(0,0,width,height));Layout();}
        internal void Layout(){Box.Measure(600,400);Box.Arrange(new(0,0,600,400));}
        internal void Advance(double ms)=>Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(ms));
        internal IDisposable Attach(string css)=>DrawingCssMotionContractTests.Compile(css).Attach(Box);
        internal DrawingBrushList<DrawingBrushPosition> Positions=>Box.GetValue(DrawingCssBackground.PositionProperty);
        public void Dispose()=>Scene.Dispose();
    }
    [TestMethod]
    public void ComparisonMathVariablesAndScalarMultiplicationStayLiveAndReversible()
    {
        using var f=new Fixture();var sheet=f.Attach("""
            DrawingBorder { --gap:20px; --scale:2; width:clamp(100px,calc(50% - var(--gap)),400px);
                height:max(2rem,min(10em,100px)); padding:calc(var(--gap) * var(--scale)); corner-radius:clamp(2px,5%,30px); }
            DrawingBorder.changed { --gap:2em; }
            DrawingBorder.invalid { --gap:red; }
            """);
        f.Layout();Assert.AreEqual(280d,f.Box.LayoutRect.Width);Assert.AreEqual(100d,f.Box.LayoutRect.Height);Assert.AreEqual(new Thickness(40),f.Box.Padding);
        Assert.AreEqual(14d,f.Box.CornerRadius.TopLeft);Assert.AreEqual(5d,f.Box.CornerRadius.TopLeftY);
        f.Box.StyleClasses.Add("changed");f.Layout();Assert.AreEqual(260d,f.Box.LayoutRect.Width);Assert.AreEqual(new Thickness(80),f.Box.Padding);
        f.Box.FontSize=30;f.Layout();Assert.AreEqual(240d,f.Box.LayoutRect.Width);Assert.AreEqual(new Thickness(120),f.Box.Padding);
        f.Box.StyleClasses.Add("invalid");f.Layout();Assert.AreEqual(600d,f.Box.LayoutRect.Width);Assert.AreEqual(default(Thickness),f.Box.Padding);
        f.Box.StyleClasses.Remove("invalid");f.Layout();Assert.AreEqual(240d,f.Box.LayoutRect.Width);
        f.Box.Width=17;f.Layout();Assert.AreEqual(17d,f.Box.LayoutRect.Width);f.Box.ClearValue(DrawingElement.WidthProperty);
        sheet.Dispose();f.Layout();Assert.AreEqual(600d,f.Box.LayoutRect.Width);Assert.AreEqual(default(Thickness),f.Box.Padding);
    }
    [TestMethod]
    public void MissingVariableFallbackAndClampMinimumWins()
    {
        using var f=new Fixture();using var sheet=f.Attach("DrawingBorder {width:clamp(200px,var(--missing,100px),50px);height:calc(var(--missing,3) * 10px);}");
        f.Layout();Assert.AreEqual(200d,f.Box.LayoutRect.Width);Assert.AreEqual(30d,f.Box.LayoutRect.Height);
    }
    [TestMethod]
    public void CyclicMathVariablesUseFallbackAndRecoverWithoutRestartingMotion()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            @keyframes travel {to{transform:translateX(calc(var(--a,20px) + 20px));}}
            DrawingBorder {--a:calc(var(--b) + 1px);--b:calc(var(--a) + 1px);animation:travel 1s linear forwards;}
            DrawingBorder.recovered {--b:39px;}
            """);
        f.Advance(500);Assert.AreEqual(20d,f.Box.RenderTransform.OffsetX);
        f.Box.StyleClasses.Add("recovered");Assert.AreEqual(30d,f.Box.RenderTransform.OffsetX);
    }
    [TestMethod]
    public void AxisTransitionKeepsOtherAxisAndIndependentTiming()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            DrawingBorder {background-position:0 10px;transition:background-position-x 1s linear,background-position-y 2s linear;}
            DrawingBorder.changed {background-position:100px 110px;}
            """);
        f.Advance(2000);f.Box.StyleClasses.Add("changed");f.Advance(500);
        Assert.AreEqual(50d,f.Positions[0].X.Resolve(100));Assert.AreEqual(35d,f.Positions[0].Y.Resolve(100));
        f.Box.SetValue(DrawingCssBackground.PositionProperty,new DrawingBrushList<DrawingBrushPosition>(new DrawingBrushPosition(new(7),new(9))));
        f.Advance(200);Assert.AreEqual(7d,f.Positions[0].X.Resolve(100));
        f.Box.ClearValue(DrawingCssBackground.PositionProperty);Assert.AreEqual(70d,f.Positions[0].X.Resolve(100));
    }
    [TestMethod]
    public void ColorMixResourceEndpointsRefreshWhilePausedAndRespectLocalBrush()
    {
        using var f=new Fixture();f.Box.Resources["accent"]=Colors.Red;f.Box.Foreground=Brushes.Blue;
        var sheet=f.Attach("""
            @keyframes ink {from{border-color:color-mix(in srgb,currentColor 50%,white);}to{border-color:resource(accent);}}
            DrawingBorder {animation:ink 1s linear -500ms infinite paused;}
            """);
        Assert.AreEqual(Color.FromRgb(192,64,128),((SolidColorBrush)f.Box.BorderBrush!).Color);
        f.Box.BorderBrush=Brushes.Green;f.Box.Resources["accent"]=Colors.Lime;Assert.AreSame(Brushes.Green,f.Box.BorderBrush);
        f.Box.ClearValue(DrawingElement.BorderBrushProperty);Assert.AreEqual(Color.FromRgb(64,192,128),((SolidColorBrush)f.Box.BorderBrush!).Color);
        sheet.Dispose();Assert.IsNull(f.Box.BorderBrush);
    }
    [TestMethod]
    public void AnimatedForegroundUsesLiveInheritedCurrentColorWhilePaused()
    {
        using var scene=new DrawingScene(null);var box=new DrawingBorder{Theme=null};var parent=new DrawingBorder{Theme=null,Foreground=Brushes.Blue,Child=box};
        scene.Content=parent;scene.OnLoaded();
        using var sheet=DrawingCssMotionContractTests.Compile("@keyframes ink{from{color:currentColor;}to{color:red;}} DrawingBorder.sample{animation:ink 1s linear -500ms infinite paused;}").Attach(box);
        box.StyleClasses.Add("sample");Assert.AreEqual(Color.FromRgb(128,0,128),((SolidColorBrush)box.Foreground!).Color);
        parent.Foreground=Brushes.White;Assert.AreEqual(Color.FromRgb(255,128,128),((SolidColorBrush)box.Foreground!).Color);
    }
    [TestMethod]
    public void SceneViewportUnitsRefreshLayoutTransformShadowAndGradient()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            DrawingBorder {width:25vw;height:10vh; transform:translateX(min(10vw,100px));
                box-shadow:0 max(1px,1vh) 2px blue; background:linear-gradient(red min(1vw,20px),blue); }
            """);
        f.Layout();Assert.AreEqual(200d,f.Box.Width);Assert.AreEqual(60d,f.Box.Height);Assert.AreEqual(80d,f.Box.RenderTransform.OffsetX);Assert.AreEqual(6d,f.Box.BoxShadow[0].OffsetY);
        f.Viewport(1000,800);Assert.AreEqual(250d,f.Box.Width);Assert.AreEqual(80d,f.Box.Height);Assert.AreEqual(100d,f.Box.RenderTransform.OffsetX);Assert.AreEqual(8d,f.Box.BoxShadow[0].OffsetY);
        Assert.IsNotNull(f.Box.Background);
    }
    [TestMethod]
    public void AxesCascadeIndependentlyAndShorthandResetsBoth()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            DrawingBorder {background-position:10px 20px,30px 40px;background-position-x:right 5px;}
            DrawingBorder.changed {background-position-y:50%;}
            DrawingBorder.reset {background:red;}
            """);
        Assert.AreEqual(2,f.Positions.Count);Assert.AreEqual(95d,f.Positions[0].X.Resolve(100));Assert.AreEqual(40d,f.Positions[1].Y.Resolve(100));
        f.Box.StyleClasses.Add("changed");Assert.AreEqual(1,f.Positions.Count);Assert.AreEqual(50d,f.Positions[0].Y.Resolve(100));Assert.AreEqual(95d,f.Positions[0].X.Resolve(100));
        f.Box.StyleClasses.Add("reset");Assert.AreEqual(0d,f.Positions[0].X.Resolve(100));Assert.AreEqual(0d,f.Positions[0].Y.Resolve(100));
        f.Box.StyleClasses.Remove("reset");Assert.AreEqual(95d,f.Positions[0].X.Resolve(100));
    }
    [TestMethod]
    public void IndependentAxisTransitionAndMathKeyframesKeepPhaseOnVariableChanges()
    {
        using var f=new Fixture();using var sheet=f.Attach("""
            @keyframes travel {from{background-position-x:0px;}to{background-position-x:clamp(10px,calc(50% + var(--gap)),100px);}}
            DrawingBorder {--gap:20px;background-position-y:7px;animation:travel 1s linear forwards;}
            DrawingBorder.changed {--gap:40px;}
            """);
        f.Advance(500);Assert.AreEqual(35d,f.Positions[0].X.Resolve(100));Assert.AreEqual(7d,f.Positions[0].Y.Resolve(100));
        f.Box.StyleClasses.Add("changed");Assert.AreEqual(45d,f.Positions[0].X.Resolve(100));
        f.Advance(500);Assert.AreEqual(90d,f.Positions[0].X.Resolve(100));
    }
    [TestMethod]
    public void ColorReferencesRetainPhaseAcrossVariablesResourcesPauseAndFill()
    {
        using var f=new Fixture();f.Box.Foreground=Brushes.Blue;f.Box.Resources["accent"]=Colors.Red;
        using var sheet=f.Attach("""
            @keyframes ink {from{border-color:currentColor;}to{border-color:var(--tone);}}
            DrawingBorder {--tone:resource(accent);animation:ink 1s linear forwards;}
            DrawingBorder.paused {animation-play-state:paused;}
            DrawingBorder.changed {--tone:lime;}
            """);
        Color Ink()=>((SolidColorBrush)f.Box.BorderBrush!).Color;
        f.Advance(500);Assert.AreEqual(Color.FromRgb(128,0,128),Ink());
        f.Box.StyleClasses.Add("paused");f.Box.Resources["accent"]=Colors.Lime;Assert.AreEqual(Color.FromRgb(0,128,128),Ink());
        f.Box.Foreground=Brushes.White;Assert.AreEqual(Color.FromRgb(128,255,128),Ink());f.Advance(100);Assert.AreEqual(Color.FromRgb(128,255,128),Ink());
        f.Box.Resources.Remove("accent");Assert.IsNull(f.Box.BorderBrush);
        f.Box.StyleClasses.Add("changed");Assert.AreEqual(Color.FromRgb(128,255,128),Ink());
        f.Box.StyleClasses.Remove("paused");f.Advance(500);Assert.AreEqual(Colors.Lime,Ink());
        f.Box.StyleClasses.Remove("changed");f.Box.Resources["accent"]=Colors.Red;Assert.AreEqual(Colors.Red,Ink());
    }
    [TestMethod,DataRow(false),DataRow(true)]
    public void DiscreteTransitionsRequireOptInAndSwitchAtTheEasedMidpoint(bool allow)
    {
        using var f=new Fixture();using var sheet=f.Attach("DrawingBorder {background-size:20px 20px;transition:background-size 1s linear "+(allow?"allow-discrete":"normal")+";} DrawingBorder.changed{background-size:cover;}");
        f.Advance(1000);f.Box.StyleClasses.Add("changed");f.Advance(499);
        Assert.AreEqual(allow?DrawingBrushSizeMode.Explicit:DrawingBrushSizeMode.Cover,f.Box.GetValue(DrawingCssBackground.SizeProperty)[0].Mode);
        f.Advance(1);Assert.AreEqual(DrawingBrushSizeMode.Cover,f.Box.GetValue(DrawingCssBackground.SizeProperty)[0].Mode);
        f.Scene.AnimationsEnabled=false;Assert.AreEqual(DrawingBrushSizeMode.Cover,f.Box.GetValue(DrawingCssBackground.SizeProperty)[0].Mode);
    }
    [TestMethod]
    public void AllowDiscreteAllDoesNotAnimateTheDerivedBackgroundOverItsLonghands()
    {
        using var f=new Fixture();f.Box.Width=200;f.Box.Height=100;
        using var sheet=f.Attach("""
            DrawingBorder {background:linear-gradient(red,blue) 0 0 / 20px 20px no-repeat white;transition:all 1s linear allow-discrete;}
            DrawingBorder.changed {background-position-x:100px;background-color:blue;}
            """);
        f.Advance(1000);f.Box.StyleClasses.Add("changed");f.Advance(250);
        Assert.AreEqual(25d,f.Positions[0].X.Resolve(100));
        var recording=new CssBackgroundBoxCompatibilityTests.Recording();f.Box.Draw(recording);
        Assert.IsTrue(recording.Fills.Any(fill=>fill.Bounds==new Rect(25,0,20,20)));
    }
    [TestMethod]
    public void InvalidKeyframeTokensDoNotBypassStaticValueValidation()
        =>Assert.AreNotEqual(0,BuiltInCompilerMetadataContractTests.Compile("@keyframes bad{to{opacity:@arbitrary;}} DrawingBorder{animation:bad 1s;}",extension:".mxcss").Code);
    [TestMethod,DataRow("width:min(1px,1)"),DataRow("width:clamp(1px,2px)"),DataRow("width:calc(2px * 3px)"),DataRow("transition-behavior:unknown")]
    public void InvalidMathAndBehaviorFailAtBuildTime(string declaration)
        =>Assert.AreNotEqual(0,BuiltInCompilerMetadataContractTests.Compile("DrawingBorder{"+declaration+";}",extension:".mxcss").Code);
}
