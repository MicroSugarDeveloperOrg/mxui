extern alias WinUIBridge;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using InputBridge = WinUIBridge::MicroSugar.Mxui.WinUI.Rendering.WinUISurfaceInput;

[TestClass]
public sealed class WinUIImeTests
{
    [TestMethod]
    [DataRow(246d, 0d)]
    [DataRow(520d, 292d)]
    [DataRow(42d, 292d)]
    public void ProxyCaretTracksDrawingCaretEvenAfterScrolling(double drawn, double nativeOffset)
    {
        Assert.AreEqual(drawn, InputBridge.ProxyLeft(drawn, nativeOffset) + nativeOffset);
    }

    [TestMethod]
    public void CompositionFollowsScrolledLineWithoutLosingNativeOffset()
    {
        var top = InputBridge.CompositionTop(315.5, 320.75, 276.75);
        Assert.AreEqual(271.5, top);
        Assert.AreEqual(top, InputBridge.CompositionTop(top, 276.75, 276.75));
        Assert.AreEqual(315.5, InputBridge.CompositionTop(top, 276.75, 320.75));
        Assert.AreEqual(-5.25, InputBridge.CompositionTop(top, 276.75, 0));
    }
}
