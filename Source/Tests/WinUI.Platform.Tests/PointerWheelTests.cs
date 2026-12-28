extern alias MxuiWinUI;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MxuiWinUI::MicroSugar.Mxui.WinUI;

namespace MicroSugar.Mxui.WinUI.Tests;

[TestClass]
public sealed class PointerWheelTests
{
    [TestMethod]
    [DataRow(120, -120d)]
    [DataRow(-120, 120d)]
    public void HorizontalWheelUsesPositiveForLeft(int nativeDelta, double expected)
    {
        var (x, y) = WinUIPointerInput.WheelDeltas(true, nativeDelta);
        Assert.AreEqual<double?>(expected, x);
        Assert.IsNull(y);
    }

    [TestMethod]
    [DataRow(120)]
    [DataRow(-120)]
    public void VerticalWheelUsesPositiveForUp(int nativeDelta)
    {
        var (x, y) = WinUIPointerInput.WheelDeltas(false, nativeDelta);
        Assert.IsNull(x);
        Assert.AreEqual<double?>(nativeDelta, y);
    }
}
