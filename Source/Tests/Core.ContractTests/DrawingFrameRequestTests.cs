using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFrameRequestTests
{
    [TestMethod]
    public void CanceledCallbackCannotConsumeReplacementRequest()
    {
        var requests = new DrawingFrameRequest();
        var old = requests.Begin();
        requests.Cancel();
        var current = requests.Begin();
        var frames = 0;
        void Deliver(object token)
        {
            if (!requests.IsCurrent(token)) return;
            requests.Cancel();
            frames++;
        }
        Deliver(old);
        Assert.IsTrue(requests.IsCurrent(current));
        Assert.AreEqual(0, frames);
        Deliver(current);
        Deliver(current);
        Assert.AreEqual(1, frames);
    }

    [TestMethod]
    public void StateNotificationReplacementInvalidatesExecutingRequest()
    {
        var requests = new DrawingFrameRequest();
        var executing = requests.Begin();
        Assert.IsTrue(requests.IsCurrent(executing));
        requests.Cancel();
        var replacement = requests.Begin();
        Assert.IsFalse(requests.IsCurrent(executing));
        Assert.IsTrue(requests.IsCurrent(replacement));
        requests.Cancel();
        Assert.IsFalse(requests.IsCurrent(replacement));
    }
}
