using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStackTests
{
    private sealed class ConstraintElement : DrawingElement
    {
        protected override Size MeasureOverride(Size constraint) => new(Math.Min(200, constraint.Width), 10);
    }

    [TestMethod]
    public void MinMaxApplyToContentBeforeMarginsSoStackDoesNotOverlap()
    {
        using var stack = new DrawingStack();
        using var a = new DrawingButton { Height = 5, MinHeight = 30, MaxHeight = 20, Margin = new Thickness(5) };
        using var b = new DrawingButton { Height = 10 };
        stack.Children.Add(a); stack.Children.Add(b); stack.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreEqual(40d, a.DesiredSize.Height);
        Assert.AreEqual(30d, a.LayoutRect.Height);
        Assert.AreEqual(40d, b.LayoutRect.Y);
        a.MinHeight = 0; a.Height = 60; stack.UpdateLayout();
        Assert.AreEqual(30d, a.DesiredSize.Height); Assert.AreEqual(20d, a.LayoutRect.Height);
        Assert.AreEqual(30d, b.LayoutRect.Y);
    }

    [TestMethod]
    public void ArrangeWithNewConstraintRemeasuresNonStretchContent()
    {
        using var child = new ConstraintElement { HorizontalAlignment = HorizontalAlignment.Left };
        child.Measure(50, 100); child.Arrange(new Rect(0, 0, 150, 100));
        Assert.AreEqual(150d, child.LayoutRect.Width);
        child.Arrange(new Rect(0, 0, 80, 100)); Assert.AreEqual(80d, child.LayoutRect.Width);
    }

    [TestMethod]
    public void ExplicitSizeAppliesEvenWhenSubclassMeasuresIntrinsicContent()
    {
        using var child = new IntrinsicElement { Width = 60, Height = 30, Margin = new Thickness(2) };
        child.Measure(100, 100); Assert.AreEqual(new Size(64, 34), child.DesiredSize);
    }

    [TestMethod]
    public void InvalidStackPropertyAssignmentsPreservePreviousValues()
    {
        using var stack = new DrawingStack { Spacing = 8, Orientation = Orientation.Horizontal };
        foreach (var spacing in new[] { -1d, double.NaN, double.PositiveInfinity })
        { stack.Spacing = spacing; Assert.AreEqual(8d, stack.Spacing); }
        stack.Orientation = (Orientation)99; Assert.AreEqual(Orientation.Horizontal, stack.Orientation);
    }

    private sealed class IntrinsicElement : DrawingElement
    { protected override Size MeasureOverride(Size constraint) => new Size(20, 10); }

    [TestMethod]
    public void NonStretchIntrinsicSizeDoesNotCountMarginTwice()
    {
        using var stack = new DrawingStack();
        using var child = new IntrinsicElement { Margin = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(child); stack.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreEqual(new Size(30, 20), child.DesiredSize);
        Assert.AreEqual(new Rect(40, 5, 20, 10), child.LayoutRect);
    }

    [TestMethod]
    public void VerticalLayoutMeasuresChildrenMarginsAndSpacing()
    {
        using var stack = new DrawingStack { Spacing = 5 };
        using var a = new DrawingButton { Width = 30, Height = 20, Margin = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center };
        using var b = new DrawingButton { Width = 40, Height = 10 };
        stack.Children.Add(a); stack.Children.Add(b);
        stack.Measure(100, 100);
        Assert.AreEqual(new Size(40, 39), stack.DesiredSize);
        stack.Arrange(new Rect(10, 15, 100, 100));
        Assert.AreEqual(new Rect(35, 2, 30, 20), a.LayoutRect);
        Assert.AreEqual(new Rect(30, 29, 40, 10), b.LayoutRect, "A fixed-width Stretch child is centred across the stack (WPF, C85).");
        Assert.AreSame(typeof(IView).Assembly, typeof(IDrawingStack).Assembly);
        Assert.IsFalse(stack is IVirtualView);
    }

    [TestMethod]
    public void DynamicChangesAndOrientationReflowWithoutManualChildArrange()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 100));
        using var stack = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 10 };
        scene.Children.Add(stack); stack.Arrange(new Rect(0, 0, 300, 100));
        using var a = new DrawingButton { Width = 40, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        using var b = new DrawingButton { Width = 50, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        stack.Children.Add(a); stack.Children.Add(b); scene.UpdateLayout();
        Assert.AreEqual(50d, b.LayoutRect.X);
        a.Width = 70; scene.UpdateLayout(); Assert.AreEqual(80d, b.LayoutRect.X);
        a.IsVisible = false; scene.UpdateLayout(); Assert.AreEqual(0d, b.LayoutRect.X);
        a.IsVisible = true; stack.Spacing = 4; scene.UpdateLayout(); Assert.AreEqual(74d, b.LayoutRect.X);
        stack.Orientation = Orientation.Vertical; scene.UpdateLayout(); Assert.AreEqual(24d, b.LayoutRect.Y);
        Assert.AreSame(b, scene.HitTest(new Point(10, 25)));
        stack.Children.Remove(a); scene.UpdateLayout(); Assert.AreEqual(0d, b.LayoutRect.Y);
    }

    [TestMethod]
    public void NestedStacksUseIntrinsicSizesAndResizeCrossAxis()
    {
        using var outer = new DrawingStack(); using var inner = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 3 };
        using var a = new DrawingButton { Width = 20, Height = 10 };
        using var b = new DrawingButton { Width = 30, Height = 15 };
        inner.Children.Add(a); inner.Children.Add(b); outer.Children.Add(inner);
        outer.Measure(100, 100); Assert.AreEqual(new Size(53, 15), outer.DesiredSize);
        outer.Arrange(new Rect(0, 0, 100, 100)); Assert.AreEqual(100d, inner.LayoutRect.Width);
        Assert.AreEqual(23d, b.LayoutRect.X);
        outer.Arrange(new Rect(0, 0, 80, 100)); Assert.AreEqual(80d, inner.LayoutRect.Width);
    }

    [TestMethod]
    public void EmptyStackAndMainAxisOverflowAreDeterministic()
    {
        using var stack = new DrawingStack { Spacing = 10 };
        stack.Measure(100, 100); Assert.AreEqual(Size.Zero, stack.DesiredSize);
        using var a = new DrawingButton { Height = 80 }; using var b = new DrawingButton { Height = 70 };
        stack.Children.Add(a); stack.Children.Add(b); stack.Arrange(new Rect(0, 0, 100, 100));
        Assert.AreEqual(90d, b.LayoutRect.Y); Assert.AreEqual(70d, b.LayoutRect.Height);
        stack.Children.Clear(); stack.UpdateLayout(); Assert.AreEqual(Size.Zero, stack.DesiredSize);
    }
}
