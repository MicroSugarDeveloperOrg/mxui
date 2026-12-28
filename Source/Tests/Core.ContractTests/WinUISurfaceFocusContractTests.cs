using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class WinUISurfaceFocusContractTests
{
    [TestMethod]
    public void PopupEditorNativeFocusGainCancelsItsPairedLossEvenWithStaleSnapshot()
    {
        var state = new WinUISurfaceFocusState(); var correlation = Guid.NewGuid();
        var ticket = state.Lost(correlation);
        Assert.IsTrue(state.IsPending(ticket));
        Assert.AreEqual(WinUISurfaceFocusDecision.Keep, state.Got(correlation, inside: true));
        Assert.IsFalse(state.IsPending(ticket), "The queued snapshot must not close the popup after its editor obtained focus.");
    }
    [TestMethod]
    public void SpinnerToProxyAndRapidFocusMovesInvalidateOldNativeLossCallbacks()
    {
        var state = new WinUISurfaceFocusState();
        var first = state.Lost(Guid.NewGuid());
        var nextCorrelation = Guid.NewGuid(); var next = state.Lost(nextCorrelation);
        Assert.IsFalse(state.IsPending(first)); Assert.IsTrue(state.IsPending(next));
        state.Got(Guid.NewGuid(), inside: true);
        Assert.IsFalse(state.IsPending(next));
        var disposeTicket = state.Lost(Guid.NewGuid()); state.Reset(); Assert.IsFalse(state.IsPending(disposeTicket));
    }
    [TestMethod]
    public void OnlyMatchingExternalNativeGainConfirmsLossAndUnmatchedLossCanRecover()
    {
        var state = new WinUISurfaceFocusState(); var correlation = Guid.NewGuid(); var ticket = state.Lost(correlation);
        Assert.AreEqual(WinUISurfaceFocusDecision.Keep, state.Got(Guid.NewGuid(), inside: false));
        Assert.IsTrue(state.IsPending(ticket), "Focus in another window/surface does not complete this transition.");
        Assert.AreEqual(WinUISurfaceFocusDecision.VerifyLoss, state.Got(correlation, inside: false));
        Assert.IsFalse(state.IsPending(ticket));
        var unmatched = state.Lost(Guid.NewGuid()); Assert.IsTrue(state.IsPending(unmatched));
    }
    [TestMethod]
    public void LateNativeEventsFromAnOlderMoveCannotDismissANewlyOpenedPopup()
    {
        var state = new WinUISurfaceFocusState(); var oldMove = Guid.NewGuid(); var editorMove = Guid.NewGuid();
        state.Changing(oldMove); var oldLoss = state.Lost(oldMove);
        state.Changing(editorMove);
        Assert.IsFalse(state.IsPending(oldLoss));
        Assert.IsFalse(state.IsCurrent(oldMove));
        Assert.AreEqual(-1, state.Lost(oldMove));
        Assert.AreEqual(WinUISurfaceFocusDecision.Defer, state.Got(oldMove, inside: false));
        var editorLoss = state.Lost(editorMove);
        Assert.AreEqual(WinUISurfaceFocusDecision.Keep, state.Got(editorMove, inside: true));
        Assert.IsFalse(state.IsPending(editorLoss));
        var islandLoss = state.Lost(Guid.Empty); Assert.IsTrue(state.IsPending(islandLoss));
    }
    [TestMethod]
    public void EditorToSpinnerTransferKeepsLogicalFocusWithOrWithoutNativeEventGap()
    {
        Assert.AreEqual(WinUISurfaceFocusDecision.Defer,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Surface, true, true, false));
        Assert.AreEqual(WinUISurfaceFocusDecision.Defer,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.None, false, true, false));
        Assert.AreEqual(WinUISurfaceFocusDecision.Keep,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Surface, false, false, true));
        Assert.AreEqual(WinUISurfaceFocusDecision.Keep,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.None, true, false, true));
    }

    [TestMethod]
    public void ExternalNativeFocusWinsOverPendingTransferAndStaleFocusState()
    {
        Assert.AreEqual(WinUISurfaceFocusDecision.VerifyLoss,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Outside, true, true, false));
        Assert.AreEqual(WinUISurfaceFocusDecision.VerifyLoss,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Outside, false, false, true));
    }

    [TestMethod]
    public void FailedTransferAndPointerReleaseGapAreCheckedOnceAfterSettling()
    {
        Assert.AreEqual(WinUISurfaceFocusDecision.Defer,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.None, false, false, false));
        Assert.AreEqual(WinUISurfaceFocusDecision.VerifyLoss,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.None, false, true, true));
        Assert.AreEqual(WinUISurfaceFocusDecision.Defer,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Unknown, false, true, false));
        Assert.AreEqual(WinUISurfaceFocusDecision.VerifyLoss,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Unknown, false, true, true));
        Assert.AreEqual(WinUISurfaceFocusDecision.VerifyLoss,
            WinUISurfaceFocusPolicy.Evaluate(WinUISurfaceFocusLocation.Unknown, false, false, false));
    }
}
