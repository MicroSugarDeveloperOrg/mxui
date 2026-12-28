using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CssBackgroundBoxCompatibilityTests
{
    private IMxuiApplication? _previous;
    [TestInitialize] public void Isolate() { _previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _previous!;
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null) { FontSize = 10 };
        internal readonly DrawingBorder Target = new() { Theme = null, Width = 100, Height = 80, BorderThickness = 8, Padding = new(10,12,14,16), FontSize = 20 };
        internal Fixture() { Scene.Children.Add(Target); Scene.OnLoaded(); Layout(); }
        internal void Layout(double width = 400) { Target.Measure(width,200); Target.Arrange(new(0,0,width,200)); }
        internal IDisposable Attach(string css) => DrawingCssMotionContractTests.Compile(css).Attach(Target);
        internal Recording Paint() { var recording = new Recording(); Target.Draw(recording); return recording; }
        public void Dispose() => Scene.Dispose();
    }
    [TestMethod]
    public void TraditionalBackgroundKeepsItsValueAndBorderBoxUntilAreaOptionsAreRequested()
    {
        using var f = new Fixture(); f.Target.Background = Brushes.Red;
        Assert.AreSame(Brushes.Red, f.Target.Background); Assert.AreEqual(new Rect(0,0,100,80), f.Paint().Fills.Single().Bounds);
        var declared = new DrawingLayoutBrush(Brushes.Red,DrawingBrushBox.ContentBox); f.Target.Background = declared;
        var fill = f.Paint().Fills.Single(); Assert.AreEqual(new Rect(18,20,60,36), fill.Clip);
        Assert.AreSame(declared, f.Target.Background); Assert.AreEqual(ValueSource.Local, f.Target.GetValueSource(DrawingElement.BackgroundProperty));
        f.Target.Background = Brushes.Red;
        Assert.IsNull(f.Paint().Fills.Single().Clip);
    }
    [TestMethod]
    [DataRow("border-box",0,0,100,80)] [DataRow("padding-box",8,8,84,64)] [DataRow("content-box",18,20,60,36)]
    public void CssOriginsUseTheRequestedBoxWithoutConstrainingThePaintClip(string area, double x, double y, double width, double height)
    {
        using var f = new Fixture(); using var styles = f.Attach("DrawingBorder { background:linear-gradient(red,blue) no-repeat; background-origin:" + area + "; }");
        var fill = f.Paint().Fills.Single(); Assert.AreEqual(new Rect(x,y,width,height), fill.Bounds); Assert.AreEqual(new Rect(0,0,100,80), fill.Clip);
    }
    [TestMethod]
    public void RepeatingImagesCoverTheClipOutsideThePositioningBox()
    {
        using var f = new Fixture(); using var styles = f.Attach("DrawingBorder { background:linear-gradient(red,blue) padding-box border-box; background-size:20px 20px; }");
        var fills = f.Paint().Fills;
        Assert.IsTrue(fills.Any(fill => fill.Bounds.Left < 8 && fill.Bounds.Top < 8));
        Assert.IsTrue(fills.Any(fill => fill.Bounds.Right > 92 && fill.Bounds.Bottom > 72));
        Assert.IsTrue(fills.All(fill => fill.Clip == new Rect(0,0,100,80)));
    }
    [TestMethod]
    public void BottomLayerControlsTheColorClipIncludingAnEmptyImageSlot()
    {
        using var f = new Fixture(); using var styles = f.Attach("DrawingBorder { background:linear-gradient(red,red) padding-box content-box, none content-box padding-box blue; }");
        var fills = f.Paint().Fills;
        Assert.AreEqual(Colors.Blue, ((SolidColorBrush)fills[0].Brush).Color); Assert.AreEqual(new Rect(8,8,84,64), fills[0].Clip);
        Assert.AreEqual(new Rect(18,20,60,36), fills[^1].Clip);
    }
    [TestMethod]
    public void AreaListsCycleAndShorthandsResetBeforeLaterLonghands()
    {
        using var f = new Fixture(); using var styles = f.Attach("""
            DrawingBorder { background-clip:content-box; background-origin:content-box;
                background:linear-gradient(red,red),linear-gradient(blue,blue),linear-gradient(green,green);
                background-origin:border-box,content-box; background-clip:padding-box; background-repeat:no-repeat; }
            DrawingBorder.reset { background:white content-box; }
            """);
        var fills = f.Paint().Fills;
        Assert.AreEqual(new Rect(0,0,100,80), fills[0].Bounds);
        Assert.AreEqual(new Rect(18,20,60,36), fills[1].Bounds);
        Assert.AreEqual(new Rect(0,0,100,80), fills[2].Bounds);
        Assert.IsTrue(fills.All(fill => fill.Clip == new Rect(8,8,84,64)));
        f.Target.StyleClasses.Add("reset"); Assert.AreEqual(DrawingBrushBox.ContentBox, f.Target.BackgroundOrigin[0]);
        Assert.AreEqual(DrawingBrushBox.ContentBox, f.Target.BackgroundClip[0]); Assert.AreEqual(1, f.Target.BackgroundClip.Count);
        f.Target.StyleClasses.Remove("reset"); Assert.AreEqual(2, f.Target.BackgroundOrigin.Count);
    }
    [TestMethod]
    public void InnerEllipticalCornersSubtractEachPaddingSideAfterOuterNormalization()
    {
        var radius = DrawingBrushGeometry.InnerCorners(new(0,0,100,80), new(40,30,20,10,30,20,10,40), new(18,20,22,24));
        Assert.AreEqual(new CornerRadius(22,8,0,0,10,0,0,16), radius);
        var normalized = DrawingBrushGeometry.InnerCorners(new(0,0,100,80), new CornerRadius(100), new Thickness(8));
        Assert.AreEqual(new CornerRadius(32), normalized);
    }
    [TestMethod]
    public void DynamicPaddingAndLocalZeroUpdateContentGeometryAndWithdrawCorrectly()
    {
        using var f = new Fixture(); f.Target.ClearValue(DrawingContentPresenter.PaddingProperty);
        using var styles = f.Attach("DrawingBorder { padding:calc(5% + 1em); background:linear-gradient(red,blue) content-box no-repeat; }");
        f.Layout(); Assert.AreEqual(new Rect(48,48,4,0), DrawingBrushGeometry.Box(new(0,0,100,80), f.Target.BrushBoxInsets(DrawingBrushBox.ContentBox)));
        f.Target.Padding = Thickness.Zero;
        Assert.AreEqual(new Rect(8,8,84,64), f.Paint().Fills.Single().Bounds);
        f.Target.ClearValue(DrawingContentPresenter.PaddingProperty); f.Layout(200);
        Assert.AreEqual(new Rect(38,38,24,4), f.Paint().Fills.Single().Bounds);
    }
    [TestMethod]
    public void CSharpBackgroundBrushAndFontRelativeListsWorkWithoutAnyStyleSheet()
    {
        using var f = new Fixture();
        var declared = new DrawingLayoutBrush(new LinearGradientBrush(new(0,0),new(1,0),[new(0,Colors.Red),new(1,Colors.Blue)]),
            size: new(new DrawingBrushSize(new DrawingLength(0,true,0,1,1),new DrawingLength(10))),
            repeat: new(new DrawingBrushRepeat(DrawingBrushRepeatMode.NoRepeat,DrawingBrushRepeatMode.NoRepeat)),
            origin: new(DrawingBrushBox.ContentBox));
        f.Target.Background = declared;
        Assert.AreEqual(new Rect(18,20,30,10), f.Paint().Fills.Single().Bounds); Assert.AreSame(declared,f.Target.Background);
        f.Scene.FontSize = 20; Assert.AreEqual(new Rect(18,20,40,10), f.Paint().Fills.Single().Bounds);
        Assert.AreSame(declared,f.Target.Background); f.Target.Background = null; Assert.AreEqual(0,f.Paint().Fills.Count, "An explicit local null still suppresses the background.");
    }
    [TestMethod]
    public void TemplateOnlyClientControlsReceivePresentationWithoutLosingTheOwnerValue()
    {
        var declared = new DrawingLayoutBrush(Brushes.Red,DrawingBrushBox.ContentBox);
        using var owner = new DrawingButton { Theme = null, Width=100, Height=80, Background=declared, BorderThickness=8, Padding=new(10,12,14,16),
            Template = new DrawingControlTemplate(_ => new DrawingBorder(), context => {
                context.Bind((DrawingBorder)context.Root,DrawingElement.BackgroundProperty,DrawingElement.BackgroundProperty);
            }) };
        owner.Measure(400,200); owner.Arrange(new(0,0,100,80));
        var root = (DrawingBorder)owner.TemplateRoot!; var record = new Recording(); root.Draw(record);
        Assert.AreEqual(new Rect(18,20,60,36),record.Fills.Single().Clip); Assert.AreSame(declared,owner.Background);
        owner.Background = Brushes.Red; Assert.AreSame(Brushes.Red,root.Background);
    }
    [TestMethod]
    public void TraditionalStyleSheetsRemainUsableAndCssWithdrawalPreservesLocalBrushes()
    {
        using var f = new Fixture();
        using (new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>(),[
            new DrawingStyleSetter(DrawingElement.BackgroundProperty,new DrawingLayoutBrush(Brushes.Gold,DrawingBrushBox.ContentBox))])]).Attach(f.Target))
        { Assert.AreEqual(new Rect(18,20,60,36),f.Paint().Fills.Single().Clip); }
        f.Target.Background=Brushes.Gold;
        using (f.Attach("DrawingBorder { background:blue content-box; }")) { Assert.AreSame(Brushes.Gold,f.Target.Background); }
        Assert.AreSame(Brushes.Gold,f.Target.Background); Assert.IsNull(f.Paint().Fills.Single().Clip);
    }
    [TestMethod]
    public void MxamlAreaAndPositionDeclarationsWorkWithoutAStyleSheet()
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Width="100" Height="80" BorderThickness="8" Padding="10,12,14,16"
                ><DrawingBorder.Background><DrawingLayoutBrush Paint="#80ff0000" Clip="ContentBox" Origin="PaddingBox"
                Position="Right Bottom" Size="20 10" Repeat="NoRepeat"/></DrawingBorder.Background></DrawingBorder>
            """);
        using var border = (DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null,null)!;
        border.Measure(400,200); border.Arrange(new(0,0,400,200)); var record = new Recording(); border.Draw(record);
        var declared = (DrawingLayoutBrush)border.Background!;
        Assert.AreEqual(DrawingBrushBox.ContentBox,declared.Clip[0]); Assert.AreEqual(new Rect(18,20,60,36),record.Fills.Single().Clip);
        Assert.AreEqual(Color.FromArgb(128,255,0,0),((SolidColorBrush)declared.Paint).Color);
    }
    [TestMethod]
    public void MxamlRelativeTransformOriginAndShadowUseTheSameCoreWithoutCss()
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Width="100" Height="80" FontSize="20"
                RenderTransform="translateX(1em)" RenderTransformOrigin="calc(50% + 1em) 1rem"
                BoxShadow="0 1rem 1em blue"/>
            """);
        using var scene = new DrawingScene(null) { FontSize=10 };
        var border = (DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null,null)!; scene.Children.Add(border);
        border.Measure(400,200); border.Arrange(new(0,0,400,200));
        Assert.AreEqual(20d,border.RenderTransform.OffsetX); Assert.AreEqual(new Point(70,10),border.RenderTransformOrigin.ToPixels(new(100,80)));
        Assert.AreEqual(10d,border.BoxShadow[0].OffsetY); Assert.AreEqual(20d,border.BoxShadow[0].BlurRadius);
        border.FontSize=30; scene.FontSize=15;
        Assert.AreEqual(30d,border.RenderTransform.OffsetX); Assert.AreEqual(new Point(80,15),border.RenderTransformOrigin.ToPixels(new(100,80)));
        Assert.AreEqual(15d,border.BoxShadow[0].OffsetY);
    }
    [TestMethod]
    public void LegacyMxamlArgbAndRelativePointUnitsKeepTheirOriginalMeaning()
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Background="#80ff0000" RenderTransformOrigin="50%,50%" Padding="1,2,3,4"/>
            """);
        using var border = (DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null,null)!;
        Assert.AreEqual(Color.FromArgb(128,255,0,0),((SolidColorBrush)border.Background!).Color);
        Assert.AreEqual(RelativeUnit.Relative,border.RenderTransformOrigin.Unit); Assert.AreEqual(.5,border.RenderTransformOrigin.X);
        Assert.AreEqual(new Thickness(1,2,3,4),border.Padding);
    }
    [TestMethod]
    public void PublicClientSurfaceKeepsUnifiedPaintAndLayoutProperties()
    {
        var flags=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static;
        foreach(var name in new[] { "BackgroundImage","BackgroundColorBrush","BackgroundPosition","BackgroundSize","BackgroundRepeat","BackgroundOrigin","BackgroundClip",
            "WidthLength","HeightLength","MinWidthLength","MinHeightLength","MaxWidthLength","MaxHeightLength","MarginLength","PaddingLength" })
        {
            Assert.IsNull(typeof(DrawingElement).GetProperty(name,flags),name);
            Assert.IsNull(typeof(DrawingElement).GetField(name+"Property",flags),name+"Property");
        }
        Assert.IsNotNull(typeof(DrawingElement).GetProperty(nameof(DrawingElement.Background),flags));
    }
    [TestMethod]
    public void LocalUnifiedBackgroundCannotBeReconfiguredByLowerPriorityCssLonghands()
    {
        using var f=new Fixture(); f.Target.Background=Brushes.Gold;
        using var css=f.Attach("DrawingBorder { background:linear-gradient(red,blue) content-box; background-size:1px 1px; }");
        var fill=f.Paint().Fills.Single();
        Assert.AreEqual(new Rect(0,0,100,80),fill.Bounds); Assert.IsNull(fill.Clip); Assert.AreSame(Brushes.Gold,f.Target.Background);
        f.Target.Background=new DrawingLayoutBrush(Brushes.Red,DrawingBrushBox.PaddingBox);
        Assert.AreEqual(new Rect(8,8,84,64),f.Paint().Fills.Single().Clip);
        f.Target.ClearValue(DrawingElement.BackgroundProperty); Assert.AreEqual(new Rect(18,20,60,36),f.Paint().Fills.First().Clip);
    }
    [TestMethod]
    public void NativeMxamlBackgroundObjectCanContainAnOrdinaryGradient()
    {
        var assembly=CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Width="100" Height="80" BorderThickness="8" Padding="10">
              <DrawingBorder.Background><DrawingLayoutBrush Clip="ContentBox" Size="1em 1rem" Repeat="NoRepeat">
                <DrawingLayoutBrush.Paint><LinearGradientBrush>
                  <GradientStop Offset="0" Color="Red"/><GradientStop Offset="1" Color="Blue"/>
                </LinearGradientBrush></DrawingLayoutBrush.Paint>
              </DrawingLayoutBrush></DrawingBorder.Background>
            </DrawingBorder>
            """);
        using var border=(DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null,null)!;
        border.FontSize=20; border.Measure(400,200); border.Arrange(new(0,0,400,200));
        var declared=(DrawingLayoutBrush)border.Background!; Assert.IsInstanceOfType<LinearGradientBrush>(declared.Paint);
        var record=new Recording(); border.Draw(record); Assert.AreEqual(20d,record.Fills.Single().Bounds.Width);
        Assert.AreEqual(new Rect(18,18,64,44),record.Fills.Single().Clip);
    }
    [TestMethod]
    public void NativeMxamlRelativeLayoutUsesExistingPropertiesWithoutParallelLengthMembers()
    {
        var assembly=CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Width="calc(50% - 10px)" Height="calc(20px * 2)" Padding="calc(5% + 2px)" CornerRadius="25%"/>
            """);
        using var border=(DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null,null)!;
        border.Measure(400,200); border.Arrange(new(0,0,400,200));
        Assert.AreEqual(190d,border.LayoutRect.Width); Assert.AreEqual(40d,border.LayoutRect.Height);
        Assert.AreEqual(new Thickness(22),border.Padding); Assert.AreEqual(47.5,border.CornerRadius.TopLeft); Assert.AreEqual(10d,border.CornerRadius.TopLeftY);
        border.Width=80; border.Padding=new Thickness(3); border.Measure(400,200); border.Arrange(new(0,0,400,200));
        Assert.AreEqual(80d,border.LayoutRect.Width); Assert.AreEqual(new Thickness(3),border.Padding);
    }
    [TestMethod]
    public void DedicatedLayoutBrushPlacesAnyPaintWhileCssColorRetainsWebSemantics()
    {
        using var f=new Fixture();
        var options=new DrawingBrushOptions(position:new(new DrawingBrushPosition(new DrawingLength(.5,true),new DrawingLength(.5,true))),
            size:new(new DrawingBrushSize(new DrawingLength(20),new DrawingLength(20))),
            repeat:new(new DrawingBrushRepeat(DrawingBrushRepeatMode.NoRepeat,DrawingBrushRepeatMode.NoRepeat)));
        f.Target.Background=new DrawingLayoutBrush(Brushes.Red,options);
        Assert.AreEqual(new Rect(40,30,20,20),f.Paint().Fills.Single().Bounds);
        f.Target.ClearValue(DrawingElement.BackgroundProperty);
        using var css=f.Attach("DrawingBorder { background:red; background-size:20px 20px; background-position:center; background-repeat:no-repeat; }");
        Assert.AreEqual(new Rect(0,0,100,80),f.Paint().Fills.Single().Bounds,"CSS color remains a full background color, separate from image positioning.");
        Assert.AreSame(typeof(Brush).Assembly,typeof(SolidColorBrush).Assembly,"The general Core brush is reused.");
    }
    [TestMethod]
    public void MxamlDeclaresTheSameSharedBrushOptionsWithoutParallelControlProperties()
    {
        var assembly=CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" Width="100" Height="80">
              <DrawingBorder.Background><DrawingLayoutBrush Paint="Red">
                <DrawingLayoutBrush.Options><DrawingBrushOptions Position="Center" Size="20 10" Repeat="NoRepeat"/></DrawingLayoutBrush.Options>
              </DrawingLayoutBrush></DrawingBorder.Background>
            </DrawingBorder>
            """);
        using var border=(DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null,null)!;
        border.Measure(400,200);border.Arrange(new(0,0,400,200));var record=new Recording();border.Draw(record);
        Assert.AreEqual(new Rect(40,35,20,10),record.Fills.Single().Bounds);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ReplaceClientPage(DrawingScene scene)
    {
        var page = new DrawingBorder { Width=100, Height=80, Background=new DrawingLayoutBrush(Brushes.Red,
            clip:new(DrawingBrushBox.ContentBox), size:new(new DrawingBrushSize(new DrawingLength(0,true,0,1,1),new DrawingLength(10)))) };
        scene.Content=page; page.Measure(400,200); page.Arrange(new(0,0,400,200)); page.Draw(new Recording());
        var weak=new WeakReference(page); scene.Content=new DrawingPanel(); return weak;
    }
    [TestMethod]
    public void TraditionalClientPresentationAndFontObserversRetireWithoutExplicitPageDisposal()
    {
        using var scene=new DrawingScene(null); scene.OnLoaded(); var weak=ReplaceClientPage(scene);
        for(var i=0;i<3&&weak.IsAlive;i++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
        Assert.IsFalse(weak.IsAlive); scene.FontSize=30; GC.KeepAlive(scene);
    }
    [TestMethod]
    [DataRow("background-origin:text")]
    [DataRow("background-clip:content-box padding-box")]
    [DataRow("background:blue content-box border-box padding-box")]
    public void InvalidAreaGrammarFailsAtBuildTime(string declaration)
    { Assert.AreNotEqual(0,BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { "+declaration+"; }",extension:".mxcss").Code); }

    [TestMethod]
    public void BorderThicknessSupportsFourSidesAndRelativeCssUnits()
    {
        var fourSides = CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" BorderThickness="1,2,3,4"/>
            """);
        using var literal = (DrawingBorder)fourSides.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        Assert.AreEqual(new Thickness(1, 2, 3, 4), literal.BorderThickness);

        var relative = CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingBorder xmlns="urn:mxui:drawing" BorderThickness="0.5em 1rem 2px 1px"/>
            """);
        using var scene = new DrawingScene(null) { FontSize = 10 };
        var emBorder = (DrawingBorder)relative.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        emBorder.FontSize = 20;
        scene.Children.Add(emBorder);
        emBorder.Measure(100, 100);
        emBorder.Arrange(new Rect(0, 0, 100, 100));
        // XAML space-separated Thickness maps to Avalonia order (left, top, right, bottom).
        Assert.AreEqual(new Thickness(10, 10, 2, 1), emBorder.BorderThickness);

        using var f = new Fixture();
        f.Target.ClearValue(DrawingElement.BorderThicknessProperty);
        using var sheet = f.Attach("DrawingBorder { border-thickness: 1px 2px 3px 4px; }");
        // CSS clockwise 4-value shorthand maps (top, right, bottom, left) -> Thickness(left, top, right, bottom).
        Assert.AreEqual(new Thickness(4, 1, 2, 3), f.Target.BorderThickness);
    }
    internal sealed class Recording : IDrawingContext, IBrushDrawingContext, IPathClipDrawingContext
    {
        internal List<(Rect Bounds,Brush Brush,Rect? Clip)> Fills { get; } = new(); private Rect? _clip;
        public IDrawingState Save() => new State(this,_clip);
        public void ClipPath(DrawingPath path,DrawingFillRule fillRule=DrawingFillRule.NonZero) => _clip=path.Bounds;
        public void ClipRectangle(Rect rect) => _clip=rect;
        public void ConcatTransform(DrawingTransform transform) { }
        public void FillRectangle(Rect bounds,Brush brush) => Fills.Add((bounds,brush,_clip));
        public void FillPath(DrawingPath path,Rect bounds,Brush brush,DrawingFillRule fillRule=DrawingFillRule.NonZero) => Fills.Add((bounds,brush,_clip));
        public void FillRectangle(Rect bounds,Color color) => Fills.Add((bounds,new SolidColorBrush(color),_clip));
        public void FillPath(IDrawingPath path,Color color,DrawingFillRule fillRule=DrawingFillRule.NonZero) => Fills.Add((DrawingPath.FromPath(path).Bounds??default,new SolidColorBrush(color),_clip));
        public void StrokePath(IDrawingPath path,Color color,double width=1) { }
        public void FillEllipse(Rect bounds,Color color) { }
        public void DrawLine(Point start,Point end,Color color,double width=1) { }
        private sealed class State(Recording owner,Rect? clip) : IDrawingState { public void Dispose()=>owner._clip=clip; }
    }
}
