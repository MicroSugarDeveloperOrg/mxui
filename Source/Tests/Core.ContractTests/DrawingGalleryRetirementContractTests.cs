using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingGalleryRetirementContractTests
{
    private sealed class PartOwner : DrawingButton
    {
        public int Removed;
        public bool Fail;
        protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
        {
            Removed++;
            Assert.IsTrue(IsDisposed, "Gallery content must not first lose its live inherited theme.");
            Assert.IsFalse(e.Root.IsDisposed, "The owner, not the gallery walker, retires generated parts.");
            Assert.AreSame(e.Root, e.NameScope.Find("part"));
            base.OnTemplateRemoving(e);
            if (Fail) throw new InvalidOperationException("part cleanup failed");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExplicitDisposalPreservesBorrowedPagesAndControlTemplateHooks(bool failChild)
    {
        using var page = new DrawingUserControl { Theme = null };
        var holder = new DrawingPanel { Theme = null };
        var childPage = new DrawingUserControl { Theme = null };
        var control = new PartOwner { Fail = failChild };
        var peer = new DrawingTextBlock { Theme = null };
        control.Theme = new DrawingControlTheme(typeof(PartOwner),
            template: new DrawingControlTemplate(_ => new DrawingTextBlock { Theme = null },
                context => context.RegisterName("part", context.Root)));
        childPage.Children.Add(control); holder.Children.Add(childPage);
        page.Children.Add(holder); page.Children.Add(peer);
        var part = control.TemplateRoot!; Assert.IsNotNull(part);
        page.Dispose();
        Assert.IsTrue(page.IsDisposed); Assert.IsFalse(holder.IsDisposed); Assert.IsFalse(childPage.IsDisposed);
        Assert.IsFalse(control.IsDisposed); Assert.IsFalse(peer.IsDisposed); Assert.IsFalse(part.IsDisposed);
        Assert.AreEqual(0, control.Removed);
        if (failChild) Assert.ThrowsExactly<InvalidOperationException>(control.Dispose);
        else control.Dispose();
        Assert.IsTrue(control.IsDisposed); Assert.IsTrue(part.IsDisposed);
        Assert.AreEqual(1, control.Removed); Assert.AreEqual(0, page.Children.Count);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }
}
