using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingLayoutInheritedReadWorkTests
{
    private sealed class Probe : DrawingElement
    {
        internal int Reads, Passes;
        internal double Before, After;
        internal Action? Mutate;
        protected override BindableObject? GetInheritedParent() { Reads++; return base.GetInheritedParent(); }
        protected override Size MeasureOverride(Size constraint)
        {
            Passes++; var begin=Reads;
            for(var i=0;i<80;i++) Before=FontSize;
            var repeated=Reads-begin;
            Mutate?.Invoke();
            After=FontSize;
            Assert.IsTrue(repeated<=2,"Layout must reuse the same ancestor contribution: "+repeated);
            return new(100,20);
        }
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable=>true;
        public RenderSurfaceInfo Info {get;}=new(new(800,600),800,600,1,1);
        public T? GetFeature<T>() where T:class,IRenderSurfaceFeature=>this as T;
        public IDrawingSession BeginDraw()=>throw new InvalidOperationException("This fixture only lays out.");
    }
    [TestMethod]
    public void FrameworkTreeUpdatesReuseInheritedReadsAndObserveEveryCommittedWrite()
    {
        using var scene = new DrawingScene { FontSize = 12 };
        using var child = new Probe(); scene.Content = child;
        using (DrawingUpdates.Begin(child))
        {
            var before = child.Reads;
            for (var i = 0; i < 80; i++) Assert.AreEqual(12d, child.FontSize);
            Assert.IsTrue(child.Reads - before <= 2, "A synchronous framework tree update must share inherited contributions.");
            scene.FontSize = 18; Assert.AreEqual(18d, child.FontSize);
            child.FontSize = 24; Assert.AreEqual(24d, child.FontSize);
            child.ClearValue(DrawingElement.FontSizeProperty); Assert.AreEqual(18d, child.FontSize);
        }
        Assert.IsNull(BindableInheritedReadScope.Current);
        scene.FontSize = 30; Assert.AreEqual(30d, child.FontSize);
    }
    [TestMethod,DataRow(false),DataRow(true)]
    public void ResizeAndHitPreparationReuseOnlyTheCurrentLayoutPass(bool hit)
    {
        using var scene=new DrawingScene{FontSize=12};
        using var child=new Probe(); scene.Content=child;
        var renderer=scene.CreateRenderer();renderer.Attach(new Surface());
        try
        {
            if(hit){using var noAssertion=new BindableInheritedReadScope().Enter();scene.Measure(800,600);scene.Arrange(new(0,0,800,600));}
            var firstRead=double.NaN;
            child.Mutate=()=>{if(double.IsNaN(firstRead))firstRead=child.Before;scene.FontSize=18;};
            if(hit){child.InvalidateMeasure();scene.HitTest(new(10,10));}
            else renderer.Resize(new(new(800,600),800,600,1,1));
            Assert.AreEqual(12d,firstRead);Assert.AreEqual(18d,child.After);
            Assert.IsNull(BindableInheritedReadScope.Current);
            child.Mutate=null;scene.FontSize=24;
            Assert.AreEqual(24d,child.FontSize);
        }
        finally{renderer.Detach();}
    }
}