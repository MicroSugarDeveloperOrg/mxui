extern alias MxuiWinUI;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using MxuiWinUI::MicroSugar.Mxui.WinUI;

namespace MicroSugar.Mxui.WinUI.Tests;

[TestClass]
public sealed class TextBoxPasteTests
{
    [TestMethod]
    [DataRow("mix", 3, 0, "mixMIX", 6)]
    [DataRow("ab", 1, 0, "aMIXb", 4)]
    [DataRow("a12b", 1, 2, "aMIXb", 4)]
    [DataRow("amix", 1, 0, "amixmix", 4)]
    public void PasteEndsBeforeTheOriginalSuffix(string before, int start, int length, string after, int end)
        => Assert.AreEqual(end, TextBoxHandler.PasteEnd(before, start, length, after));

    [TestMethod]
    [DataRow("bMIXb")]
    [DataRow("aMIXa")]
    [DataRow("ab")]
    public void UnrelatedChangesDoNotMoveTheCaret(string after)
        => Assert.IsNull(TextBoxHandler.PasteEnd("ab", 1, 0, after));
}
