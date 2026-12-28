using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CssContextMotionContractTests
{
    private IMxuiApplication? _previous;
    [TestInitialize] public void Isolate() { _previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _previous!;
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null) { FontSize = 10 };
        internal readonly DrawingBorder Target = new() { Theme = null, FontSize = 20, Width = 100, Height = 40 };
        internal Fixture() { Scene.Children.Add(Target); Scene.OnLoaded(); Layout(); }
        internal void Layout(double containingWidth = 400) { Target.Measure(containingWidth, 200); Target.Arrange(new(0, 0, containingWidth, 200)); }
        internal void Advance(double milliseconds) => Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(milliseconds));
        internal IDisposable Attach(string css) => DrawingCssMotionContractTests.Compile(css).Attach(Target);
        public void Dispose() => Scene.Dispose();
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RetireRelativePage(DrawingScene scene)
    {
        var page = new DrawingBorder { Theme = null, FontSize = 20, Width = 100, Height = 40 };
        page.Styles.Add(DrawingCssMotionContractTests.Compile("""
            @keyframes travel { to { transform:translateX(calc(100% + 1rem)); } }
            DrawingBorder { transform:translateX(1em); box-shadow:0 1rem 1em blue;
                animation:travel 1s linear infinite both; }
            """));
        scene.Content = page; page.Measure(400, 200); page.Arrange(new(0, 0, 400, 200));
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(65, page.RenderTransform.OffsetX, 1e-7);
        var weak = new WeakReference(page); scene.Content = new DrawingPanel(); return weak;
    }
    [TestMethod]
    public void RelativeFontObserversAndInfinitePlaybackRetireWithNormalContentReplacement()
    {
        using var scene = new DrawingScene(null) { FontSize = 10 }; scene.OnLoaded();
        var weak = RetireRelativePage(scene);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive, "Root font observers and frame subscriptions must not retain a replaced page.");
        scene.FontSize = 30; scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500));
        GC.KeepAlive(scene);
    }
    [TestMethod]
    public void TransformDeclarationsResolveCalcPercentEmRemAndWithdrawLocalOverrides()
    {
        using var f = new Fixture();
        var styles = f.Attach("DrawingBorder { transform: translate(calc(50% + 1em), calc(25% - 1rem)) rotate(360deg); }");
        Assert.AreEqual(70d, f.Target.RenderTransform.OffsetX, 1e-8); Assert.AreEqual(0d, f.Target.RenderTransform.OffsetY, 1e-8);
        f.Target.Width = 200; f.Layout(); Assert.AreEqual(120d, f.Target.RenderTransform.OffsetX, 1e-8);
        f.Target.FontSize = 30; f.Scene.FontSize = 15;
        Assert.AreEqual(130d, f.Target.RenderTransform.OffsetX, 1e-8); Assert.AreEqual(-5d, f.Target.RenderTransform.OffsetY, 1e-8);
        f.Target.RenderTransform = DrawingTransform.Translation(7, 9); f.Target.FontSize = 40;
        Assert.AreEqual(7d, f.Target.RenderTransform.OffsetX);
        f.Target.ClearValue(DrawingElement.RenderTransformProperty); Assert.AreEqual(140d, f.Target.RenderTransform.OffsetX, 1e-8);
        styles.Dispose(); Assert.AreEqual(DrawingTransform.Identity, f.Target.RenderTransform);
    }
    [TestMethod]
    public void RelativeMultiShadowsKeepInsetCurrentColorAndLocalPriority()
    {
        using var f = new Fixture(); f.Target.Foreground = Brushes.Red;
        var styles = f.Attach("DrawingBorder { box-shadow: calc(1em + 2px) .5rem 1em -.25em currentColor, inset 0 0 .2em blue; }");
        Assert.AreEqual(2, f.Target.BoxShadow.Count); Assert.IsNull(f.Target.BoxShadow[0].Color);
        Assert.AreEqual(22d, f.Target.BoxShadow[0].OffsetX); Assert.AreEqual(5d, f.Target.BoxShadow[0].OffsetY);
        Assert.AreEqual(20d, f.Target.BoxShadow[0].BlurRadius); Assert.AreEqual(-5d, f.Target.BoxShadow[0].SpreadRadius);
        Assert.IsTrue(f.Target.BoxShadow[1].IsInset); Assert.AreEqual(4d, f.Target.BoxShadow[1].BlurRadius);
        f.Target.FontSize = 30; f.Scene.FontSize = 20;
        Assert.AreEqual(32d, f.Target.BoxShadow[0].OffsetX); Assert.AreEqual(10d, f.Target.BoxShadow[0].OffsetY);
        var local = new DrawingBoxShadowCollection(new DrawingBoxShadow(1, 2, 3, 4, Colors.Green)); f.Target.BoxShadow = local;
        f.Target.FontSize = 40; Assert.AreSame(local, f.Target.BoxShadow);
        f.Target.ClearValue(DrawingBorder.BoxShadowProperty); Assert.AreEqual(42d, f.Target.BoxShadow[0].OffsetX);
        styles.Dispose(); Assert.AreEqual(0, f.Target.BoxShadow.Count);
    }
    [TestMethod]
    public void ContextualDeclarationsKeepSpecificitySourceOrderAndReversibleContributions()
    {
        using var f = new Fixture();
        using var baseline = f.Attach("DrawingBorder { transform: translateX(2em); box-shadow: 1em 0 blue; }");
        using var specific = f.Attach("DrawingBorder.emphasized { transform: translateX(3rem); box-shadow: 4rem 0 red; }");
        var later = f.Attach("DrawingBorder { transform: translateX(9em); box-shadow: 9em 0 green; }");
        Assert.AreEqual(180d, f.Target.RenderTransform.OffsetX);
        f.Target.StyleClasses.Add("emphasized");
        Assert.AreEqual(30d, f.Target.RenderTransform.OffsetX); Assert.AreEqual(40d, f.Target.BoxShadow[0].OffsetX);
        f.Scene.FontSize = 15;
        Assert.AreEqual(45d, f.Target.RenderTransform.OffsetX); Assert.AreEqual(60d, f.Target.BoxShadow[0].OffsetX);
        f.Target.StyleClasses.Remove("emphasized"); Assert.AreEqual(180d, f.Target.RenderTransform.OffsetX);
        later.Dispose(); Assert.AreEqual(40d, f.Target.RenderTransform.OffsetX); Assert.AreEqual(20d, f.Target.BoxShadow[0].OffsetX);
    }
    [TestMethod]
    public void ContextualTransformKeyframesKeepWindingPhaseAndForwardFillAcrossContextChanges()
    {
        using var f = new Fixture();
        using var styles = f.Attach("""
            @keyframes travel { from { transform: translateX(0px) rotate(0deg); }
                to { transform: translateX(calc(100% + 2em + 1rem)) rotate(720deg); } }
            DrawingBorder { animation: travel 1s linear forwards; }
            DrawingBorder.paused { animation-play-state: paused; }
            """);
        f.Advance(250); Assert.AreEqual(37.5d, f.Target.RenderTransform.OffsetX, 1e-7); Assert.AreEqual(-1d, f.Target.RenderTransform.M11, 1e-7);
        f.Target.Width = 200; f.Layout(); Assert.AreEqual(62.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.FontSize = 30; Assert.AreEqual(67.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.StyleClasses.Add("paused"); f.Advance(400); Assert.AreEqual(67.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Scene.FontSize = 20; Assert.AreEqual(70d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.StyleClasses.Remove("paused"); f.Advance(750); Assert.AreEqual(280d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.Width = 100; f.Layout(); Assert.AreEqual(180d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.RenderTransform = DrawingTransform.Translation(9, 0); f.Scene.FontSize = 30; Assert.AreEqual(9d, f.Target.RenderTransform.OffsetX);
        f.Target.ClearValue(DrawingElement.RenderTransformProperty); Assert.AreEqual(190d, f.Target.RenderTransform.OffsetX, 1e-7);
    }
    [TestMethod]
    public void RelativeShadowKeyframesInterpolateResolvedLengthsAndPremultipliedColors()
    {
        using var f = new Fixture();
        var styles = f.Attach("""
            @keyframes shade { from { box-shadow: 0 0 0 red; } to { box-shadow: 2em 1rem 1em 0 blue; } }
            DrawingBorder { animation: shade 1s linear forwards; }
            """);
        f.Advance(500); var shadow = f.Target.BoxShadow.Single();
        Assert.AreEqual(20d, shadow.OffsetX); Assert.AreEqual(5d, shadow.OffsetY); Assert.AreEqual(10d, shadow.BlurRadius);
        Assert.AreEqual(Color.FromRgb(128, 0, 128), shadow.Color);
        f.Scene.FontSize = 20; Assert.AreEqual(10d, f.Target.BoxShadow[0].OffsetY);
        f.Target.FontSize = 30; Assert.AreEqual(30d, f.Target.BoxShadow[0].OffsetX);
        styles.Dispose(); Assert.AreEqual(0, f.Target.BoxShadow.Count);
        f.Scene.FontSize = 40; Assert.AreEqual(0, f.Target.BoxShadow.Count);
    }
    [TestMethod]
    public void RelativeBoxAndWidthKeyframesUseContainingConstraintsAndRespectPairedLocalValues()
    {
        using var f = new Fixture(); f.Target.ClearValue(DrawingElement.WidthProperty);
        using var styles = f.Attach("""
            @keyframes boxes { from { width: 100px; padding: 0%; border-radius: 0; }
                to { width: calc(50% + 2em); padding: calc(10% + 1em); border-radius: 25% / 50%; } }
            DrawingBorder { animation: boxes 1s linear forwards; }
            """);
        f.Advance(500); f.Layout();
        Assert.AreEqual(170d, f.Target.LayoutRect.Width, 1e-7); Assert.AreEqual(new Thickness(30), f.Target.Padding);
        Assert.AreEqual(21.25d, f.Target.CornerRadius.TopLeft, 1e-7); Assert.AreEqual(10d, f.Target.CornerRadius.TopLeftY, 1e-7);
        f.Layout(800); Assert.AreEqual(270d, f.Target.LayoutRect.Width, 1e-7); Assert.AreEqual(new Thickness(50), f.Target.Padding);
        var local = new DrawingLength(0, true, 33);
        f.Target.PaddingLength = new DrawingCssBoxLengths(local, local, local, local); f.Advance(100);
        Assert.AreEqual(new Thickness(33), f.Target.Padding);
        f.Target.ClearValue(DrawingElement.PaddingLengthProperty); f.Advance(0); Assert.AreEqual(new Thickness(60), f.Target.Padding);
    }
    [TestMethod]
    public void RelativeEndpointsSupportOrdinaryTransitionsAndGlobalMotionDisable()
    {
        using var f = new Fixture();
        using var styles = f.Attach("DrawingBorder { transform: translateX(0em); box-shadow: 0 0 0 red; transition: transform 1s linear, box-shadow 1s linear; } DrawingBorder.active { transform: translateX(4em); box-shadow: 2em 0 1em blue; }");
        f.Target.StyleClasses.Add("active"); f.Advance(500);
        Assert.AreEqual(40d, f.Target.RenderTransform.OffsetX, 1e-7); Assert.AreEqual(20d, f.Target.BoxShadow[0].OffsetX, 1e-7);
        f.Scene.AnimationsEnabled = false; Assert.AreEqual(80d, f.Target.RenderTransform.OffsetX, 1e-7); Assert.AreEqual(40d, f.Target.BoxShadow[0].OffsetX, 1e-7);
    }
    [TestMethod]
    public void RelativeTransitionsKeepTheirProgressWhenTheReferenceBoxOrFontsChange()
    {
        using var f = new Fixture();
        using var styles = f.Attach("DrawingBorder { transform: translateX(0em); box-shadow: 0 0 0 red; transition: transform 1s linear, box-shadow 1s linear; } DrawingBorder.active { transform: translateX(calc(100% + 2em + 1rem)); box-shadow: 2em 1rem 1em blue; }");
        f.Target.StyleClasses.Add("active"); f.Advance(250);
        Assert.AreEqual(37.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.Width = 200; f.Layout(); Assert.AreEqual(62.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Target.FontSize = 30; Assert.AreEqual(67.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Scene.FontSize = 20; Assert.AreEqual(70d, f.Target.RenderTransform.OffsetX, 1e-7);
        Assert.AreEqual(15d, f.Target.BoxShadow[0].OffsetX, 1e-7); Assert.AreEqual(5d, f.Target.BoxShadow[0].OffsetY, 1e-7);
        f.Advance(250); Assert.AreEqual(140d, f.Target.RenderTransform.OffsetX, 1e-7);
    }
    [TestMethod]
    public void PercentageWidthTransitionsRetainTheirExpressionAndPairedLocalPriority()
    {
        using var f = new Fixture(); f.Target.ClearValue(DrawingElement.WidthProperty);
        using var styles = f.Attach("DrawingBorder { width: 1em; transition: width 1s linear; } DrawingBorder.active { width: calc(50% + 2em); }");
        f.Advance(1000); f.Layout(); // Settle the live stylesheet's initial 0px -> 1em transition.
        f.Target.StyleClasses.Add("active"); f.Advance(500); f.Layout(); Assert.AreEqual(130d, f.Target.LayoutRect.Width, 1e-7);
        f.Layout(800); Assert.AreEqual(230d, f.Target.LayoutRect.Width, 1e-7);
        f.Target.WidthLength = new DrawingLength(0, true, 77); f.Layout(800); Assert.AreEqual(77d, f.Target.LayoutRect.Width, 1e-7);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void RelativeConsumersUseTheAnimatedFontFromTheSameFrame(bool keyframes)
    {
        using var f = new Fixture(); f.Target.ClearValue(DrawingElement.FontSizeProperty);
        using var styles = f.Attach(keyframes ? """
            @keyframes type { from { font-size: 1em; transform: translateX(0em); } to { font-size: 2em; transform: translateX(1em); } }
            DrawingBorder { animation: type 1s linear forwards; }
            """ : "DrawingBorder { font-size: 1em; transform: translateX(0em); transition: font-size 1s linear, transform 1s linear; } DrawingBorder.active { font-size: 2em; transform: translateX(1em); }");
        if (!keyframes) f.Target.StyleClasses.Add("active");
        f.Advance(500); Assert.AreEqual(15d, f.Target.FontSize, 1e-7); Assert.AreEqual(7.5d, f.Target.RenderTransform.OffsetX, 1e-7);
        f.Scene.FontSize = 20; Assert.AreEqual(30d, f.Target.FontSize, 1e-7); Assert.AreEqual(15d, f.Target.RenderTransform.OffsetX, 1e-7);
    }
    [TestMethod]
    public void PausedCurrentColorShadowKeyframesObserveForegroundChanges()
    {
        using var f = new Fixture(); f.Target.Foreground = Brushes.Red;
        using var styles = f.Attach("@keyframes color { from { box-shadow: 0 0 1em currentColor; } to { box-shadow: 2em 0 1em blue; } } DrawingBorder { animation: color 1s linear forwards; } DrawingBorder.paused { animation-play-state: paused; }");
        f.Advance(500); f.Target.StyleClasses.Add("paused"); f.Target.Foreground = Brushes.Lime;
        Assert.AreEqual(Color.FromRgb(0, 128, 128), f.Target.BoxShadow[0].Color);
    }
    [TestMethod]
    [DataRow("calc(1em - 25px)")]
    [DataRow("calc(-2px)")]
    public void ShadowCalculatedBlurClampsAtComputedValueTime(string blur)
    {
        using var f = new Fixture();
        using var styles = f.Attach("DrawingBorder { box-shadow: 0 0 " + blur + " blue; }");
        Assert.AreEqual(0d, f.Target.BoxShadow[0].BlurRadius);
        if (blur.Contains("em", StringComparison.Ordinal))
        { f.Target.FontSize = 30; Assert.AreEqual(5d, f.Target.BoxShadow[0].BlurRadius); }
    }
    [TestMethod]
    [DataRow("transform: translate(calc(1em + 2px), 50%)", "DrawingCssTransformFunction.Translate")]
    [DataRow("box-shadow: 1em 2rem calc(1em + 2px) blue", "DrawingCssShadowValue")]
    public void CompilerEmitsTypedCoefficients(string declaration, string expected)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { " + declaration + "; }", extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors); StringAssert.Contains(result.Generated, expected);
        Assert.IsFalse(result.Generated.Contains("Parse(", StringComparison.Ordinal));
    }
    [TestMethod]
    [DataRow("transform: translate(1em,,2px)")]
    [DataRow("transform: translate(calc(1em * 2em))")]
    [DataRow("transform: scale(0) translate(1em)")]
    [DataRow("box-shadow: 10% 0 2px black")]
    [DataRow("box-shadow: 1em 0 -2px black")]
    [DataRow("box-shadow: 1em 0 -1em black")]
    [DataRow("box-shadow: calc(1em / 0) 0 black")]
    public void InvalidContextualSyntaxIsRejectedDuringCompilation(string declaration)
    { Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { " + declaration + "; }", extension: ".mxcss").Code); }
}
