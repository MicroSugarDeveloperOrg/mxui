extern alias MxuiWinUI;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MxuiWinUI::MicroSugar.Mxui.WinUI;

namespace MicroSugar.Mxui.WinUI.Tests;

[TestClass]
public sealed class WindowCloseRequestTests
{
    [TestMethod]
    public void VetoDoesNotCommitAndNextRequestCanClose()
    {
        var request = new WindowCloseRequest();
        var visits = 0;
        var denied = request.Approve(e => { Assert.IsTrue(e.IsCancelable); visits++; e.Cancel = true; }, () => true);
        Assert.AreEqual(0L, denied);
        Assert.IsFalse(request.IsApproved);

        var permitted = request.Approve(e => { Assert.IsTrue(e.IsCancelable); visits++; }, () => true);
        Assert.AreNotEqual(0L, permitted);
        Assert.IsTrue(request.IsApproved);
        Assert.AreEqual(2, visits);
    }

    [TestMethod]
    public void ReentryAndEarlierDispatcherCleanupDoNotConsumeTheCurrentDecision()
    {
        var request = new WindowCloseRequest();
        var first = request.Approve(_ =>
            Assert.AreEqual(0L, request.Approve(_ => Assert.Fail("Reentrant notification"), () => true)), () => true);
        Assert.AreEqual(0L, request.Approve(_ => Assert.Fail("Duplicate notification"), () => true));
        request.Finish(first);
        var current = request.Approve(_ => { }, () => true);
        request.Finish(first);
        Assert.IsTrue(request.IsApproved);
        request.Finish(current);
        Assert.IsFalse(request.IsApproved);
    }

    [TestMethod]
    public void WindowReplacedDuringCallbackNeverApprovesOldRequest()
    {
        var request = new WindowCloseRequest();
        Assert.AreEqual(0L, request.Approve(_ => { }, () => false));
        Assert.IsFalse(request.IsApproved);
        Assert.AreNotEqual(0L, request.Approve(_ => { }, () => true));
    }
}
