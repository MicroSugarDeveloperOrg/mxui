using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AndroidPointerButtonTests
{
    [TestMethod]
    [DataRow(MouseButton.Left)] [DataRow(MouseButton.Right)] [DataRow(MouseButton.Middle)]
    [DataRow(MouseButton.X1)] [DataRow(MouseButton.X2)]
    public void MouseUpReportsTheChangedButtonAfterAndroidClearsItsHeldState(MouseButton button)
    {
        var state = new AndroidPointerButtonState();
        Assert.AreEqual(button, state.Observe(PointerPhase.Pressed, 0, button));
        Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Moved, 0, button));
        Assert.AreEqual(button, state.Observe(PointerPhase.Released, 0, MouseButton.None));
        Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Released, 0, MouseButton.None));
    }

    [TestMethod]
    public void ReleaseIsNotMistakenForAnotherButtonThatRemainsHeld()
    {
        var state = new AndroidPointerButtonState();
        state.Observe(PointerPhase.Pressed, 4, MouseButton.Left);
        Assert.AreEqual(MouseButton.Left, state.Observe(PointerPhase.Released, 4, MouseButton.Right));
        state.Observe(PointerPhase.Pressed, 4, MouseButton.Right);
        Assert.AreEqual(MouseButton.Right, state.Observe(PointerPhase.Released, 4, MouseButton.Left));
    }

    [TestMethod]
    public void AnotherPointerCannotConsumeTheActivePointersReleaseButton()
    {
        var state = new AndroidPointerButtonState();
        state.Observe(PointerPhase.Pressed, 7, MouseButton.Right);
        Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Released, 8, MouseButton.None));
        Assert.AreEqual(MouseButton.Right, state.Observe(PointerPhase.Released, 7, MouseButton.None));
    }

    [TestMethod]
    public void PressAndCancellationByAnotherPointerPreserveTheMatchingReleaseButton()
    {
        var state = new AndroidPointerButtonState();
        state.Observe(PointerPhase.Pressed, 7, MouseButton.Right);
        state.Observe(PointerPhase.Pressed, 9, MouseButton.None);
        state.Observe(PointerPhase.Cancelled, 9, MouseButton.None);

        Assert.AreEqual(MouseButton.Right, state.Observe(PointerPhase.Released, 7, MouseButton.None));
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void CancellationAndBindingTeardownWithdrawTheRetainedButton(bool cancel)
    {
        var state = new AndroidPointerButtonState(); state.Observe(PointerPhase.Pressed, 2, MouseButton.Left);
        if (cancel) Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Cancelled, 2, MouseButton.None));
        else state.Reset();
        Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Released, 2, MouseButton.None));
        state.Observe(PointerPhase.Pressed, 2, MouseButton.Right);
        Assert.AreEqual(MouseButton.Right, state.Observe(PointerPhase.Released, 2, MouseButton.None));
    }

    [TestMethod]
    public void ContactWithoutAnObservedMouseButtonDoesNotInventAPrimaryButton()
    {
        var state = new AndroidPointerButtonState();
        Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Pressed, 1, MouseButton.None));
        Assert.AreEqual(MouseButton.None, state.Observe(PointerPhase.Released, 1, MouseButton.None));
    }
}
