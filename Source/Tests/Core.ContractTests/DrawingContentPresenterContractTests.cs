using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingContentPresenterContractTests
{
    [TestMethod]
    public void OwnedDataPresentationRetiresOwnerBeforeItsDescendantsAndNeverDetachesALiveRoot()
    {
        var order = new List<string>();
        OwnedPanel? root = null; OwnedLeaf? leaf = null;
        using var presenter = new DrawingContentPresenter { ContentTemplate = new DrawingDataTemplate(_ =>
        {
            root = new OwnedPanel(order); leaf = new OwnedLeaf(order); root.Children.Add(leaf); return root;
        }) };
        var original = root!; var originalLeaf = leaf!;
        var liveRootDetach = 0;
        original.AncestryChanged += (_, _) => { if (!original.IsDisposed && original.VisualParent is null) liveRootDetach++; };
        presenter.ContentTemplate = null;
        Assert.IsTrue(original.IsDisposed && originalLeaf.IsDisposed);
        CollectionAssert.AreEqual(new[] { "owner", "leaf" }, order);
        Assert.AreEqual(0, liveRootDetach, "Generated content must not re-adopt fallback ancestry before disposal.");
        using var borrowed = new DrawingPanel(); presenter.Content = borrowed; presenter.Content = null;
        Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.VisualParent); Assert.IsNull(borrowed.LogicalParent);
    }
    private sealed class OwnedPanel(List<string> order) : DrawingPanel
    { protected override void OnDispose() { order.Add("owner"); base.OnDispose(); } }
    private sealed class OwnedLeaf(List<string> order) : DrawingElement
    { protected override void OnDispose() { order.Add("leaf"); base.OnDispose(); } }

    [TestMethod]
    public void OwnerGeometryDoesNotRefreshFallbackInkButForegroundStillDoes()
    {
        using var control = new DrawingContentControl { Theme = null, Content = "text",
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter { Theme = null },
                context => context.PresentContent((DrawingContentPresenter)context.Root)) };
        var presenter = (DrawingContentPresenter)control.TemplateRoot!;
        var text = (DrawingTextBlock)presenter.PresentedContent!;
        var invalidations = 0; presenter.Invalidated += (_, _) => invalidations++;
        control.Width = 31;
        Assert.AreEqual(0, invalidations, "An owner geometry write has no fallback foreground work.");
        var brush = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Colors.Red);
        control.Foreground = brush;
        Assert.AreSame(brush, text.Foreground);
        Assert.IsGreaterThan(0, invalidations);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ScalarContentUpdatesRetainTextAndReleaseItWhenPresentationKindChanges(bool accessKeys)
    {
        using var presenter = new DrawingContentPresenter { RecognizesAccessKey = accessKeys, Content = "_35%" };
        var text = (DrawingTextBlock)presenter.PresentedContent!;
        presenter.Content = "_36%";
        Assert.AreSame(text, presenter.PresentedContent);
        Assert.IsFalse(text.IsDisposed);
        Assert.AreEqual("_36%", text.Text);
        Assert.AreEqual("_36%", text.DataContext);
        presenter.Content = 37;
        if (accessKeys)
        {
            Assert.IsTrue(text.IsDisposed);
            text = (DrawingTextBlock)presenter.PresentedContent!;
            Assert.IsFalse(text is DrawingAccessText);
        }
        else Assert.AreSame(text, presenter.PresentedContent);
        Assert.AreEqual("37", text.Text);
        presenter.Content = null;
        Assert.IsTrue(text.IsDisposed); Assert.IsNull(presenter.PresentedContent);
        presenter.Content = "next";
        var replacement = presenter.PresentedContent!;
        Assert.AreNotSame(text, replacement);
        presenter.RecognizesAccessKey = !accessKeys;
        Assert.IsTrue(replacement.IsDisposed);
        Assert.AreNotSame(replacement, presenter.PresentedContent);
    }

    [TestMethod]
    public void ContentControlScalarUpdatesRetainItsOwnedPresenterText()
    {
        using var control = new DrawingContentControl { Content = "old", Template = Template() };
        var presenter = (DrawingContentPresenter)((DrawingPanel)control.TemplateRoot!).Children[0];
        var text = (DrawingTextBlock)presenter.PresentedContent!;
        control.Content = "new";
        Assert.AreSame(text, presenter.PresentedContent); Assert.AreEqual("new", text.Text);
        using var borrowed = new DrawingButton(); control.Content = borrowed;
        Assert.IsTrue(text.IsDisposed); Assert.AreSame(borrowed, presenter.PresentedContent);
    }

    private static DrawingControlTemplate Template() => new(_ =>
    {
        var root = new DrawingPanel();
        root.Children.Add(new DrawingContentPresenter());
        return root;
    }, context => context.PresentContent((DrawingContentPresenter)((DrawingPanel)context.Root).Children[0]));

    [TestMethod]
    public void ContentStaysLogicallyOwnedWhilePresenterBorrowsItsVisual()
    {
        using var control = new DrawingContentControl();
        using var first = new DrawingButton();
        control.Content = first;
        Assert.AreSame(control, first.LogicalParent);
        Assert.IsNull(first.VisualParent);
        control.Template = Template();
        var oldPresenter = (DrawingContentPresenter)((DrawingPanel)control.TemplateRoot!).Children[0];
        Assert.AreSame(first, oldPresenter.PresentedContent);
        Assert.AreSame(oldPresenter, first.VisualParent);
        Assert.AreSame(control, first.LogicalParent);

        control.Template = Template();
        var nextPresenter = (DrawingContentPresenter)((DrawingPanel)control.TemplateRoot!).Children[0];
        Assert.IsTrue(oldPresenter.IsDisposed);
        Assert.IsFalse(first.IsDisposed);
        Assert.AreSame(nextPresenter, first.VisualParent);
        Assert.AreSame(control, first.LogicalParent);

        using var second = new DrawingButton();
        control.Content = second;
        Assert.IsFalse(first.IsDisposed);
        Assert.IsNull(first.VisualParent);
        Assert.IsNull(first.LogicalParent);
        Assert.AreSame(second, nextPresenter.PresentedContent);
        Assert.AreSame(control, second.LogicalParent);
        control.Content = null;
        Assert.IsFalse(second.IsDisposed);
        Assert.IsNull(second.VisualParent);
        Assert.IsNull(second.LogicalParent);
    }

    [TestMethod]
    public void DisposingControlDoesNotDisposeBorrowedContent()
    {
        var control = new DrawingContentControl();
        var content = new DrawingButton();
        control.Content = content;
        control.Template = Template();
        control.Dispose();
        Assert.IsFalse(content.IsDisposed);
        Assert.IsNull(content.VisualParent);
        Assert.IsNull(content.LogicalParent);
        content.Dispose();
    }

    [TestMethod]
    public void FailedReplacementKeepsOldPresenterAndBorrowedContent()
    {
        using var control = new DrawingContentControl();
        using var content = new DrawingButton();
        control.Content = content;
        control.Template = Template();
        var oldPresenter = content.VisualParent;
        DrawingContentPresenter? attempted = null;
        var broken = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingPanel();
            attempted = new DrawingContentPresenter();
            root.Children.Add(attempted);
            return root;
        }, context =>
        {
            context.PresentContent(attempted!);
            throw new InvalidOperationException("initializer failed");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = broken);
        Assert.IsTrue(attempted!.IsDisposed);
        Assert.AreSame(oldPresenter, content.VisualParent);
        Assert.AreSame(control, content.LogicalParent);
        Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public void DisposedContentIsReleasedFromEffectiveContentAndPresenter()
    {
        using var control = new DrawingContentControl();
        var content = new DrawingButton();
        control.Content = content;
        control.Template = Template();
        var presenter = (DrawingContentPresenter)((DrawingPanel)control.TemplateRoot!).Children[0];
        content.Dispose();
        Assert.IsNull(control.Content);
        Assert.IsNull(presenter.PresentedContent);
        Assert.IsNull(content.LogicalParent);
        Assert.IsNull(content.VisualParent);
    }

    [TestMethod]
    public void PresentedContentParticipatesInLayoutAndHitTesting()
    {
        using var scene = new DrawingScene();
        using var control = new DrawingContentControl();
        using var content = new DrawingButton();
        control.Content = content;
        control.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(),
            context => context.PresentContent((DrawingContentPresenter)context.Root));
        scene.Children.Add(control);
        scene.Arrange(new Rect(0, 0, 120, 80));
        control.Arrange(new Rect(0, 0, 120, 80));
        Assert.AreSame(content, scene.HitTest(new Point(10, 10)));
    }
}
