using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingStylePresentationUpdateTests
{
    [TestMethod]
    public void PresentationSeesTheSettledCascadeAndCoalescesRequests()
    {
        using var target=new DrawingButton { Theme=null };
        target.Resources["height"]=17d;
        using var lease=new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new(DrawingElement.HeightProperty,new DrawingStyleResourceReference("height"))])]).Attach(target);
        var calls=0;var seen=0d;
        var presentation=new DrawingStylePresentationUpdate(()=>{calls++;seen=target.Height;});
        using(DrawingStyles.BeginUpdate())
        {
            Assert.IsTrue(presentation.Defer());
            target.Resources["height"]=23d;
            Assert.IsTrue(presentation.Defer());
        }
        Assert.AreEqual(1,calls);Assert.AreEqual(23d,seen);
        Assert.IsFalse(presentation.Defer(),"Direct input outside a transaction stays synchronous.");
    }

    [TestMethod]
    public void CancelledPresentationCannotReviveAfterNestedTransactions()
    {
        var calls=0;var presentation=new DrawingStylePresentationUpdate(()=>calls++);
        using(DrawingStyles.BeginUpdate())
        {
            Assert.IsTrue(presentation.Defer());
            using(DrawingStyles.BeginUpdate())
            {
                Assert.IsTrue(presentation.Defer());presentation.Cancel();
            }
        }
        Assert.AreEqual(0,calls);
    }
}
