using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCanvasTests
{
    [TestMethod]
    public void PositionedChildrenDoNotEnlargeDesiredSizeAndCanOverflow()
    {
        using var canvas=new DrawingCanvas();using var child=new DrawingBorder{Width=2000,Height=1000};
        DrawingCanvas.SetLeft(child,500);DrawingCanvas.SetTop(child,-20);canvas.Children.Add(child);canvas.Measure(200,100);
        Assert.AreEqual(Size.Zero,canvas.DesiredSize);Assert.AreEqual(new Size(2000,1000),child.DesiredSize);canvas.Arrange(new(0,0,200,100));
        Assert.AreEqual(new Rect(500,-20,2000,1000),child.LayoutRect);canvas.Arrange(new(0,0,50,40));Assert.AreEqual(50d,canvas.LayoutRect.Width);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(()=>DrawingCanvas.SetLeft(child,double.PositiveInfinity));
    }
    [TestMethod,DataRow(DrawingFlowDirection.LeftToRight),DataRow(DrawingFlowDirection.RightToLeft)]
    public void AnchorsArePhysicalLeadingEdgesWinAndNaNRestoresTrailingEdge(DrawingFlowDirection flow)
    {
        using var canvas=new DrawingCanvas{FlowDirection=flow};using var child=new DrawingBorder{Width=40,Height=20};canvas.Children.Add(child);
        DrawingCanvas.SetRight(child,10);DrawingCanvas.SetBottom(child,5);canvas.Measure(200,100);canvas.Arrange(new(0,0,200,100));Assert.AreEqual(new Rect(150,75,40,20),child.LayoutRect);
        DrawingCanvas.SetLeft(child,-5);DrawingCanvas.SetTop(child,12);canvas.Arrange(new(0,0,200,100));Assert.AreEqual(new Rect(-5,12,40,20),child.LayoutRect);
        DrawingCanvas.SetLeft(child,double.NaN);DrawingCanvas.SetTop(child,double.NaN);canvas.Arrange(new(0,0,300,180));Assert.AreEqual(new Rect(250,155,40,20),child.LayoutRect);
    }
    [TestMethod]
    public void MarginVisibilityMutationAndBorrowedOwnershipFollowOrdinaryDrawingTree()
    {
        using var canvas=new DrawingCanvas();using var child=new DrawingBorder{Width=40,Height=20,Margin=new Thickness(3,4,5,6)};DrawingCanvas.SetLeft(child,10);DrawingCanvas.SetTop(child,20);canvas.Children.Add(child);
        canvas.Measure(200,100);canvas.Arrange(new(0,0,200,100));Assert.AreEqual(new Rect(13,24,40,20),child.LayoutRect);
        child.IsVisible=false;child.Width=60;child.IsVisible=true;canvas.Measure(200,100);canvas.Arrange(new(0,0,200,100));Assert.AreEqual(60d,child.LayoutRect.Width);
        canvas.Children.Remove(child);Assert.IsNull(child.VisualParent);canvas.Children.Add(child);canvas.Dispose();Assert.IsFalse(child.IsDisposed);Assert.IsNull(child.VisualParent);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void RepositioningFiveHundredChildrenMeetsLayoutBudget()
    {
        using var canvas=new DrawingCanvas();var children=Enumerable.Range(0,500).Select(i=>new DrawingBorder{Width=10,Height=10}).ToArray();
        try
        {
            foreach(var child in children)canvas.Children.Add(child);canvas.Measure(800,500);canvas.Arrange(new(0,0,800,500));
            var times=new List<double>();var watch=new Stopwatch();for(var frame=0;frame<20;frame++){watch.Restart();for(var i=0;i<children.Length;i++){DrawingCanvas.SetLeft(children[i],i%50*12+frame);DrawingCanvas.SetTop(children[i],i/50*12);}canvas.Arrange(new(0,0,800,500));watch.Stop();if(frame>=4)times.Add(watch.Elapsed.TotalMilliseconds);}
            var median=times.OrderBy(value=>value).ElementAt(times.Count/2);Console.WriteLine($"Canvas 500 positioned children layout_ms={median:F3}");Assert.IsTrue(median<33.3);
        }
        finally{foreach(var child in children)child.Dispose();}
    }
}
