using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingRetiredCascadeWorkTests
{
    [TestMethod]
    public void WithdrawingTheLastSheetCancelsItsPendingEmptyCascade()
    {
        using var target=new DrawingButton { Theme=null };
        target.Resources["width"]=17d;
        using var lease=new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new(DrawingElement.WidthProperty,new DrawingStyleResourceReference("width"))])]).Attach(target);
        var callbacks=0;var thread=Environment.CurrentManagedThreadId;
        using var diagnostics=RenderPerformanceDiagnostics.Subscribe(sample=>{
            if(sample.ThreadId==thread&&sample.Stage=="Styles.Batch.Callback"&&sample.Subject=="DrawingStyleCascade")callbacks++;
        });
        using(DrawingStyles.BeginUpdate())
        {
            target.Resources["width"]=29d;
            lease.Dispose();
        }
        Assert.IsTrue(double.IsNaN(target.Width));
        Assert.AreEqual(0,callbacks,"A retired target with no style sessions has no value work to flush.");
    }

    [TestMethod]
    public void ReentrantReplacementDuringWithdrawalKeepsItsQueuedValueWork()
    {
        using var target=new DrawingButton { Theme=null };
        using var old=new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new(DrawingElement.WidthProperty,17d)])]).Attach(target);
        IDisposable? replacement=null;
        target.PropertyChanged+=(_,args)=>{
            if(args.PropertyName==nameof(DrawingElement.Width)&&double.IsNaN(target.Width)&&replacement is null)
                replacement=new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
                    [new(DrawingElement.HeightProperty,23d)])]).Attach(target);
        };
        using(DrawingStyles.BeginUpdate())old.Dispose();
        using(replacement)
        {
            Assert.IsNotNull(replacement);Assert.IsTrue(double.IsNaN(target.Width));Assert.AreEqual(23d,target.Height);
        }
        Assert.IsTrue(double.IsNaN(target.Height));
    }
}
