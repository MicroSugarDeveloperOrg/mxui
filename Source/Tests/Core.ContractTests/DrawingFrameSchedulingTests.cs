using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFrameSchedulingTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void FailedRegistrationCancelsAndAllowsExplicitRetry(bool attached, bool cancellationFails)
    {
        var pending = true;
        var nativeAttached = false;
        var cancellations = 0;
        var expected = new InvalidOperationException("registration failed");
        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingFrameScheduling.Register(() =>
            {
                nativeAttached = attached;
                throw expected;
            }, () =>
            {
                pending = false;
                cancellations++;
                if (cancellationFails) throw new ApplicationException("cancel failed");
                nativeAttached = false;
            }));
        Assert.AreSame(expected, error);
        Assert.IsFalse(pending);
        Assert.AreEqual(1, cancellations);
        // Failed cancellation cannot promise that the native request was actually removed.
        Assert.AreEqual(attached && cancellationFails, nativeAttached);
        DrawingFrameScheduling.Register(() => pending = true, () => cancellations++);
        Assert.IsTrue(pending);
        Assert.AreEqual(1, cancellations);
    }
}
