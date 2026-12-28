using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.macOS;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MacWindowCloseRequestTests
{
    [TestMethod]
    public void VetoLeavesTheVisibleWindowAttachedToItsOwner()
    {
        var request = new MacWindowCloseRequest();
        var window = new TestWindow(request);
        var owner = window.Owner;
        var closingCount = 0;

        request.Request(args =>
        {
            closingCount++;
            Assert.IsTrue(args.IsCancelable);
            args.Cancel = true;
        }, () => true, window.Close);

        Assert.AreEqual(1, closingCount);
        Assert.IsTrue(window.Visible);
        Assert.AreSame(owner, window.Owner);
        Assert.AreEqual(0, window.ClosedCount);
        Assert.IsFalse(request.IsApproved);
    }

    [TestMethod]
    public void ReentrantCloseAndNativeDelegateShareOneApprovalAndCompletion()
    {
        var request = new MacWindowCloseRequest();
        var window = new TestWindow(request);
        var closingCount = 0;
        void Closing(WindowClosingEventArgs args)
        {
            Assert.IsTrue(args.IsCancelable);
            Assert.AreEqual(1, ++closingCount);
            request.Request(Closing, () => true, window.Close);
            Assert.AreEqual(0L, request.Approve(Closing, () => true));
            Assert.IsTrue(window.Visible);
            Assert.IsNotNull(window.Owner);
        }

        request.Request(Closing, () => true, () =>
        {
            Assert.IsTrue(request.IsApproved);
            window.Close();
            request.Request(Closing, () => true, window.Close);
            Assert.IsFalse(request.Complete());
        });

        Assert.AreEqual(1, closingCount);
        Assert.AreEqual(1, window.ClosedCount);
        Assert.IsFalse(window.Visible);
        Assert.IsNull(window.Owner);
        Assert.IsFalse(request.IsApproved);
    }

    [TestMethod]
    public void StaleConsentCannotAuthorizeAnotherHostOrClearItsRequest()
    {
        var request = new MacWindowCloseRequest();
        var calls = 0;
        var first = request.Approve(_ => calls++, () => true);
        request.Reset();
        var second = request.Approve(_ => calls++, () => true);

        request.Finish(first);
        Assert.AreNotEqual(first, second);
        Assert.IsTrue(request.IsApproved);
        request.Finish(second);
        Assert.IsFalse(request.IsApproved);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public void HostDisconnectedInsideClosingCannotUseItsApproval()
    {
        var request = new MacWindowCloseRequest();
        var window = new TestWindow(request);
        var current = true;

        request.Request(_ =>
        {
            request.Reset();
            current = false;
        }, () => current, window.Close);

        Assert.IsTrue(window.Visible);
        Assert.IsNotNull(window.Owner);
        Assert.AreEqual(0, window.ClosedCount);
    }

    [TestMethod]
    public void ShownAgainWindowCanMakeANewCloseRequest()
    {
        var request = new MacWindowCloseRequest();
        var calls = 0;
        request.Request(_ => calls++, () => true, () => Assert.IsTrue(request.Complete()));
        request.Reopen();
        request.Request(_ => calls++, () => true, () => Assert.IsTrue(request.Complete()));

        Assert.AreEqual(2, calls);
    }

    private sealed class TestWindow(MacWindowCloseRequest request)
    {
        internal object? Owner { get; private set; } = new object();
        internal bool Visible { get; private set; } = true;
        internal int ClosedCount { get; private set; }

        internal void Close()
        {
            Owner = null;
            Visible = false;
            if (request.Complete()) ClosedCount++;
        }
    }
}
