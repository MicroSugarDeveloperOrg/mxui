using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawnButtonInteractionTests
{
    [TestMethod]
    public void DragOutAndBackActivatesOnlyOnce()
    {
        var state = new ButtonInteraction();
        Assert.IsTrue(state.Down(1, true));
        state.Move(false); Assert.IsFalse(state.Pressed);
        state.Move(true); Assert.IsTrue(state.Pressed);
        Assert.IsTrue(state.Up(1, true));
        Assert.IsFalse(state.Up(1, true));
    }
    [TestMethod]
    public void ForeignPointerAndOutsideReleaseDoNotActivate()
    {
        var state = new ButtonInteraction();
        Assert.IsFalse(state.Down(1, false));
        Assert.IsTrue(state.Down(1, true));
        Assert.IsFalse(state.Down(2, true));
        Assert.IsFalse(state.Up(2, true));
        Assert.IsTrue(state.Owns(1));
        Assert.IsFalse(state.Up(1, false));
    }
    [TestMethod]
    public void CancelClearsPointerKeyboardAndHover()
    {
        var state = new ButtonInteraction();
        state.Down(1, true); state.Cancel();
        Assert.IsFalse(state.Up(1, true));
        state.KeyDown(Key.Space, false, false); state.Cancel();
        Assert.IsFalse(state.KeyUp(Key.Space));
        Assert.IsFalse(state.Pressed); Assert.IsFalse(state.Hovered);
    }
    [TestMethod]
    public void SpaceActivatesOnReleaseEnterOnFirstPress()
    {
        var state = new ButtonInteraction();
        Assert.IsFalse(state.KeyDown(Key.Space, false, false)); Assert.IsTrue(state.Pressed);
        Assert.IsFalse(state.KeyDown(Key.Space, true, false));
        Assert.IsTrue(state.KeyUp(Key.Space)); Assert.IsFalse(state.KeyUp(Key.Space));
        Assert.IsTrue(state.KeyDown(Key.Return, false, true));
        Assert.IsFalse(state.KeyDown(Key.Return, false, true)); Assert.IsFalse(state.KeyDown(Key.Return, true, true));
        Assert.IsFalse(state.KeyUp(Key.Return));
    }
    [TestMethod]
    public void InputSourcesDoNotDoubleArm()
    {
        var state = new ButtonInteraction();
        state.Down(0, true); Assert.IsFalse(state.KeyDown(Key.Return, false, true));
        Assert.IsTrue(state.Up(0, true));
        state.KeyDown(Key.Space, false, false); Assert.IsFalse(state.Down(0, true));
        Assert.IsTrue(state.KeyUp(Key.Space));
    }
}
