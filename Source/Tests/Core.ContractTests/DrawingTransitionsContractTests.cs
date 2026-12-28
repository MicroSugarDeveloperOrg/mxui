using System.Xml.Linq;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTransitionsContractTests
{
    private IMxuiApplication? _previousApplication;
    [TestInitialize]
    public void IsolateCoreAnimationContracts()
    {
        // Core binding updates are synchronous here; a dispatcher from another test's UI thread
        // is outside this fixture's scope and otherwise makes execution depend on test order.
        _previousApplication = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
    }
    [TestCleanup]
    public void RestoreApplication() => MxuiApplication.SharedApplication = _previousApplication!;
    private static Transitions Fade(int milliseconds = 100) => new()
    { new DoubleTransition { Property = DrawingElement.OpacityProperty, Duration = TimeSpan.FromMilliseconds(milliseconds) } };

    [TestMethod]
    public void LocalChangesRetargetFromPresentedValueAndCompletionReleasesAnimation()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel { Opacity = 1, Transitions = Fade() };
        scene.Children.Add(target);
        target.Opacity = 0.2;
        Assert.AreEqual(1d, target.Opacity);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6d, target.Opacity, 1e-12);
        target.Opacity = 1;
        Assert.AreEqual(0.6d, target.Opacity, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.8d, target.Opacity, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(1d, target.Opacity);
        Assert.AreEqual(ValueSource.Local, target.GetValueSource(DrawingElement.OpacityProperty));
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void SizeTransitionsInterpolateZeroButCommitAutomaticSizesImmediately()
    {
        using var scene = new DrawingScene();
        scene.OnLoaded();
        using var source = new DrawingPanel { Width = 0 };
        using var target = new DrawingBorder
        {
            Child = new DrawingBorder { Width = 40, Height = 30 },
            Transitions = new()
            {
                new DoubleTransition { Property = DrawingElement.WidthProperty, Duration = TimeSpan.FromMilliseconds(100) },
                new DoubleTransition { Property = DrawingElement.MaxHeightProperty, Duration = TimeSpan.FromMilliseconds(100) },
            }
        };
        Assert.IsTrue(double.IsNaN(target.Width));
        Assert.IsTrue(double.IsNaN(target.Height));
        target.Measure(200, 200);
        Assert.AreEqual(new Size(40, 30), target.DesiredSize);
        using var binding = new Binding(source, nameof(DrawingElement.Width), target, DrawingElement.WidthProperty, BindingMode.OneWay);
        scene.Children.Add(target);
        target.Measure(200, 200);
        target.Arrange(new Rect(0, 0, 200, 200));
        Assert.AreEqual(0d, target.DesiredSize.Width);
        Assert.AreEqual(0d, target.LayoutRect.Width);
        source.Width = 80;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(40d, target.Width);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        source.Width = 0;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(40d, target.Width);
        source.Width = double.NaN;
        Assert.IsTrue(double.IsNaN(target.Width));
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        Assert.AreEqual(ValueSource.Binding, target.GetValueSource(DrawingElement.WidthProperty));
        source.Width = 24;
        Assert.AreEqual(24d, target.Width);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        Assert.IsTrue(double.IsPositiveInfinity(target.MaxHeight));
        target.MaxHeight = 0;
        Assert.AreEqual(0d, target.MaxHeight);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        target.MaxHeight = 40;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(20d, target.MaxHeight);
        target.MaxHeight = double.PositiveInfinity;
        Assert.IsTrue(double.IsPositiveInfinity(target.MaxHeight));
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void BindingWritesAnimateWithoutReplacingTheExpression()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel { Width = 0.2, Transitions = Fade() };
        target.SetSourceBinding(DrawingElement.OpacityProperty, DrawingSourceReference.Self,
            static element => ((DrawingElement)element).Width, nameof(DrawingElement.Width));
        scene.Children.Add(target);
        target.Width = 0.8;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.5d, target.Opacity, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(ValueSource.Binding, target.GetValueSource(DrawingElement.OpacityProperty));
        target.Width = 0.4;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(0.4d, target.Opacity);
        Assert.AreEqual(ValueSource.Binding, target.GetValueSource(DrawingElement.OpacityProperty));
    }

    [TestMethod]
    public void TwoWayBindingNeverWritesIntermediatePixelsButPreservesMaskedTargetEdits()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel { Width = 0.2, Transitions = Fade() };
        target.SetSourceBinding(DrawingElement.OpacityProperty, DrawingSourceReference.Self,
            static element => ((DrawingElement)element).Width, nameof(DrawingElement.Width),
            new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.TwoWay),
            static (element, value) => ((DrawingElement)element).Width = (double)value!);
        scene.Children.Add(target);
        target.Width = 0.8;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.5d, target.Opacity, 1e-12);
        Assert.AreEqual(0.8d, target.Width);
        target.Opacity = 0.4;
        Assert.AreEqual(0.4d, target.Width);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(0.4d, target.Opacity);
        Assert.AreEqual(0.4d, target.Width);
    }

    [TestMethod]
    public void CoreBindableTargetBindingUsesBaseValueWhileAnimationIsPresent()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var source = new DrawingPanel { Width = 0.2 };
        using var target = new DrawingPanel { Transitions = Fade() };
        using var binding = new Binding(source, nameof(DrawingElement.Width), target, DrawingElement.OpacityProperty, BindingMode.TwoWay);
        scene.Children.Add(target);
        source.Width = 0.8;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.8d, source.Width);
        target.Opacity = 0.4;
        Assert.AreEqual(0.4d, source.Width);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(0.4d, target.Opacity);
    }

    [TestMethod]
    public void CollectionEditsPreserveUnchangedStatesAndLastDeclarationWins()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        var transitions = Fade();
        using var target = new DrawingPanel { Transitions = transitions };
        scene.Children.Add(target); target.Opacity = 0;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(25));
        transitions.Add(new CornerRadiusTransition { Property = DrawingElement.CornerRadiusProperty, Duration = TimeSpan.FromSeconds(1) });
        scene.Animations.Tick(TimeSpan.FromMilliseconds(25));
        Assert.AreEqual(0.5d, target.Opacity, 1e-12);
        transitions.Add(new DoubleTransition { Property = DrawingElement.OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) });
        Assert.AreEqual(0d, target.Opacity); // Replacing the winner cancels its previous contribution.
        target.Opacity = 1;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(0.5d, target.Opacity, 1e-12);
        transitions.Clear();
        Assert.AreEqual(1d, target.Opacity);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void SharedDeclarationsHavePerTargetStateAndDetachReattachDoesNotAnimateInitialization()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        var shared = Fade();
        using var first = new DrawingPanel { Transitions = shared };
        using var second = new DrawingPanel { Opacity = 0.5, Transitions = shared };
        scene.Children.Add(first); scene.Children.Add(second);
        first.Opacity = 0;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.5d, first.Opacity); Assert.AreEqual(0.5d, second.Opacity);
        scene.Children.Remove(first);
        Assert.AreEqual(0d, first.Opacity);
        first.Opacity = 0.9;
        scene.Children.Add(first);
        Assert.AreEqual(0.9d, first.Opacity); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        shared[0].Duration = TimeSpan.Zero;
        first.Opacity = 0.2;
        Assert.AreEqual(0.2d, first.Opacity);
    }

    [TestMethod]
    public void InheritedBaseChangesAreNotHiddenByAnActiveAnimation()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var parent = new DrawingPanel { FontSize = 12 };
        using var child = new DrawingPanel
        {
            Transitions = new Transitions { new DoubleTransition { Property = DrawingElement.FontSizeProperty, Duration = TimeSpan.FromMilliseconds(100) } }
        };
        parent.Children.Add(child); scene.Children.Add(parent);
        parent.FontSize = 24;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(18d, child.FontSize, 1e-12);
        parent.FontSize = 30;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(24d, child.FontSize, 1e-12);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(30d, child.FontSize);
        Assert.AreEqual(ValueSource.Inherited, child.GetValueSource(DrawingElement.FontSizeProperty));
    }

    [TestMethod]
    public void DelayAndUnsupportedBrushPairsRetainDestinationAndCancelOnDisable()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        var transition = new DoubleTransition { Property = DrawingElement.OpacityProperty,
            Duration = TimeSpan.FromMilliseconds(100), Delay = TimeSpan.FromMilliseconds(50) };
        using var target = new DrawingPanel { Transitions = new Transitions { transition } };
        scene.Children.Add(target); target.Opacity = 0;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50)); Assert.AreEqual(1d, target.Opacity);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50)); Assert.AreEqual(0.5d, target.Opacity);
        target.Transitions = null; Assert.AreEqual(0d, target.Opacity);
        target.Transitions = new Transitions { new BrushTransition { Property = DrawingElement.BackgroundProperty, Duration = TimeSpan.FromSeconds(1) } };
        var brush = new SolidColorBrush(Color.FromRgb(1, 2, 3));
        target.Background = brush; // Null-to-solid has no invented interpolation.
        Assert.AreSame(brush, target.Background); Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void RemovingTransitionsDuringAnimationNotificationDoesNotLeaveAProvider()
    {
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var target = new DrawingPanel { Transitions = Fade() };
        scene.Children.Add(target); target.Opacity = 0;
        target.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingElement.Opacity)) target.Transitions = null; };
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0d, target.Opacity);
        Assert.AreEqual(ValueSource.Local, target.GetValueSource(DrawingElement.OpacityProperty));
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    private static readonly Dictionary<string, DrawingCssPropertySymbol> Properties = new()
    {
        ["Transitions"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.TransitionsProperty", DrawingCssValueKind.Transitions, true),
        ["Opacity"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.OpacityProperty", DrawingCssValueKind.Opacity),
        ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush)
    };
    [TestMethod]
    public void PhysicalTransitionCompilesStaticParametersWithoutEasingOrReflection()
    {
        using var scope = DrawingXamlTransitionCompiler.Enter(Properties);
        var source = DrawingXamlTransitionCompiler.Compile(XElement.Parse("""
            <Transitions xmlns="urn:mxui:drawing"><SpringTransition Property="Opacity" Frequency="4" DampingRatio="0.8" /></Transitions>
            """), false);
        StringAssert.Contains(source, "SpringTransition");
        StringAssert.Contains(source, "TimeSpan.FromTicks(100000000L)");
        StringAssert.Contains(source, "Frequency = 4d");
        foreach (var invalid in new[] { "Frequency=\"0\"", "DampingRatio=\"NaN\"", "Easing=\"EaseOut\"" })
            Assert.ThrowsExactly<FormatException>(() => DrawingXamlTransitionCompiler.Compile(XElement.Parse(
                "<Transitions xmlns=\"urn:mxui:drawing\"><SpringTransition Property=\"Opacity\" " + invalid + "/></Transitions>"), false));
    }
    [TestMethod]
    public void StandardSetterSyntaxGeneratesStaticFieldsAndRejectsInvalidDeclarations()
    {
        var types = new Dictionary<string, string> { ["DrawingBorder"] = "global::MicroSugar.Mxui.DrawControls.DrawingBorder" };
        var source = DrawingXamlStyleCompiler.Compile("""
            <StyleSheet xmlns="urn:mxui:drawing-style" xmlns:d="using:MicroSugar.Mxui.DrawControls">
              <Style Selector="DrawingBorder">
                <Setter Property="Transitions"><d:Transitions>
                  <d:DoubleTransition Property="d:DrawingBorder.Opacity" Duration="0:0:0.2" Delay="0:0:0.05" Easing="QuadraticEaseOut" />
                </d:Transitions></Setter>
              </Style>
            </StyleSheet>
            """, "Generated", "Motion", types, Properties);
        StringAssert.Contains(source, "DrawingElement.OpacityProperty");
        StringAssert.Contains(source, "TimeSpan.FromTicks(2000000L)");
        StringAssert.Contains(source, "DrawingEasing.EaseOut");
        Assert.IsFalse(source.Contains("GetProperty(", StringComparison.Ordinal));
        using var scope = DrawingXamlTransitionCompiler.Enter(Properties, types);
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTransitionCompiler.Compile(XElement.Parse("""
            <Transitions xmlns="urn:mxui:drawing"><BrushTransition Property="Opacity" Duration="0:0:1" /></Transitions>
            """), false));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlTransitionCompiler.Compile(XElement.Parse("""
            <Transitions xmlns="urn:mxui:drawing"><DoubleTransition Property="Opacity" Duration="-0:0:1" /></Transitions>
            """), false));
    }
}
