using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>A subscription renewed for every frame drew every second refresh of a real display.</summary>
[TestClass]
public sealed class WinUIFrameSubscriptionTests
{
    // Like CompositionTarget.Rendering: a running callback works on the handlers present when it began.
    private sealed class Display
    {
        private EventHandler<int>? _handlers;
        internal int Added, Removed; internal readonly List<int> Drawn = new(); internal Action<int>? Drawing; internal bool FailAdd;
        internal int Handlers => _handlers?.GetInvocationList().Length ?? 0;
        internal WinUIFrameSubscription<int> Frames { get; }
        internal Display() => Frames = new(handler => { Added++; _handlers += handler; if (FailAdd) throw new InvalidOperationException("register"); },
            handler => { Removed++; _handlers -= handler; }, stamp => { Drawn.Add(stamp); Drawing?.Invoke(stamp); });
        internal EventHandler<int>? Snapshot => _handlers;
        internal void Refresh(int stamp) => _handlers?.Invoke(this, stamp);
    }
    [TestMethod]
    public void ConsecutiveRequestsDrawEveryRefreshWithOneSubscription()
    {
        var display = new Display(); display.Drawing = stamp => { if (stamp < 5) display.Frames.Request(); };
        display.Frames.Request(); for (var stamp = 1; stamp <= 8; stamp++) display.Refresh(stamp);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, display.Drawn);
        Assert.AreEqual(1, display.Added); Assert.AreEqual(1, display.Removed); Assert.AreEqual(0, display.Handlers, "Nothing may run while idle.");
        display.Frames.Request(); display.Refresh(9); Assert.AreEqual(9, display.Drawn[^1]); Assert.AreEqual(2, display.Added);
    }
    [TestMethod]
    public void OneIdleCallbackEndsTheSubscriptionAndARequestBeforeItKeepsIt()
    {
        var display = new Display(); display.Frames.Request(); display.Refresh(1);
        Assert.IsTrue(display.Frames.IsSubscribed); Assert.IsFalse(display.Frames.IsRequested);
        display.Frames.Request(); display.Refresh(2); Assert.AreEqual(1, display.Added); Assert.AreEqual(2, display.Drawn.Count);
        display.Refresh(3); Assert.IsFalse(display.Frames.IsSubscribed); Assert.AreEqual(2, display.Drawn.Count);
    }
    [TestMethod]
    public void SeveralRequestsBeforeOrDuringACallbackMakeOneFrameEach()
    {
        var display = new Display(); var again = true;
        display.Drawing = _ => { if (!again) return; again = false; display.Frames.Request(); display.Frames.Request(); };
        display.Frames.Request(); display.Frames.Request(); display.Refresh(1); Assert.AreEqual(1, display.Drawn.Count);
        display.Refresh(2); display.Refresh(3); Assert.AreEqual(2, display.Drawn.Count); Assert.AreEqual(1, display.Added);
    }
    [TestMethod]
    public void CancellationAtAnyTimeEndsItAtOnceAndLateCallbacksDrawNothing()
    {
        var display = new Display(); display.Frames.Request(); var late = display.Snapshot!;
        display.Frames.Cancel(); display.Frames.Cancel(); Assert.AreEqual(0, display.Handlers); Assert.AreEqual(1, display.Removed);
        late(display, 1); Assert.AreEqual(0, display.Drawn.Count);
        display.Frames.Request(); late(display, 2); Assert.AreEqual(0, display.Drawn.Count, "A callback of the old subscription must not serve the new request.");
        display.Drawing = _ => { display.Frames.Request(); display.Frames.Cancel(); }; // Hidden or disposed while drawing.
        display.Refresh(3); display.Refresh(4); CollectionAssert.AreEqual(new[] { 3 }, display.Drawn); Assert.AreEqual(0, display.Handlers);
    }
    [TestMethod]
    public void AFailedSubscriptionLeavesNothingBehindAndCanBeRetried()
    {
        var display = new Display { FailAdd = true };
        Assert.ThrowsExactly<InvalidOperationException>(display.Frames.Request);
        Assert.IsFalse(display.Frames.IsRequested || display.Frames.IsSubscribed); Assert.AreEqual(0, display.Handlers);
        display.FailAdd = false; display.Frames.Request(); display.Refresh(1); Assert.AreEqual(1, display.Drawn.Count);
    }
}
