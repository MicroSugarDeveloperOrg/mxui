using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingVisualPolicyTests
{
    private sealed class PolicyReadProbe : DrawingBorder
    {
        internal int ParentReads;
        protected override BindableObject? GetInheritedParent() { ParentReads++; return base.GetInheritedParent(); }
    }

    [TestMethod]
    public void EmptyEffectsDoNotWalkThePolicyAncestryButConfiguredEffectsStayLive()
    {
        var app = new App(); using var scene = new DrawingScene(app);
        using var child = new PolicyReadProbe { Theme = null }; scene.Children.Add(child);
        child.ParentReads = 0;
        for (var read = 0; read < 1000; read++) Assert.AreEqual(0, child.Effects.Count);
        Assert.AreEqual(0, child.ParentReads, "An empty effect chain never needs inherited policy resolution.");
        child.Effects = new DrawingEffectChain(new DrawingBlurEffect(2));
        app.DrawingEffectsEnabled = false; Assert.AreEqual(0, child.Effects.Count);
        app.DrawingEffectsEnabled = true; Assert.AreEqual(1, child.Effects.Count);
    }

    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestMethod]
    public void DefaultPolicyEnablesEveryCapabilityAndConfiguredValuesSurviveToggling()
    {
        var app = new App();
        using var scene = new DrawingScene(app);
        using var border = new DrawingBorder { Theme = null, CornerRadius = new CornerRadius(12), ClipToBounds = true,
            Effects = new DrawingEffectChain(new DrawingBlurEffect(2)),
            BoxShadow = new(new DrawingBoxShadow(2, 3, 8, color: Colors.Black)) };
        scene.Children.Add(border);
        border.Arrange(new Rect(0, 0, 100, 60));
        Assert.IsTrue(app.DrawingAnimationsEnabled && app.DrawingRoundedCornersEnabled && app.DrawingEffectsEnabled);
        Assert.IsTrue(scene.AnimationsEnabled && scene.RoundedCornersEnabled && scene.EffectsEnabled);
        Assert.IsTrue(border.AreRoundedCornersEnabled && border.AreEffectsEnabled);
        Assert.IsFalse(border.ContainsClipPoint(new Point(0, 0)));
        var configuredEffects = border.GetValue(DrawingElement.EffectsProperty);
        var configuredShadows = border.GetValue(DrawingBorder.BoxShadowProperty);
        app.DrawingRoundedCornersEnabled = false;
        app.DrawingEffectsEnabled = false;
        Assert.AreEqual(CornerRadius.Zero, border.CornerRadius);
        Assert.AreEqual(0, border.Effects.Count); Assert.AreEqual(0, border.BoxShadow.Count);
        Assert.IsTrue(border.ContainsClipPoint(new Point(0, 0)));
        Assert.AreEqual(new CornerRadius(12), border.GetValue(DrawingElement.CornerRadiusProperty));
        Assert.AreSame(configuredEffects, border.GetValue(DrawingElement.EffectsProperty));
        Assert.AreSame(configuredShadows, border.GetValue(DrawingBorder.BoxShadowProperty));
        border.CornerRadius = new CornerRadius(20);
        app.DrawingRoundedCornersEnabled = true; app.DrawingEffectsEnabled = true;
        Assert.AreEqual(new CornerRadius(20), border.CornerRadius);
        Assert.AreSame(configuredEffects, border.Effects); Assert.AreSame(configuredShadows, border.BoxShadow);
        Assert.IsFalse(border.ContainsClipPoint(new Point(0, 0)));
    }

    [TestMethod]
    public void ScenesCanDisableCapabilitiesButCannotOverrideTheApplicationGate()
    {
        var app = new App();
        using var first = new DrawingScene(app) { RoundedCornersEnabled = false, EffectsEnabled = false };
        using var second = new DrawingScene(app);
        using var border = new DrawingBorder { Theme = null, CornerRadius = new CornerRadius(8), Effects = new DrawingEffectChain(new DrawingBlurEffect(1)) };
        first.Children.Add(border);
        Assert.IsFalse(border.AreRoundedCornersEnabled || border.AreEffectsEnabled);
        DrawingTree.MoveVisual(border, second.Children, 0);
        Assert.IsTrue(border.AreRoundedCornersEnabled && border.AreEffectsEnabled);
        app.DrawingRoundedCornersEnabled = false; app.DrawingEffectsEnabled = false;
        second.RoundedCornersEnabled = true; second.EffectsEnabled = true;
        Assert.IsFalse(border.AreRoundedCornersEnabled || border.AreEffectsEnabled);
        first.RoundedCornersEnabled = true; first.EffectsEnabled = true;
        app.DrawingRoundedCornersEnabled = true; app.DrawingEffectsEnabled = true;
        Assert.IsTrue(first.AreRoundedCornersEnabled && second.AreRoundedCornersEnabled);
        Assert.IsTrue(first.AreEffectsEnabled && second.AreEffectsEnabled);
    }

    [TestMethod]
    public void VisualConfigurationDefaultsEnabledAndFreezesItsCompiledValues()
    {
        var app = new App();
        var configuration = new DrawingVisualConfiguration();
        Assert.IsTrue(configuration.RoundedCornersEnabled && configuration.EffectsEnabled);
        configuration.EffectsEnabled = false;
        var apply = configuration.Compile(); configuration.EffectsEnabled = true;
        apply(new ApplicationExtensionContext(app, _ => { }, _ => { }));
        Assert.IsTrue(app.DrawingRoundedCornersEnabled); Assert.IsFalse(app.DrawingEffectsEnabled);
    }
}
