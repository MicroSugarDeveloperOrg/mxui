using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class GtkSequentialKeyTests
{
    [TestMethod]
    [DataRow(0xFF09u)]
    [DataRow(0xFE20u)]
    [DataRow(0xFF89u)]
    public void OrdinaryReverseAndKeypadTabShareSequentialNavigation(uint keyval)
        => Assert.AreEqual(Key.Tab, Gtk4KeyMap.ToKey(keyval));
}
