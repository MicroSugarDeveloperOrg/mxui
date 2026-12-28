using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingUserControlLayoutContractTests
{
    [TestMethod]
    public void SingleRootMeasuresNaturalSizeAndArrangesInLocalContentSpace()
    {
        using var page = new DrawingUserControl { Margin = new Thickness(10) };
        using var root = new Probe(60, 30) { Margin = new Thickness(4, 5, 6, 7) };
        page.Children.Add(root); page.Measure(200, 100);
        Assert.AreEqual(new Size(170, 68), root.Constraint);
        Assert.AreEqual(new Size(90, 62), page.DesiredSize);
        page.Arrange(new Rect(20, 30, 200, 100));
        Assert.AreEqual(new Rect(30, 40, 180, 80), page.LayoutRect);
        Assert.AreEqual(new Rect(4, 5, 170, 68), root.LayoutRect);
        Assert.AreSame(page, root.VisualParent); Assert.AreSame(page, root.LogicalParent);
    }

    [TestMethod]
    public void PageSizeLimitsConstrainContentBeforeMeasuringAndRootAlignmentIsPreserved()
    {
        using var page = new DrawingUserControl { Width = 150, Height = 60, MaxWidth = 120 };
        using var root = new Probe(40, 20) {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        page.Children.Add(root); page.Measure(300, 200);
        Assert.AreEqual(new Size(120, 60), root.Constraint);
        Assert.AreEqual(new Size(120, 60), page.DesiredSize);
        page.Arrange(new Rect(0, 0, 300, 200)); Assert.AreEqual(new Rect(40, 40, 40, 20), root.LayoutRect);
        page.Width = double.NaN; page.Height = double.NaN; page.MinWidth = 80; page.MaxWidth = double.PositiveInfinity; page.MinHeight = 35;
        page.Measure(50, 20); Assert.AreEqual(new Size(80, 35), root.Constraint);
        Assert.AreEqual(new Size(80, 35), page.DesiredSize);
    }

    [TestMethod]
    public void ExplicitChildSizeConstrainsItsOwnMeasurementWithoutChangingPageLimits()
    {
        using var page = new DrawingUserControl { Width = 150, Height = 60, MaxWidth = 120 };
        using var root = new Probe(400, 200) { Width = 40, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        page.Children.Add(root); page.Measure(300, 200);
        Assert.AreEqual(new Size(40, 20), root.Constraint);
        Assert.AreEqual(new Size(120, 60), page.DesiredSize);
        page.Arrange(new Rect(0, 0, 300, 200));
        Assert.AreEqual(new Rect(40, 40, 40, 20), root.LayoutRect);
    }

    [TestMethod]
    public void UnboundedMeasurementRemainsFiniteAndNestedPagesLayoutWithoutForwarding()
    {
        using var outer = new DrawingUserControl(); using var inner = new DrawingUserControl();
        using var stack = new DrawingStack { Spacing = 5 }; using var first = new Probe(30, 20); using var second = new Probe(40, 15);
        outer.Children.Add(inner); inner.Children.Add(stack); stack.Children.Add(first); stack.Children.Add(second);
        outer.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(40, 40), outer.DesiredSize);
        outer.Arrange(new Rect(0, 0, 100, 80));
        Assert.AreEqual(new Rect(0, 0, 100, 80), inner.LayoutRect);
        Assert.AreEqual(new Rect(0, 25, 100, 15), second.LayoutRect);
    }

    [TestMethod]
    public void CachedLayoutReactsToDescendantChangesResizeAndRootReplacement()
    {
        using var page = new DrawingUserControl(); using var first = new Probe(60, 30); using var second = new Probe(45, 25);
        page.Children.Add(first); page.Measure(200, 100); page.Arrange(new Rect(0, 0, 200, 100));
        var measures = first.Measures; var arrangements = first.Arrangements;
        page.Measure(200, 100); page.Arrange(new Rect(0, 0, 200, 100)); page.Arrange(new Rect(10, 10, 200, 100));
        Assert.AreEqual(measures, first.Measures); Assert.AreEqual(arrangements, first.Arrangements);
        first.Width = 90; page.Measure(200, 100); Assert.AreEqual(90d, page.DesiredSize.Width);
        page.Arrange(new Rect(0, 0, 120, 80)); Assert.AreEqual(80d, first.LayoutRect.Height);
        page.Children[0] = second; page.Measure(120, 80); page.Arrange(new Rect(0, 0, 120, 80));
        Assert.AreEqual(new Size(45, 25), page.DesiredSize); Assert.AreEqual(new Rect(0, 0, 120, 80), second.LayoutRect);
        Assert.IsNull(first.VisualParent); Assert.IsNull(first.LogicalParent); Assert.IsFalse(first.IsDisposed);
        page.Dispose(); Assert.IsFalse(second.IsDisposed); Assert.IsNull(second.VisualParent);
    }

    [TestMethod]
    public void EmptyHiddenAndDisposedContentDoNotOccupyNaturalSize()
    {
        using var page = new DrawingUserControl(); using var root = new Probe(60, 30);
        page.Measure(200, 100); Assert.AreEqual(default(Size), page.DesiredSize);
        page.Children.Add(root); page.Measure(200, 100); Assert.AreEqual(new Size(60, 30), page.DesiredSize);
        root.IsVisible = false; page.Measure(200, 100); page.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(default(Size), page.DesiredSize); Assert.AreEqual(0, root.Arrangements);
        root.IsVisible = true; page.Arrange(new Rect(0, 0, 200, 100)); Assert.AreEqual(1, root.Arrangements);
        root.Dispose(); Assert.AreEqual(0, page.Children.Count);
        page.Measure(200, 100); Assert.AreEqual(default(Size), page.DesiredSize);
    }

    [TestMethod]
    public void MultipleRootsFailClearlyWhileCustomLayoutsCanOptOut()
    {
        using var page = new DrawingUserControl(); using var first = new Probe(20, 10); using var second = new Probe(40, 15);
        page.Children.Add(first); page.Children.Add(second);
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => page.Measure(200, 100)).Message, "single content root");
        page.Children.Clear();
        using var custom = new CustomPage(); custom.Children.Add(first); custom.Children.Add(second);
        custom.Measure(200, 100); custom.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(new Size(60, 15), custom.DesiredSize); Assert.AreEqual(new Rect(20, 0, 40, 100), second.LayoutRect);
    }

    [TestMethod]
    public void DrawingPanelKeepsItsAbsoluteLayoutContract()
    {
        using var panel = new DrawingPanel(); using var root = new Probe(60, 30);
        panel.Children.Add(root); root.Arrange(new Rect(7, 8, 20, 10));
        panel.Measure(200, 100); panel.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(default(Size), panel.DesiredSize); Assert.AreEqual(new Rect(7, 8, 20, 10), root.LayoutRect);
    }

    [TestMethod]
    public void ReentrantMeasurementUsesNewRootOnNextPassAndDoesNotPublishRetiredSize()
    {
        using var page = new DrawingUserControl(); using var first = new Probe(60, 30); using var second = new Probe(45, 25);
        first.Measuring = () => { first.Measuring = null; page.Children.Clear(); page.Children.Add(second); };
        page.Children.Add(first); page.Measure(200, 100); Assert.AreEqual(default(Size), page.DesiredSize);
        page.Measure(200, 100); page.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(new Size(45, 25), page.DesiredSize); Assert.AreEqual(new Rect(0, 0, 200, 100), second.LayoutRect);
        Assert.IsFalse(first.IsDisposed);
    }

    [TestMethod]
    public void ReentrantArrangementReplacesRootWithoutKeepingTheRetiredProjection()
    {
        using var page = new DrawingUserControl(); using var first = new Probe(60, 30); using var second = new Probe(45, 25);
        first.Arranging = () => { first.Arranging = null; page.Children.Clear(); page.Children.Add(second); };
        page.Children.Add(first); page.Arrange(new Rect(0, 0, 200, 100));
        Assert.IsNull(first.VisualParent); Assert.AreEqual(default(Rect), second.LayoutRect);
        page.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(new Rect(0, 0, 200, 100), second.LayoutRect); Assert.AreSame(page, second.VisualParent);
    }

    private sealed class Probe(double width, double height) : DrawingElement
    {
        internal Size Constraint;
        internal int Measures, Arrangements;
        internal Action? Measuring;
        internal Action? Arranging;
        protected override Size MeasureOverride(Size constraint)
        { Measures++; Constraint = constraint; Measuring?.Invoke(); return new Size(Math.Min(width, constraint.Width), Math.Min(height, constraint.Height)); }
        protected override void ArrangeOverride(Size size) { Arrangements++; Arranging?.Invoke(); }
    }

    private sealed class CustomPage : DrawingUserControl
    {
        protected override Size MeasureOverride(Size constraint)
        {
            double width = 0, height = 0;
            foreach (var child in Children) { child.Measure(constraint.Width, constraint.Height); width += child.DesiredSize.Width; height = Math.Max(height, child.DesiredSize.Height); }
            return new Size(width, height);
        }
        protected override void ArrangeOverride(Size size)
        {
            double x = 0;
            foreach (var child in Children) { child.Arrange(new Rect(x, 0, child.DesiredSize.Width, size.Height)); x += child.DesiredSize.Width; }
        }
    }
}
