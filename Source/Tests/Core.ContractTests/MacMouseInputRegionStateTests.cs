using System.Diagnostics;
using MicroSugar.Mxui.macOS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MacMouseInputRegionStateTests
{
    [TestMethod]
    public void PollingOrForeignDownCannotAdoptAHeldButton()
    {
        var state = new MacMouseInputRegionState();
        Assert.IsFalse(state.Accepts(1, true));
        state.Down(0, targetsThisWindow: false);
        Assert.IsFalse(state.Accepts(1, true)); Assert.IsFalse(state.HasOwnedButtons);
        Assert.IsTrue(state.Accepts(0, true)); Assert.IsFalse(state.Accepts(0, false));
    }
    [TestMethod]
    public void OwnedDownSurvivesGeometryReplacementAndLeavingTheWindowUntilItsUp()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true);
        for (var i = 0; i < 100; i++) Assert.IsTrue(state.Accepts(1, geometryAccepts: i % 2 == 0));
        state.Up(0); Assert.IsFalse(state.Accepts(0, false)); Assert.IsFalse(state.HasOwnedButtons);
    }
    [TestMethod]
    public void ChordReleasesOnlyTheMatchingOwnedButton()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true); state.Down(2, true);
        Assert.IsTrue(state.Accepts(5, false)); state.Up(0);
        Assert.IsTrue(state.Accepts(4, false)); state.Up(2);
        Assert.IsFalse(state.Accepts(0, false));
    }
    [TestMethod]
    public void ReleasingOurButtonWhileAForeignButtonRemainsDoesNotExtendOwnership()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true); state.Down(1, false);
        Assert.IsTrue(state.Accepts(3, false)); state.Up(0);
        Assert.IsFalse(state.Accepts(2, true)); Assert.IsFalse(state.HasOwnedButtons);
    }
    [TestMethod]
    public void MissingUpIsReconciledWithoutCreatingANewOwner()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true); state.Down(1, true);
        Assert.IsTrue(state.Accepts(2, false));
        Assert.IsFalse(state.Accepts(4, true)); Assert.IsFalse(state.HasOwnedButtons);
    }
    [TestMethod]
    public void CancelForHideDeactivateOrExplicitTransparencyRequiresAnotherOriginalDown()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true);
        state.Cancel(); Assert.IsFalse(state.Accepts(1, true));
        state.Down(0, true); Assert.IsTrue(state.Accepts(1, false));
    }
    [TestMethod]
    public void SeparateWindowsNeverOwnTheSameObservedDown()
    {
        var first = new MacMouseInputRegionState(); var second = new MacMouseInputRegionState();
        first.Down(1, true); second.Down(1, false);
        Assert.IsTrue(first.Accepts(2, false)); Assert.IsFalse(second.Accepts(2, true));
        first.Up(1); second.Up(1);
        first.Down(0, false); second.Down(0, true);
        Assert.IsFalse(first.Accepts(1, true)); Assert.IsTrue(second.Accepts(1, false));
    }
    [TestMethod]
    public void OtherAndInvalidButtonNumbersDoNotAliasTheLeftButton()
    {
        var state = new MacMouseInputRegionState(); state.Down(63, true);
        Assert.IsTrue(state.Accepts(1UL << 63, false));
        state.Up(64); state.Up(-1); Assert.IsTrue(state.HasOwnedButtons);
        state.Up(63); state.Down(64, true); state.Down(-1, true);
        Assert.IsFalse(state.Accepts(1, true));
    }
    [TestMethod]
    public void ANewForeignDownClearsOnlyTheOldSequenceForThatButton()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true); state.Down(1, true);
        state.Down(0, false); Assert.IsTrue(state.Accepts(3, false));
        state.Up(1); Assert.IsFalse(state.Accepts(1, true));
    }
    [TestMethod]
    public void StoppedMonitorCannotApplyALateCallbackToANewSequence()
    {
        var state = new MacMouseInputRegionState(); var old = state.BeginMonitoring();
        state.Down(0, true); state.EndMonitoring();
        Assert.IsFalse(state.HasOwnedButtons); Assert.IsFalse(state.IsCurrentMonitor(old));
        var current = state.BeginMonitoring(); state.Down(1, true);
        if (state.IsCurrentMonitor(old)) state.Up(1);
        Assert.IsTrue(state.Accepts(2, false)); Assert.IsTrue(state.IsCurrentMonitor(current));
        state.Cancel(); Assert.IsTrue(state.IsCurrentMonitor(current), "Deactivation cancels buttons without removing the live monitor.");
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void MousePolicyPollingIsAllocationFreeAndBounded()
    {
        var state = new MacMouseInputRegionState(); state.Down(0, true);
        for (var i = 0; i < 1000; i++) state.Accepts(1, false);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < 1_000_000; i++) if (!state.Accepts(1, false)) Assert.Fail("Lost original down.");
        var elapsed = Stopwatch.GetElapsedTime(start);
        Assert.AreEqual(bytes, GC.GetAllocatedBytesForCurrentThread());
        Assert.IsTrue(elapsed < TimeSpan.FromSeconds(1), $"Mouse-policy microbenchmark: {elapsed}.");
        // This is managed policy cost, not a native event-routing/viewport benchmark.
    }
}
