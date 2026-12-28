using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFlowDirectionContractTests
{
    [TestMethod]
    public void InheritedLayoutMirrorsSlotsWithoutMirroringRenderTransformsOrText()
    {
        using var stack=new DrawingStack {Orientation=Orientation.Horizontal,Spacing=5,FlowDirection=DrawingFlowDirection.RightToLeft};
        using var first=new DrawingTextBlock {Text="ABC",Width=30,Height=20}; using var second=new DrawingBorder {Width=50,Height=20};
        stack.Children.Add(first); stack.Children.Add(second); stack.Measure(200,40); stack.Arrange(new Rect(0,0,200,40));
        Assert.AreEqual(170d,first.LayoutRect.X); Assert.AreEqual(115d,second.LayoutRect.X);
        Assert.AreEqual(DrawingFlowDirection.RightToLeft,first.FlowDirection); Assert.AreEqual("ABC",first.Text); Assert.IsTrue(first.RenderTransform.IsIdentity);
        first.InvalidateArrange(); first.UpdateLayout(); Assert.AreEqual(170d,first.LayoutRect.X,"Updating a retained logical slot must not mirror twice.");
        stack.Arrange(new Rect(0,0,300,40)); Assert.AreEqual(270d,first.LayoutRect.X,"A fixed-width child still moves when its RTL parent's width changes.");
        stack.FlowDirection=DrawingFlowDirection.LeftToRight; stack.UpdateLayout(); Assert.AreEqual(0d,first.LayoutRect.X); Assert.AreEqual(35d,second.LayoutRect.X);
    }
    [TestMethod]
    public void GridColumnsAndSpansUseLogicalLeadingEdge()
    {
        using var grid=new DrawingGrid {FlowDirection=DrawingFlowDirection.RightToLeft};
        grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(60)}); grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(140)});
        using var first=new DrawingBorder(); using var second=new DrawingBorder(); grid.Children.Add(first); grid.Children.Add(second);
        DrawingGrid.SetColumn(second,1); grid.Measure(200,40); grid.Arrange(new Rect(0,0,200,40));
        Assert.AreEqual(new Rect(140,0,60,40),first.LayoutRect); Assert.AreEqual(new Rect(0,0,140,40),second.LayoutRect);
        DrawingGrid.SetColumnSpan(first,2); grid.InvalidateMeasure(); grid.UpdateLayout(); Assert.AreEqual(new Rect(0,0,200,40),first.LayoutRect);
    }
    [TestMethod]
    public void LocalDirectionOverrideAndLogicalMarginsRemainIndependent()
    {
        using var parent=new DrawingBorder {FlowDirection=DrawingFlowDirection.RightToLeft};
        using var child=new DrawingBorder {Width=40,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(10,0,20,0)};
        parent.Child=child; parent.Measure(200,40); parent.Arrange(new Rect(0,0,200,40)); Assert.AreEqual(150d,child.LayoutRect.X);
        child.FlowDirection=DrawingFlowDirection.LeftToRight; parent.UpdateLayout(); Assert.AreEqual(10d,child.LayoutRect.X);
    }
    [TestMethod]
    public void ScrollOffsetStartsAtRightAndPhysicalNavigationConvertsOnce()
    {
        using var scroll=new DrawingScrollViewer {FlowDirection=DrawingFlowDirection.RightToLeft,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        using var content=new DrawingBorder {MinWidth=500,Height=50}; scroll.Content=content; scroll.Measure(200,50); scroll.Arrange(new Rect(0,0,200,50));
        Assert.AreEqual(-300d,content.LayoutRect.X); scroll.ScrollTo(100,0); scroll.UpdateLayout(); Assert.AreEqual(-200d,content.LayoutRect.X);
        Assert.AreEqual(Key.Right,DrawingFlowLayout.LogicalKey(scroll,Key.Left)); Assert.AreEqual(-1,DrawingFlowLayout.HorizontalStep(scroll,1));
        DrawingFlowLayout.ArrangePhysical(content,new Rect(-100,0,500,50)); Assert.AreEqual(-100d,content.LayoutRect.X);
    }
}
