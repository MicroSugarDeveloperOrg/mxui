using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CssBoxConstraintBackgroundTests
{
    private sealed class DimensionProbe : DrawingBorder
    {
        public double RequestedWidth { get; private set; }
        protected override Size MeasureOverride(Size constraint) { RequestedWidth = Width; return base.MeasureOverride(constraint); }
    }
    private static DrawingStyleSheet Sheet(string css) => (DrawingStyleSheet)CssPaintAndIndexedBindingContractTests.Compile(css, extension: ".mxcss")
        .GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
    [TestMethod]
    public void RelativeBoxesUseCssSideOrderObserveFontsAndWithdraw()
    {
        using var target = new DrawingBorder { FontSize = 10 };
        var root = new DrawingBorder { FontSize = 20, Child = target };
        using var styles = Sheet("DrawingBorder { padding: 1em calc(1rem + 2px) 3em 4px; corner-radius: 1em 2em 3em 4em; }").Attach(target);
        Assert.AreEqual(new Thickness(4, 10, 22, 30), target.Padding);
        Assert.AreEqual(new CornerRadius(10, 20, 30, 40), target.CornerRadius);
        root.FontSize = 30; target.FontSize = 12;
        Assert.AreEqual(new Thickness(4, 12, 32, 36), target.Padding);
        target.Padding = new(3); root.FontSize = 40; Assert.AreEqual(new Thickness(3), target.Padding);
        styles.Dispose(); Assert.AreEqual(default(CornerRadius), target.CornerRadius);
    }
    [TestMethod]
    public void XamlRelativeBoxesKeepLegacyCommaOrder()
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("<DrawingBorder xmlns=\"urn:mxui:drawing\" FontSize=\"10\" Padding=\"1em,2em\" CornerRadius=\"1em,2em,3em,4em\"/>");
        using var target = (DrawingBorder)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        Assert.AreEqual(new Thickness(10, 20), target.Padding); Assert.AreEqual(new CornerRadius(10, 20, 30, 40), target.CornerRadius);
    }
    [TestMethod]
    public void PercentConstraintsResolveFromCurrentMeasureWithoutFeedback()
    {
        using var target = new DrawingBorder { FontSize = 10 };
        using var styles = Sheet("DrawingBorder { width: calc(50% - 1em); height: 25%; }").Attach(target);
        target.Measure(400, 200); target.Arrange(new(0, 0, 400, 200));
        Assert.AreEqual(190d, target.LayoutRect.Width); Assert.AreEqual(50d, target.LayoutRect.Height);
        target.Measure(600, 400); target.Arrange(new(0, 0, 600, 400));
        Assert.AreEqual(290d, target.LayoutRect.Width); Assert.AreEqual(100d, target.LayoutRect.Height);
        var invalidations = 0; target.Invalidated += (_, _) => invalidations++;
        target.Measure(600, 400); target.Arrange(new(0, 0, 600, 400)); Assert.AreEqual(0, invalidations);
        target.Width = 80; target.Measure(600, 400); target.Arrange(new(0, 0, 600, 400)); Assert.AreEqual(80d, target.LayoutRect.Width);
        target.ClearValue(DrawingElement.WidthProperty); target.Measure(600, 400); target.Arrange(new(0, 0, 600, 400)); Assert.AreEqual(290d, target.LayoutRect.Width);
    }
    [TestMethod]
    public void FixedParentBoundsPercentagesInsideAnUnboundedStack()
    {
        using var target = new DrawingBorder { FontSize = 18, Child = new DrawingTextBlock { Text = "content" } };
        var parent = new DrawingBorder { Width = 420, Height = 180, Child = target };
        using var root = new DrawingStack { Children = { parent } };
        using var styles = Sheet("DrawingBorder { width: calc(70% - 1em); height: 60%; }").Attach(target);
        root.Measure(820, double.PositiveInfinity); root.Arrange(new(0, 0, 820, root.DesiredSize.Height));
        Assert.AreEqual(276d, target.LayoutRect.Width); Assert.AreEqual(108d, target.LayoutRect.Height);
        parent.Width = 580; root.Measure(820, double.PositiveInfinity); root.Arrange(new(0, 0, 820, root.DesiredSize.Height));
        Assert.AreEqual(388d, target.LayoutRect.Width);
    }
    [TestMethod]
    public void DirectTypedFontConstraintsObserveTheRootAndZeroPercentStaysZeroWhenUnbounded()
    {
        var target = new DrawingBorder { FontSize = 10, WidthLength = new(0, false, 0, 1, 2), HeightLength = new(0, true) };
        using var root = new DrawingStack { FontSize = 20, Children = { target } };
        root.Measure(400, double.PositiveInfinity); root.Arrange(new(0, 0, 400, 100));
        Assert.AreEqual(50d, target.LayoutRect.Width); Assert.AreEqual(0d, target.LayoutRect.Height);
        root.FontSize = 30; Assert.IsFalse(target.IsMeasureValid);
        root.Measure(400, double.PositiveInfinity); root.Arrange(new(0, 0, 400, 100));
        Assert.AreEqual(70d, target.LayoutRect.Width); Assert.AreEqual(0d, target.LayoutRect.Height);
        target.WidthLength = null; target.HeightLength = null;
    }
    [TestMethod]
    public void FiniteArrangeDoesNotHalveAPreviouslyMeasuredWrapItemAgain()
    {
        using var target = new DrawingBorder();
        using var styles = Sheet("DrawingBorder { width: 50%; height: 20px; }").Attach(target);
        target.Measure(400, 100); Assert.AreEqual(200d, target.DesiredSize.Width);
        target.Arrange(new(0, 0, 200, 20)); Assert.AreEqual(200d, target.LayoutRect.Width);
        target.Measure(200, 100); target.Arrange(new(0, 0, 100, 20)); Assert.AreEqual(100d, target.LayoutRect.Width);
    }
    [TestMethod]
    public void StandaloneArrangeCanEstablishAndResizeItsOwnConstraint()
    {
        using var target = new DrawingBorder(); using var styles = Sheet("DrawingBorder { width: 50%; }").Attach(target);
        target.Arrange(new(0, 0, 400, 100)); Assert.AreEqual(200d, target.LayoutRect.Width);
        target.Arrange(new(0, 0, 600, 100)); Assert.AreEqual(300d, target.LayoutRect.Width);
    }
    [TestMethod]
    public void MeasureOverridesSeeTheWinningConstraintInsteadOfAnOverriddenThemeRequest()
    {
        using var target = new DimensionProbe();
        target.SetValueFromProvider(DrawingElement.WidthProperty, 90d, MicroSugar.Mxui.Data.BindableValuePriority.Theme, new object());
        using var styles = Sheet("DrawingBorder { width: 50%; }").Attach(target);
        target.Measure(400, 100); Assert.AreEqual(200d, target.RequestedWidth); target.Arrange(new(0, 0, 400, 100)); Assert.AreEqual(200d, target.LayoutRect.Width);
    }
    [TestMethod]
    public void IntrinsicHeightStaysAutoAndZeroPercentIsAnExplicitZero()
    {
        using var target = new DrawingBorder { Child = new DrawingBorder { Height = 40, Width = 20 } };
        using var styles = Sheet("DrawingBorder { width: 0%; height: 50%; }").Attach(target);
        target.Measure(300, double.PositiveInfinity); target.Arrange(new(0, 0, 300, 40));
        Assert.AreEqual(0d, target.LayoutRect.Width); Assert.AreEqual(40d, target.LayoutRect.Height);
    }
    [TestMethod]
    public void PercentageAndAbsoluteDeclarationsShareCascadePrecedence()
    {
        using var target = new DrawingBorder(); target.StyleClasses.Add("fixed");
        using var styles = Sheet("DrawingBorder { width: 50%; } .fixed { width: 90px; }").Attach(target);
        target.Measure(400, 100); target.Arrange(new(0, 0, 400, 100)); Assert.AreEqual(90d, target.LayoutRect.Width);
        target.StyleClasses.Clear(); target.Measure(400, 100); target.Arrange(new(0, 0, 400, 100)); Assert.AreEqual(200d, target.LayoutRect.Width);
        target.Width = double.NaN; Assert.IsFalse(target.IsMeasureValid, "A same-value local auto request still changes relative/absolute precedence.");
        target.Measure(400, 100); target.Arrange(new(0, 0, 400, 100)); Assert.AreEqual(400d, target.LayoutRect.Width);
    }
    [TestMethod]
    public void CssAutoAndUnlimitedOverrideLowerPriorityLengthsWhileZeroRemainsExplicit()
    {
        using var target = new DrawingBorder { Child = new DrawingBorder { Width = 40, Height = 30 } };
        using var styles = Sheet("DrawingBorder { width: 0; max-height: 0; } .auto { width: auto; max-height: auto; }").Attach(target);
        target.Measure(100, 100);
        target.Arrange(new(0, 0, 100, 100));
        Assert.AreEqual(0d, target.DesiredSize.Width);
        Assert.AreEqual(0d, target.LayoutRect.Height);
        target.StyleClasses.Add("auto");
        target.Measure(100, 100);
        target.Arrange(new(0, 0, 100, 100));
        Assert.IsTrue(double.IsNaN(target.Width));
        Assert.IsTrue(double.IsPositiveInfinity(target.MaxHeight));
        Assert.AreEqual(40d, target.DesiredSize.Width);
        Assert.AreEqual(100d, target.LayoutRect.Height);
    }

    [TestMethod]
    public void BackgroundLonghandsMergeAcrossRulesAndShorthandResetsThem()
    {
        using var target = new DrawingBorder(); target.StyleClasses.Add("base");
        using var styles = Sheet(".base { background: linear-gradient(to right, red, transparent), blue; } .color { background-color: green; } .reset { background: white; }").Attach(target);
        target.Arrange(new(0, 0, 200, 80));
        var initial = (DrawingLayeredBrush)target.Background!; Assert.AreEqual(Colors.Blue, ((SolidColorBrush)initial.Layers[^1]).Color);
        target.StyleClasses.Add("color"); var updated = (DrawingLayeredBrush)target.Background!;
        Assert.IsInstanceOfType<LinearGradientBrush>(updated.Layers[0]); Assert.AreEqual(Colors.Green, ((SolidColorBrush)updated.Layers[^1]).Color);
        target.StyleClasses.Add("reset"); Assert.AreEqual(Colors.White, ((SolidColorBrush)target.Background!).Color);
        target.StyleClasses.Remove("reset"); Assert.IsInstanceOfType<DrawingLayeredBrush>(target.Background);
        target.Background = Brushes.Gold; target.StyleClasses.Clear(); Assert.AreEqual(Brushes.Gold, target.Background);
    }
    [TestMethod]
    public void SameRuleLonghandsRespectOrderAndNoneOnlyClearsImages()
    {
        using var target = new DrawingBorder();
        using var styles = Sheet("DrawingBorder { background-color: red; background-image: linear-gradient(blue, transparent); }").Attach(target);
        Assert.IsInstanceOfType<DrawingLayeredBrush>(target.Background);
        using var replacement = Sheet("DrawingBorder { background: yellow; background-image: none; background-color: green; }").Attach(target);
        Assert.AreEqual(Colors.Green, ((SolidColorBrush)target.Background!).Color);
        using var cleared = Sheet("DrawingBorder { background: null; }").Attach(target);
        Assert.IsNull(target.Background);
    }
    [TestMethod]
    public void VariablesResourcesAndCurrentColorWorkInsideLonghandComposition()
    {
        using var target = new DrawingBorder { Foreground = Brushes.Red };
        target.Resources["paper"] = Brushes.White;
        using var styles = Sheet(":root { --image: linear-gradient(currentColor, transparent); } DrawingBorder { background-image: var(--image); background-color: resource(paper); }").AttachScope(target);
        Assert.AreEqual(Colors.Red, ((LinearGradientBrush)((DrawingLayeredBrush)target.Background!).Layers[0]).GradientStops[0].Color);
        target.Foreground = Brushes.Blue; target.Resources["paper"] = Brushes.Green;
        var result = (DrawingLayeredBrush)target.Background!;
        Assert.AreEqual(Colors.Blue, ((LinearGradientBrush)result.Layers[0]).GradientStops[0].Color);
        Assert.AreEqual(Colors.Green, ((SolidColorBrush)result.Layers[^1]).Color);
    }
}
