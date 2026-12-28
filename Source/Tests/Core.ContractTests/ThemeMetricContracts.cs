using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class ThemeMetricContracts
{
    [TestMethod]
    public void TypedMapperPreservesMetricsAndAcceptsThirdPartyKeys()
    {
        var inset = new ThemeTokenKey<Thickness>("studio.inset"); var motion = new ThemeTokenKey<TimeSpan>("studio.motion");
        var paint = new ThemeTokenKey<Color>("studio.paint");
        var snapshot = new ThemeTokenBuilder().Set(inset, new Thickness(4, 8)).Set(motion, TimeSpan.FromMilliseconds(220)).Set(paint, Colors.Blue).Build();
        var resources = new DrawingThemeTokenMapper().Map(snapshot, ThemeVariant.Dark);
        Assert.AreEqual(new Thickness(4, 8), resources[inset.Name]); Assert.AreEqual(TimeSpan.FromMilliseconds(220), resources[motion.Name]);
        Assert.AreEqual(Colors.Blue, ((SolidColorBrush)resources[paint.Name]!).Color);
        resources.SetToken(inset, new Thickness(12)); Assert.AreEqual(new Thickness(12), resources[inset.Name]);
        Assert.IsTrue(resources.RemoveToken(inset)); Assert.IsFalse(resources.ContainsKey(inset.Name));
    }
    [TestMethod]
    public void InvalidTypedOverridesFailBeforeChangingTheResource()
    {
        var resources = new DrawingResourceDictionary(); resources.SetToken(AntDesignTokens.FontSize, 14d);
        Assert.ThrowsExactly<ArgumentException>(() => resources.SetToken(AntDesignTokens.FontSize, -1d));
        Assert.AreEqual(14d, resources[AntDesignTokens.FontSize.Name]);
        Assert.ThrowsExactly<ArgumentException>(() => new ThemeTokenBuilder().Set(AntDesignTokens.ControlHeight, double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AntDesignMetrics(spacing: double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentException>(() => resources.SetToken(AntDesignTokens.CornerRadius, new CornerRadius(double.NaN)));
        Assert.ThrowsExactly<ArgumentException>(() => resources.SetToken(AntDesignTokens.ControlPadding, new Thickness(-1)));
        Assert.ThrowsExactly<ArgumentException>(() => resources.SetToken(AntDesignTokens.BoxShadow, null!));
    }
    [TestMethod]
    public void ThemeMetricChangesReachExistingTemplatesAndLocalOverridesWin()
    {
        var previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            var theme = new AntDesignTheme(); using var scene = new DrawingScene(); scene.Styles.Add(theme);
            var button = new DrawingButton { Content = "Preview" }; var scope = new DrawingStack { Children = { button } }; scene.Content = scope;
            scene.Measure(640, 480); scene.Arrange(new(0, 0, 640, 480));
            Assert.AreEqual(32d, button.MinHeight); Assert.AreEqual(14d, button.FontSize); var template = button.TemplateRoot;
            var metrics = new AntDesignMetrics(fontSize: 18, spacing: 12, radius: 10, controlHeight: 40, controlPadding: new Thickness(20, 2));
            theme.Seed = theme.Seed.WithMetrics(metrics);
            Assert.AreEqual(40d, button.MinHeight); Assert.AreEqual(18d, button.FontSize); Assert.AreEqual(new CornerRadius(10), button.CornerRadius);
            Assert.AreEqual(new Thickness(20, 2), button.Padding); Assert.AreSame(template, button.TemplateRoot);
            Assert.AreSame(metrics, theme.Seed.WithPrimary(Colors.Purple).Metrics);
            scope.Resources.SetToken(AntDesignTokens.ControlHeight, 48d); Assert.AreEqual(48d, button.MinHeight);
            scope.Resources.RemoveToken(AntDesignTokens.ControlHeight); Assert.AreEqual(40d, button.MinHeight);
            Assert.IsTrue(double.IsNaN(button.Height));
            button.Height = 91; theme.Seed = theme.Seed.WithMetrics(new(controlHeight: 44)); Assert.AreEqual(91d, button.Height);
            scene.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreEqual(91d, button.Height);
            scene.Styles.Clear(); scene.Styles.Add(theme); scene.UpdateLayout(); Assert.AreEqual(91d, button.Height);
        }
        finally { MxuiApplication.SharedApplication = previous; }
    }
    [TestMethod]
    public void MetricsArePublishedForEveryVariantIncludingShadowAndTiming()
    {
        var shadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 2, 6, color: Color.FromArgb(40, 0, 0, 0)));
        var metrics = new AntDesignMetrics(boxShadow: shadow, motionDuration: TimeSpan.FromMilliseconds(230));
        var algorithm = new AntDesignThemeAlgorithm();
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var snapshot = algorithm.Generate(AntDesignSeed.Default.WithMetrics(metrics), new(variant));
            Assert.AreEqual(14d, snapshot.Get(AntDesignTokens.FontSize)); Assert.AreSame(shadow, snapshot.Get(AntDesignTokens.BoxShadow));
            Assert.AreEqual(TimeSpan.FromMilliseconds(230), snapshot.Get(AntDesignTokens.MotionDuration));
        }
    }
    [TestMethod]
    public void ScopedDurationChangesApplyToNewInteractionsAndGlobalGateStillWins()
    {
        var previous = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!;
        try
        {
            using var scene = new DrawingScene(); scene.OnLoaded();
            var target = new DrawingBorder { Opacity = 1, Transitions = new() { new DoubleTransition
                { Property = DrawingElement.OpacityProperty, Duration = TimeSpan.FromMilliseconds(100), DurationResourceKey = "studio.motion" } } };
            scene.Content = target; scene.Resources["studio.motion"] = TimeSpan.FromMilliseconds(400);
            target.Opacity = 0; scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); Assert.AreEqual(.75, target.Opacity, 1e-8);
            scene.Animations.Tick(TimeSpan.FromMilliseconds(300)); Assert.AreEqual(0d, target.Opacity);
            target.Resources["studio.motion"] = TimeSpan.Zero; target.Opacity = 1; Assert.AreEqual(1d, target.Opacity);
            target.Resources.Remove("studio.motion"); scene.Resources["studio.motion"] = TimeSpan.MaxValue;
            target.Transitions![0].Delay = TimeSpan.FromMilliseconds(1); target.Opacity = 0;
            scene.Animations.Tick(TimeSpan.FromMilliseconds(101)); Assert.AreEqual(0d, target.Opacity, "Overflowing token timing falls back to the validated literal.");
            scene.AnimationsEnabled = false; target.Opacity = 1; Assert.AreEqual(1d, target.Opacity);
            var compiled = BuiltInCompilerMetadataContractTests.Compile("<DrawingBorder xmlns=\"urn:mxui:drawing\"><DrawingBorder.Transitions><Transitions><DoubleTransition Property=\"Opacity\" Duration=\"0:0:0.1\" DurationResourceKey=\"studio.motion\"/></Transitions></DrawingBorder.Transitions></DrawingBorder>");
            Assert.AreEqual(0, compiled.Code, compiled.Errors); StringAssert.Contains(compiled.Generated, "DurationResourceKey = \"studio.motion\"");
        }
        finally { MxuiApplication.SharedApplication = previous; }
    }
}
