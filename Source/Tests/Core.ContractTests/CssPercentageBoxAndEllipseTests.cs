using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CssPercentageBoxAndEllipseTests
{
    private static DrawingStyleSheet Sheet(string css) => (DrawingStyleSheet)CssPaintAndIndexedBindingContractTests.Compile(css, extension: ".mxcss")
        .GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
    [TestMethod]
    public void AllPercentageSpacingSidesUseContainingWidthAndKeepNegativeMargins()
    {
        using var box = new DrawingBorder { FontSize = 10 };
        var styles = Sheet("DrawingBorder { margin: 10% 20% -5% 4%; padding: calc(5% + 1em); }").Attach(box);
        box.Measure(500, 1000);
        Assert.AreEqual(new Thickness(20, 50, 100, -25), box.Margin);
        Assert.AreEqual(new Thickness(35), box.Padding);
        box.Arrange(new(0, 0, 500, 1000)); Assert.AreEqual(new Thickness(35), box.Padding);
        box.Measure(1000, 1000); Assert.AreEqual(new Thickness(60), box.Padding);
        box.Padding = new(3); box.Measure(500, 1000); Assert.AreEqual(new Thickness(3), box.Padding);
        box.ClearValue(DrawingContentPresenter.PaddingProperty); Assert.AreEqual(new Thickness(35), box.Padding);
        styles.Dispose(); Assert.AreEqual(Thickness.Zero, box.Padding); Assert.AreEqual(Thickness.Zero, box.Margin);
    }
    [TestMethod]
    public void PercentageAndAbsoluteSpacingShareCascadePrecedence()
    {
        using var box = new DrawingBorder();
        using var styles = Sheet("DrawingBorder { padding: 10%; margin: 2%; } DrawingBorder.compact { padding: 3px; margin: 1px; }").Attach(box);
        box.Measure(300, 200); Assert.AreEqual(new Thickness(30), box.Padding);
        box.StyleClasses.Add("compact"); box.Measure(300, 200); Assert.AreEqual(new Thickness(3), box.Padding); Assert.AreEqual(new Thickness(1), box.Margin);
        box.StyleClasses.Remove("compact"); box.Measure(300, 200); Assert.AreEqual(new Thickness(30), box.Padding); Assert.AreEqual(new Thickness(6), box.Margin);
    }
    [TestMethod]
    public void DirectTypedBoxFontUnitsObserveTheRootEvenWhenTheTargetsFontIsLocal()
    {
        using var child = new DrawingBorder { FontSize = 10, Child = new DrawingBorder { Width = 10, Height = 10 } };
        using var root = new DrawingStack { FontSize = 20, Children = { child } };
        var rem = new DrawingLength(0, false, 0, 0, 1);
        child.PaddingLength = new DrawingCssBoxLengths(rem, rem, rem, rem);
        root.Measure(400, 400); Assert.AreEqual(new Thickness(20), child.Padding); var desired = child.DesiredSize;
        root.FontSize = 40; root.Measure(400, 400); Assert.AreEqual(new Thickness(40), child.Padding); Assert.IsTrue(child.DesiredSize.Height > desired.Height);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingCssBoxLengths(new(double.NaN), rem, rem, rem));
    }
    [TestMethod]
    public void IndefiniteWidthUsesZeroPercentageContributionWithoutLayoutFeedback()
    {
        using var box = new DrawingBorder { FontSize = 10 };
        using var styles = Sheet("DrawingBorder { margin: calc(10% + 1em); padding: 5%; }").Attach(box);
        box.Measure(double.PositiveInfinity, 100); Assert.AreEqual(new Thickness(10), box.Margin); Assert.AreEqual(Thickness.Zero, box.Padding);
        box.Arrange(new(0, 0, 200, 100)); Assert.AreEqual(new Thickness(10), box.Margin);
        box.Measure(400, 100); Assert.AreEqual(new Thickness(50), box.Margin);
        var desired = box.DesiredSize; box.Measure(400, 100); Assert.AreEqual(desired, box.DesiredSize);
    }
    [TestMethod]
    public void TemplatePaddingTracksContainingWidthEvenWhenOwnerBorderBoxSizeIsFixed()
    {
        using var owner = new DrawingButton { Width = 100, Height = 80, Theme = null };
        owner.Template = new DrawingControlTemplate(_ => new DrawingBorder(), context => context.Bind((DrawingBorder)context.Root, DrawingContentPresenter.PaddingProperty, DrawingContentControl.PaddingProperty));
        using var style = Sheet("DrawingButton { padding: 5%; }").Attach(owner);
        owner.Measure(400, 200); owner.Arrange(new(0, 0, 400, 200));
        var root = (DrawingBorder)owner.TemplateRoot!; Assert.AreEqual(new Thickness(20), root.Padding);
        owner.Measure(800, 200); owner.Arrange(new(0, 0, 800, 200));
        Assert.AreEqual(new Thickness(40), root.Padding); Assert.AreSame(root, owner.TemplateRoot);
    }
    [TestMethod]
    public void DirectRemPaddingRefreshesTemplateBindingsAtAnUnchangedMeasureConstraint()
    {
        using var scene = new DrawingScene(null) { FontSize = 10 };
        using var owner = new DrawingButton { Width = 100, Height = 80, FontSize = 12, Theme = null };
        scene.Children.Add(owner);
        owner.Template = new DrawingControlTemplate(_ => new DrawingBorder(), context => context.Bind((DrawingBorder)context.Root, DrawingContentPresenter.PaddingProperty, DrawingContentControl.PaddingProperty));
        var rem = new DrawingLength(0, true, 0, 0, 2);
        owner.PaddingLength = new DrawingCssBoxLengths(rem, rem, rem, rem);
        owner.Measure(400, 200); owner.Arrange(new(0, 0, 400, 200));
        var root = (DrawingBorder)owner.TemplateRoot!; Assert.AreEqual(new Thickness(20), root.Padding);
        scene.FontSize = 20; owner.Measure(400, 200); owner.Arrange(new(0, 0, 400, 200));
        Assert.AreEqual(new Thickness(40), root.Padding); Assert.AreSame(root, owner.TemplateRoot);
    }
    [TestMethod]
    public void PercentageEllipsesResolveAxesOnResizeAndCircularShorthandStillUsesBothAxes()
    {
        using var box = new DrawingBorder(); var styles = Sheet("DrawingBorder { border-radius: 50% / 25%; }").Attach(box);
        box.Measure(200, 80); box.Arrange(new(0, 0, 200, 80));
        Assert.AreEqual(new CornerRadius(100, 100, 100, 100, 20, 20, 20, 20), box.CornerRadius);
        box.Measure(400, 160); box.Arrange(new(0, 0, 400, 160)); Assert.AreEqual(200d, box.CornerRadius.TopLeft); Assert.AreEqual(40d, box.CornerRadius.TopLeftY);
        box.CornerRadius = 3; box.Measure(100, 60); box.Arrange(new(0, 0, 100, 60)); Assert.AreEqual(new CornerRadius(3), box.CornerRadius);
        box.ClearValue(DrawingElement.CornerRadiusProperty); Assert.AreEqual(50d, box.CornerRadius.TopLeft);
        styles.Dispose(); using var shorthand = Sheet("DrawingBorder { border-radius: 50%; }").Attach(box);
        Assert.AreEqual(50d, box.CornerRadius.TopLeft); Assert.AreEqual(30d, box.CornerRadius.TopLeftY);
    }
    [TestMethod]
    public void EllipticalFontRadiiRetainBothAxesInGeometryAndInterpolation()
    {
        using var box = new DrawingBorder { FontSize = 10 };
        using var styles = Sheet("DrawingBorder { border-radius: 1em 2em / 3em 4em; }").Attach(box);
        Assert.AreEqual(new CornerRadius(10, 20, 10, 20, 30, 40, 30, 40), box.CornerRadius);
        box.FontSize = 20; Assert.AreEqual(60d, box.CornerRadius.TopLeftY);
        var radius = new CornerRadius(40, 40, 40, 40, 10, 10, 10, 10);
        Assert.IsFalse(DrawingRoundedRectangle.TryResolveUniform(new(0, 0, 100, 40), radius, out _));
        var path = DrawingRoundedRectangle.GetPath(new(0, 0, 100, 40), radius);
        Assert.IsTrue(path.Commands.Any(command => command.Kind == DrawingPathCommandKind.CubicTo));
        Assert.IsTrue(path.FillContains(new Point(20, 2), flatteningTolerance: .01));
        Assert.IsFalse(path.FillContains(new Point(2, 2), flatteningTolerance: .01));
        Assert.IsFalse(path.FillContains(new Point(10, 3), flatteningTolerance: .01));
        Assert.IsTrue(DrawingRoundedRectangle.GetPath(new(0, 0, 100, 40), new CornerRadius(40)).FillContains(new Point(10, 3), flatteningTolerance: .01));
        Assert.AreNotSame(path, DrawingRoundedRectangle.GetPath(new(0, 0, 100, 40), new CornerRadius(40)));
        Assert.AreEqual(radius.Scale(.5), DrawingInterpolators.CornerRadius(CornerRadius.Zero, radius, .5));
        Assert.AreEqual(8d, radius.Deflate(2).TopLeftY);
    }
    [TestMethod]
    public void AbsoluteEllipticalKeyframesRetainBothAxes()
    {
        using var scene = new DrawingScene(null);
        using var target = new DrawingBorder { Theme = null };
        scene.Children.Add(target); scene.OnLoaded();
        using var styles = Sheet("@keyframes ellipse { from { border-radius: 40px / 10px; } to { border-radius: 10px / 40px; } } DrawingBorder { animation: ellipse 1s linear; }").Attach(target);
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(250));
        Assert.AreEqual(32.5d, target.CornerRadius.TopLeft, 1e-8);
        Assert.AreEqual(17.5d, target.CornerRadius.TopLeftY, 1e-8);
    }
    [TestMethod]
    [DataRow("border-radius: 10px / 20px / 30px")]
    [DataRow("padding: 10% / 20%")]
    [DataRow("border-radius: 10% 20% 30% 40% 50%")]
    public void InvalidBoxSlashSyntaxIsRejectedAtBuildTime(string declaration)
    { Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { " + declaration + "; }", extension: ".mxcss").Code); }
}
