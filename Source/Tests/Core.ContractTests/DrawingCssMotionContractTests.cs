using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingCssMotionContractTests
{
    private const string Fade = "@keyframes fade { from { opacity: 0; } to { opacity: 1; } } ";
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new();
        internal readonly DrawingButton Target = new() { Theme = null };
        private readonly IDisposable _styles;
        internal Fixture(string css)
        {
            Scene.OnLoaded(); Scene.Children.Add(Target); _styles = Compile(css).Attach(Target);
        }
        internal void Advance(double ms) => Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(ms));
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); }
    }
    internal static DrawingStyleSheet Compile(string css)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile(css, extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(DrawingButton).Assembly.Location, typeof(BindableObject).Assembly.Location }).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CssMotion" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(result.Generated)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        // Reflection is confined to this generated-code test harness.
        return (DrawingStyleSheet)System.Reflection.Assembly.Load(bytes.ToArray()).GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
    }
    [TestMethod]
    public void NoneAndIndependentPlayStateCascadeWithoutRestart()
    {
        using var f = new Fixture(Fade + "DrawingButton { animation: fade 1s linear forwards; } DrawingButton.paused { animation-play-state: paused; } DrawingButton.stopped { opacity: .7; animation: none; }");
        f.Advance(500); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        f.Target.StyleClasses.Add("paused"); f.Advance(200); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        f.Target.StyleClasses.Remove("paused"); f.Advance(100); Assert.AreEqual(.6, f.Target.Opacity, 1e-8);
        f.Target.StyleClasses.Add("stopped"); Assert.AreEqual(.7, f.Target.Opacity, 1e-8);
        f.Advance(500); Assert.AreEqual(.7, f.Target.Opacity, 1e-8);
        Compile("DrawingButton { animation: none; }");
    }
    [TestMethod]
    public void ZeroFractionalNegativeDelayAndFillUseCssIterationRules()
    {
        using (var f = new Fixture(Fade + "DrawingButton { opacity:.8; animation: fade 1s linear 0 forwards; }")) {
            f.Advance(1250); Assert.AreEqual(0, f.Target.Opacity, 1e-8);
        }
        using (var f = new Fixture(Fade + "DrawingButton { animation: fade 1s linear -500ms 1.5 forwards; }")) {
            Assert.AreEqual(.5, f.Target.Opacity, 1e-8); f.Advance(1000); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        }
        using (var f = new Fixture(Fade + "DrawingButton { animation: fade 0s linear forwards; }")) Assert.AreEqual(1, f.Target.Opacity, 1e-8);
        using (var f = new Fixture(Fade + "DrawingButton { opacity:.8; animation-name: fade; }")) Assert.AreEqual(.8, f.Target.Opacity, 1e-8);
        Assert.IsTrue(new DrawingDoubleTimeline(0, 1, TimeSpan.FromSeconds(1), repeatCount: 0).IsInfinite, "Legacy C# zero still means forever.");
    }
    [TestMethod]
    public void EasingAppliesWithinEachSegmentAndStartingCueOwnsItsCurve()
    {
        using var f = new Fixture("@keyframes fade { from { opacity:0; animation-timing-function:linear; } 50% { opacity:1; } to { opacity:1; } } DrawingButton { animation:fade 1s ease-in forwards; }");
        f.Advance(250); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        f.Advance(250); Assert.AreEqual(1, f.Target.Opacity, 1e-8);
        using var ease = new Fixture(Fade + "DrawingButton { animation:fade 1s ease-in; }");
        ease.Advance(500); Assert.AreEqual(.31535679, ease.Target.Opacity, 1e-6);
    }
    [TestMethod]
    public void NamedEasingsWorkInCssTransitionsAndAnimations()
    {
        // Same easing names and formulas as XAML Easing (Animations.NamedEasing).
        using var transition = new Fixture("DrawingButton { opacity:1; transition:opacity 1s SineEaseOut; } DrawingButton.changed { opacity:0; }");
        transition.Target.StyleClasses.Add("changed"); transition.Advance(500);
        Assert.AreEqual(1 - Math.Sin(0.5 * Math.PI / 2), transition.Target.Opacity, 1e-6);
        using var animation = new Fixture(Fade + "DrawingButton { animation:fade 1s CubicEaseIn forwards; }");
        animation.Advance(500); Assert.AreEqual(.125, animation.Target.Opacity, 1e-6);
        using var segment = new Fixture("@keyframes fade { from { opacity:0; animation-timing-function:BounceEaseOut; } to { opacity:1; } } DrawingButton { animation:fade 1s linear forwards; }");
        segment.Advance(500); Assert.AreEqual(.71875, segment.Target.Opacity, 1e-6);
        using var longhand = new Fixture(Fade + "DrawingButton { animation-name:fade; animation-duration:1s; animation-timing-function:QuarticEaseOut; animation-fill-mode:forwards; }");
        longhand.Advance(500); Assert.AreEqual(.9375, longhand.Target.Opacity, 1e-6);
    }
    [TestMethod]
    public void KeyframeCascadeImplicitEndpointsAndAnimationListsRemainLive()
    {
        using var f = new Fixture("@keyframes a { to { opacity:.9; } } @keyframes a { 50% { opacity:.2; } 50% { opacity:.6; } } DrawingButton { opacity:.8; animation:missing 1s, a 1s linear forwards; }");
        f.Advance(500); Assert.AreEqual(.6, f.Target.Opacity, 1e-8);
        f.Advance(500); Assert.AreEqual(.8, f.Target.Opacity, 1e-8);
        using var list = new Fixture(Fade + "@keyframes b { to { opacity:.2; } } DrawingButton { animation:fade 1s linear forwards,b 2s linear; }");
        list.Advance(500); Assert.AreEqual(.425, list.Target.Opacity, 1e-8);
    }
    [TestMethod]
    public void FinishedForwardFillSurvivesUnrelatedBaseStyleChanges()
    {
        using var f = new Fixture("@keyframes a { from { opacity:1; } to { opacity:.2; } } DrawingButton { animation:a 100ms linear forwards; } DrawingButton.changed { opacity:.8; }");
        f.Advance(100); Assert.AreEqual(.2, f.Target.Opacity, 1e-8);
        f.Target.StyleClasses.Add("changed"); Assert.AreEqual(.2, f.Target.Opacity, 1e-8);
        f.Advance(100); Assert.AreEqual(.2, f.Target.Opacity, 1e-8);
    }
    [TestMethod]
    public void StandardTransitionsReverseWithShortenedDurationAndSupportNegativeDelay()
    {
        using var f = new Fixture("DrawingButton { opacity:1; transition:opacity 1s linear; } DrawingButton.changed { opacity:0; }");
        f.Target.StyleClasses.Add("changed"); f.Advance(500); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        f.Target.StyleClasses.Remove("changed"); f.Advance(500); Assert.AreEqual(1, f.Target.Opacity, 1e-8);
        using var negative = new Fixture("DrawingButton { opacity:1; transition-property:opacity; transition-duration:1s; transition-delay:-250ms; transition-timing-function:linear; } DrawingButton.changed { opacity:0; }");
        negative.Target.StyleClasses.Add("changed"); Assert.AreEqual(.75, negative.Target.Opacity, 1e-8);
        negative.Advance(750); Assert.AreEqual(0, negative.Target.Opacity, 1e-8);
        using var instant = new Fixture("DrawingButton { opacity:1; transition:opacity 0s 100ms; } DrawingButton.changed { opacity:0; }");
        instant.Target.StyleClasses.Add("changed"); instant.Advance(50); Assert.AreEqual(1, instant.Target.Opacity, 1e-8);
        instant.Advance(50); Assert.AreEqual(0, instant.Target.Opacity, 1e-8);
    }
    [TestMethod]
    public void CssTimingAllowsOvershootAndAllStepPositions()
    {
        using var f = new Fixture("@keyframes grow { from { width:10; } to { width:20; } } DrawingButton { animation:grow 1s cubic-bezier(.2,-.5,.8,1.5); }");
        f.Advance(100); Assert.IsTrue(f.Target.Width < 10);
        foreach (var step in new[] { "step-start", "step-end", "steps(4,jump-start)", "steps(4,jump-end)", "steps(4,jump-both)", "steps(4,jump-none)" })
            Compile(Fade + "DrawingButton { animation:fade 1s " + step + "; }");
        Assert.AreEqual(.25, new CssStepsEasing(4, CssStepPosition.JumpStart).Ease(0), 1e-8);
        Assert.AreEqual(1d / 5, new CssStepsEasing(4, CssStepPosition.JumpBoth).Ease(0), 1e-8);
    }
    [TestMethod]
    public void ColorIsPremultipliedAndTransformKeepsRotationWinding()
    {
        var color = DrawingCssInterpolation.Color(Color.FromArgb(0, 255, 0, 0), Color.FromArgb(255, 0, 0, 255), .5);
        Assert.AreEqual((byte)0, color.R); Assert.AreEqual((byte)255, color.B);
        using var f = new Fixture("@keyframes turn { from { transform:rotate(0deg); } to { transform:rotate(360deg); } } DrawingButton { animation:turn 1s linear forwards; }");
        f.Advance(250); Assert.AreEqual(1, f.Target.RenderTransform.M12, 1e-8); Assert.AreEqual(0, f.Target.RenderTransform.M11, 1e-8);
        f.Advance(250); Assert.AreEqual(-1, f.Target.RenderTransform.M11, 1e-8);
    }
    [TestMethod]
    public void GlobalMotionLocalValuesAndUnloadCleanUpProviders()
    {
        using var f = new Fixture(Fade + "DrawingButton { animation:fade 1s linear forwards; }");
        f.Advance(200); f.Target.Opacity = .7; f.Advance(200); Assert.AreEqual(.7, f.Target.Opacity, 1e-8);
        f.Target.ClearValue(DrawingElement.OpacityProperty); f.Advance(100); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        f.Scene.IsReducedMotionPreferred = true; Assert.AreEqual(1, f.Target.Opacity, 1e-8);
        f.Scene.Children.Remove(f.Target); Assert.AreEqual(1, f.Target.Opacity, 1e-8);
        Assert.AreNotEqual(ValueSource.Animation, f.Target.GetValueSource(DrawingElement.OpacityProperty));
    }
    [TestMethod]
    public void CssShorthandLonghandsAndShadowTransitionGenerateStaticTypedCode()
    {
        Compile(Fade + "DrawingButton { animation: fade 1s linear; animation-delay: -100ms; animation-duration: 2s; animation-play-state:paused; transition:all 200ms ease; }");
        Compile("DrawingBorder { transition:box-shadow 200ms ease; } DrawingBorder:pointerover { box-shadow:inset 0 2px 4px 2px #1677ff; }");
        foreach (var value in new[] { "fade -1s", "fade 1s -1", "fade 1s cubic-bezier(-.1,0,1,1)", "fade 1s steps(1,jump-none)" })
            Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile(Fade + "DrawingButton { animation:" + value + "; }", extension: ".mxcss").Code);
    }
    [TestMethod]
    public void DefaultTransitionAllAndExplicitListSlotsCascadeCorrectly()
    {
        using var f = new Fixture("DrawingButton { opacity:1; transition-duration:1s; transition-timing-function:linear; } DrawingButton.changed { opacity:0; }");
        f.Target.StyleClasses.Add("changed"); f.Advance(500); Assert.AreEqual(.5, f.Target.Opacity, 1e-8);
        using var slots = new Fixture("DrawingButton { opacity:1; transition:all 1s linear, opacity 200ms linear; } DrawingButton.changed { opacity:0; }");
        slots.Target.StyleClasses.Add("changed"); slots.Advance(100); Assert.AreEqual(.5, slots.Target.Opacity, 1e-8);
        slots.Advance(100); Assert.AreEqual(0, slots.Target.Opacity, 1e-8);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RetireCssPage(DrawingScene scene)
    {
        var page = new DrawingPanel();
        page.Styles.Add(Compile(Fade + "DrawingPanel { animation:fade 1s linear infinite both; }"));
        scene.Content = page; scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(.1, page.Opacity, 1e-8);
        var weak = new WeakReference(page); scene.Content = new DrawingPanel(); return weak;
    }
    [TestMethod]
    public void NormalPageReplacementCollectsInfiniteCssPlaybackWithoutAppDisposal()
    {
        using var scene = new DrawingScene(); scene.OnLoaded(); var weak = RetireCssPage(scene);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive, "Replacing normal content must retire the CSS frame subscription automatically.");
        GC.KeepAlive(scene);
    }
}
