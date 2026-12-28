using MicroSugar.Mxui;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Android.Render.Tests;

[TestClass]
public sealed class AndroidTextEditMenuTests
{
    [TestMethod]
    public void RejectedLongPressMenuPreservesPointerSequence()
    {
        var source = new MenuSource(null);
        var contact = new Contact();

        Assert.IsFalse(AndroidTextEditMenu.TryBegin(source, new Point(20, 40), contact.Cancel, out var menu));
        contact.Release();

        Assert.IsNull(menu);
        CollectionAssert.AreEqual(new[] { PointerPhase.Pressed, PointerPhase.Released }, contact.Phases);
    }

    [TestMethod]
    public void AcceptedLongPressMenuCancelsPointerOnce()
    {
        var offered = new TextEditMenu([TextEditMenuAction.Copy], static _ => Task.FromResult(true));
        var source = new MenuSource(offered);
        var contact = new Contact();

        Assert.IsTrue(AndroidTextEditMenu.TryBegin(source, new Point(20, 40), contact.Cancel, out var menu));
        contact.Release();

        Assert.AreSame(offered, menu);
        CollectionAssert.AreEqual(new[] { PointerPhase.Pressed, PointerPhase.Cancelled }, contact.Phases);
    }

    private sealed class MenuSource(TextEditMenu? offered) : ITextEditMenuSource
    {
        public bool TryGetTextEditMenu(Point point, out TextEditMenu? menu)
        {
            menu = offered;
            return menu is not null;
        }
    }

    private sealed class Contact
    {
        private bool active = true;
        internal List<PointerPhase> Phases { get; } = [PointerPhase.Pressed];
        internal void Release()
        {
            if (!active) return;
            active = false;
            Phases.Add(PointerPhase.Released);
        }
        internal void Cancel()
        {
            active = false;
            Phases.Add(PointerPhase.Cancelled);
        }
    }
}
