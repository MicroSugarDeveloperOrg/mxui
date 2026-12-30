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
}
