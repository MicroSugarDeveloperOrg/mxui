using System.Windows.Forms;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.ContractTests;

// Pure mapping: does not create a control or start a WinForms message loop.
[TestClass]
public class WinFormsPointerModifierTests
{
    [TestMethod]
    [DataRow(Keys.None, ModifierKeys.None)]
    [DataRow(Keys.Control, ModifierKeys.Ctrl)]
    [DataRow(Keys.Shift, ModifierKeys.Shift)]
    [DataRow(Keys.Control | Keys.Shift | Keys.Alt, ModifierKeys.Ctrl | ModifierKeys.Shift | ModifierKeys.Alt)]
    public void PointerInputPreservesCombinedModifiers(Keys keys, ModifierKeys expected) =>
        Assert.AreEqual(expected, WinFormsSurfaceInput.PointerModifiers(keys));
}
