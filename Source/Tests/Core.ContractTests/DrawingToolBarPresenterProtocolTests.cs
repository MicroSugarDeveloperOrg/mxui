using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingToolBarPresenterProtocolTests
{
    private sealed class ForeignStrip : DrawingStack, IDrawingToolBarPresenter
    {
        private readonly DrawingBorrowedItemsPresentation _items;
        public IDrawingToolBarPresentationContext? Context;
        public int Disposals, Changes;
        public bool FailAttach, FailDetach, FailPresent;
        public Action? Presenting;
        public Action? Detaching;
        public ForeignStrip() : base(DrawingChildRelationship.Visual) { Theme = null; _items = new(this); }
        public bool IsBorrowedChild(IDrawingElement child) => _items.IsBorrowedChild(child);
        public void PresentItems(IReadOnlyList<IDrawingElement> items)
        {
            Presenting?.Invoke();
            if (IsDisposed) return;
            _items.PresentItems(items);
            if (FailPresent && items.Count != 0) throw new InvalidOperationException("present failed");
        }
        public IDisposable Attach(IDrawingToolBarPresentationContext context)
        {
            Context = context; context.Changed += Changed;
            var lease = new Lease(this, context);
            try
            {
                PublishAll();
                if (FailAttach) throw new InvalidOperationException("attach failed");
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }
        public bool PublishAll()
        {
            var context = Context!;
            var visible = context.Items.Where(item => !item.IsDisposed && item.IsVisible).ToArray();
            var overflow = context.CanOverflow ? visible.Where(item => context.GetOverflowMode(item) == DrawingToolBarOverflowMode.Always).ToArray() : [];
            return context.PublishPartition(context.Revision, visible.Where(item => !overflow.Contains(item)).ToArray(), overflow);
        }
        private void Changed(object? sender, EventArgs args) { Changes++; if (!IsDisposed) InvalidateMeasure(); }
        private sealed class Lease(ForeignStrip part, IDrawingToolBarPresentationContext context) : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed) return; _disposed = true; part.Disposals++;
                context.Changed -= part.Changed;
                part.Detaching?.Invoke();
                if (part.FailDetach) throw new InvalidOperationException("detach failed");
            }
        }
        protected override void OnDispose() { try { _items.Dispose(); } finally { base.OnDispose(); } }
    }
    private static DrawingControlTemplate Template(ForeignStrip strip, DrawingButton? button = null,
        DrawingFlyout? popup = null, IDrawingElement? overflow = null)
    {
        if (button is not null) strip.Children.Add(button);
        return new DrawingControlTemplate(_ => strip, context =>
        {
            if (popup is not null) { context.OwnGeneratedElement(popup); strip.LogicalOnlyChildren.Add(popup); }
            if (overflow is not null)
            {
                context.OwnGeneratedElement(overflow);
                if (popup is not null) popup.Content = overflow;
                else strip.LogicalOnlyChildren.Add(overflow);
            }
            context.RegisterName("PART_ItemsPresenter", strip);
            if (button is not null) context.RegisterName("PART_OverflowButton", button);
            if (popup is not null) context.RegisterName("PART_OverflowPopup", popup);
            if (overflow is not null) context.RegisterName("PART_OverflowPresenter", overflow);
        });
    }
    private static DrawingButton Item(double width = 80) => new() { Width = width, Height = 32 };

    [TestMethod]
    public void ForeignInterfacePresenterWorksWithoutInheritingBuiltInsAndNavigatesOwnerItems()
    {
        using var scene = new DrawingScene(); using var bar = new DrawingToolBar { Theme = null };
        using var first = Item(); using var second = Item(); var strip = new ForeignStrip { Orientation = Orientation.Horizontal };
        bar.Items.Add(first); bar.Items.Add(second); bar.Template = Template(strip);
        scene.Children.Add(bar); scene.Arrange(new(0, 0, 400, 200)); bar.Arrange(new(0, 0, 240, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(strip, first.VisualParent); Assert.AreSame(bar, first.LogicalParent);
        Assert.IsTrue(first.Focus()); var key = new KeyEventArgs(Key.Right); scene.OnKeyDown(key);
        Assert.IsTrue(key.Handled); Assert.AreSame(second, scene.FocusedElement);
        bar.Template = null;
        Assert.AreEqual(1, strip.Disposals); Assert.IsNull(first.VisualParent); Assert.IsFalse(first.IsDisposed);
        Assert.IsFalse(strip.Context!.PublishPartition(strip.Context.Revision, [first, second], []));
    }

    [TestMethod]
    public void StaticRequiredAndOptionalInterfaceContractsRejectWrongTypesBeforeRetiringOldTemplate()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var item = Item(); var strip = new ForeignStrip();
        bar.Items.Add(item); bar.Template = Template(strip); var root = bar.TemplateRoot;
        Assert.AreEqual(typeof(IDrawingToolBarPresenter), bar.TemplateParts.Single(part => part.Name == "PART_ItemsPresenter").Type);
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => bar.Template = new DrawingControlTemplate(_ => new DrawingPanel()));
        Assert.AreSame(root, bar.TemplateRoot); Assert.AreEqual(0, strip.Disposals);
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => bar.Template = new DrawingControlTemplate(_ => new DrawingStack(),
            context => context.RegisterName("PART_ItemsPresenter", context.Root)));
        Assert.AreSame(root, bar.TemplateRoot);
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => bar.Template = Template(new ForeignStrip(), overflow: new DrawingStack()));
        Assert.AreSame(root, bar.TemplateRoot); Assert.AreSame(strip, item.VisualParent);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("duplicate")]
    [DataRow("reverse")]
    [DataRow("foreign")]
    [DataRow("hidden")]
    [DataRow("overflow-without-host")]
    public void InvalidCurrentPartitionCannotChangeCommittedMembership(string kind)
    {
        using var bar = new DrawingToolBar { Theme = null };
        using var first = Item(); using var second = Item(); using var extra = Item();
        var strip = new ForeignStrip(); bar.Items.Add(first); bar.Items.Add(second); bar.Template = Template(strip);
        var context = strip.Context!;
        IReadOnlyList<IDrawingElement> inline = kind switch
        {
            "missing" => [first], "duplicate" => [first, first], "reverse" => [second, first],
            "foreign" => [first, second, extra], _ => [first, second]
        };
        if (kind == "hidden") second.IsVisible = false;
        var overflow = kind == "overflow-without-host" ? new IDrawingElement[] { second } : [];
        if (kind == "overflow-without-host") inline = [first];
        Assert.ThrowsExactly<ArgumentException>(() => context.PublishPartition(context.Revision, inline, overflow));
        Assert.AreSame(strip, first.VisualParent); Assert.IsFalse(bar.HasOverflowItems);
    }

    [TestMethod]
    public void SnapshotsAreReadOnlyAndOldRevisionsCannotPublishAfterMembershipOrSettingsChange()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); using var second = Item();
        var strip = new ForeignStrip(); bar.Items.Add(first); bar.Template = Template(strip); var context = strip.Context!;
        var oldItems = context.Items; var revision = context.Revision;
        bar.Items.Add(second); Assert.AreEqual(1, oldItems.Count); Assert.AreEqual(2, context.Items.Count);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<IDrawingElement>)context.Items).Clear());
        Assert.IsFalse(context.PublishPartition(revision, [first], []));
        revision = context.Revision; bar.Spacing = 14;
        Assert.IsFalse(context.PublishPartition(revision, [first, second], []));
        revision = context.Revision; bar.OverflowButtonExtent = 48;
        Assert.IsFalse(context.PublishPartition(revision, [first, second], []));
        revision = context.Revision; first.IsVisible = false;
        Assert.IsFalse(context.PublishPartition(revision, [first, second], []));
        Assert.IsTrue(context.PublishPartition(context.Revision, [second], []));
    }

    [TestMethod]
    public void ForeignOverflowHostUsesSameBorrowedNodesAndPoliciesAreValidated()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); using var second = Item();
        DrawingToolBar.SetOverflowMode(first, DrawingToolBarOverflowMode.Never);
        DrawingToolBar.SetOverflowMode(second, DrawingToolBarOverflowMode.Always);
        var strip = new ForeignStrip(); var overflow = new RenderSampleBorrowedStack();
        var button = Item(32); var popup = new DrawingFlyout();
        bar.Items.Add(first); bar.Items.Add(second); bar.Template = Template(strip, button, popup, overflow);
        scene.Children.Add(bar); scene.Arrange(new(0, 0, 400, 240)); scene.OnLoaded();
        bar.Arrange(new(0, 0, 180, 40)); var context = strip.Context!;
        Assert.IsTrue(bar.HasOverflowItems); Assert.IsNull(second.VisualParent);
        Assert.ThrowsExactly<ArgumentException>(() => context.PublishPartition(context.Revision, [], [first, second]));
        Assert.ThrowsExactly<ArgumentException>(() => context.PublishPartition(context.Revision, [first, second], []));
        bar.IsOverflowOpen = true; Assert.IsTrue(bar.IsOverflowOpen); Assert.AreSame(overflow, second.VisualParent);
        bar.IsOverflowOpen = false; Assert.IsNull(second.VisualParent); Assert.AreSame(bar, second.LogicalParent);
        bar.Template = null; Assert.IsFalse(second.IsDisposed); Assert.IsTrue(button.IsDisposed); Assert.IsTrue(overflow.IsDisposed);
    }

    [TestMethod]
    public void HelperPreservesChromeAndStablePartitionsDoNotMutateVisualCollection()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip(); var chrome = Item(12);
        strip.Children.Add(chrome); bar.Items.Add(first); bar.Template = Template(strip);
        var changes = 0; strip.Children.ContentsChanged += (_, _) => changes++;
        for (var index = 0; index < 30; index++) Assert.IsTrue(strip.PublishAll());
        Assert.AreEqual(0, changes); Assert.IsFalse(strip.IsBorrowedChild(chrome)); Assert.IsTrue(strip.IsBorrowedChild(first));
        bar.Template = null; Assert.IsTrue(chrome.IsDisposed); Assert.IsFalse(first.IsDisposed);
    }

    [TestMethod]
    public void BorrowedBoundaryAlsoWorksWhenItemsAreAlreadyPresentInFactoryTree()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip();
        bar.Items.Add(first); strip.PresentItems([first]); bar.Template = Template(strip);
        bar.Template = null; Assert.IsTrue(strip.IsDisposed); Assert.IsFalse(first.IsDisposed); Assert.IsNull(first.VisualParent);
    }

    [TestMethod]
    public void AttachFailureWithdrawsBorrowedVisualsAndOldSessionCannotContinue()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip { FailAttach = true };
        bar.Items.Add(first); Assert.ThrowsExactly<InvalidOperationException>(() => bar.Template = Template(strip));
        Assert.IsFalse(strip.Context!.IsActive); Assert.AreEqual(1, strip.Disposals);
        Assert.IsNull(first.VisualParent); Assert.IsFalse(first.IsDisposed);
        bar.Template = Template(new ForeignStrip()); Assert.IsTrue(strip.IsDisposed);
    }

    [TestMethod]
    public void LeaseAndCloseFailuresStillWithdrawBothHostsAndDoNotDisposeBorrowedItems()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); using var second = Item();
        DrawingToolBar.SetOverflowMode(second, DrawingToolBarOverflowMode.Always);
        var strip = new ForeignStrip { FailDetach = true }; var overflow = new RenderSampleBorrowedStack();
        var popup = new DrawingFlyout(); bar.Items.Add(first); bar.Items.Add(second); bar.Template = Template(strip, Item(32), popup, overflow);
        scene.Children.Add(bar); scene.Arrange(new(0, 0, 400, 240)); scene.OnLoaded(); bar.Arrange(new(0, 0, 180, 40));
        bar.IsOverflowOpen = true; Assert.IsTrue(popup.IsOpen);
        popup.Closed += (_, _) => throw new InvalidOperationException("close failed");
        Assert.ThrowsExactly<AggregateException>(() => bar.Template = null);
        Assert.AreEqual(1, strip.Disposals); Assert.IsFalse(strip.Context!.IsActive);
        Assert.IsNull(first.VisualParent); Assert.IsNull(second.VisualParent); Assert.IsFalse(second.IsDisposed);
        Assert.IsFalse(bar.HasOverflowItems); Assert.IsNull(bar.TemplateRoot);
    }

    [TestMethod]
    public void DisposeDuringVisualPresentationRevokesSessionAndDisposesReturnedLeaseOnce()
    {
        var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip();
        bar.Items.Add(first);
        first.AncestryChanged += (_, _) => { if (first.VisualParent is not null) bar.Dispose(); };
        bar.Template = Template(strip);
        Assert.IsTrue(bar.IsDisposed); Assert.IsFalse(first.IsDisposed); Assert.IsNull(first.VisualParent);
        Assert.IsFalse(strip.Context!.IsActive); Assert.AreEqual(1, strip.Disposals);
    }

    [TestMethod]
    public void ForeignParentIsNeverStolenAndPresentFailureCanRetryWithoutRetiringItems()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); using var other = new RenderSampleBorrowedStack();
        var strip = new ForeignStrip(); bar.Items.Add(first); bar.Template = Template(strip);
        strip.Children.Remove(first); other.PresentItems([first]);
        Assert.ThrowsExactly<InvalidOperationException>(() => strip.PublishAll()); Assert.AreSame(other, first.VisualParent);
        other.PresentItems([]); strip.FailPresent = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => strip.PublishAll()); Assert.IsNull(first.VisualParent); Assert.IsFalse(first.IsDisposed);
        strip.FailPresent = false; Assert.IsTrue(strip.PublishAll()); Assert.AreSame(strip, first.VisualParent);
    }

    [TestMethod]
    public void PublicationReentryIsRejectedAndRetirementDuringPresentationCannotUpdateNewSession()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip();
        bar.Items.Add(first); bar.Template = Template(strip); var context = strip.Context!;
        strip.Presenting = () => Assert.ThrowsExactly<InvalidOperationException>(() => context.PublishPartition(context.Revision, [first], []));
        Assert.IsTrue(strip.PublishAll());
        strip.Presenting = () => { strip.Presenting = null; bar.Template = Template(new ForeignStrip()); };
        Assert.IsFalse(strip.PublishAll()); Assert.IsFalse(context.IsActive);
        Assert.IsFalse(first.IsDisposed); Assert.AreNotSame(strip, first.VisualParent);
        Assert.IsFalse(context.PublishPartition(context.Revision, [first], []));
    }

    [TestMethod]
    public void ReentrantSessionCleanupDisposesLeaseOnlyOnce()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip();
        bar.Items.Add(first); bar.Template = Template(strip);
        strip.Detaching = () => ((IDisposable)strip.Context!).Dispose();
        bar.Template = null;
        Assert.AreEqual(1, strip.Disposals); Assert.IsNull(first.VisualParent); Assert.IsFalse(first.IsDisposed);
    }

    [TestMethod]
    public void RemovedMembersAreReleasedFromHostBookkeepingAndNavigationBeforeNextMeasure()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); using var second = Item();
        var strip = new ForeignStrip(); bar.Items.Add(first); bar.Items.Add(second); bar.Template = Template(strip);
        bar.Items.Remove(first);
        Assert.IsNull(first.VisualParent); Assert.IsNull(first.LogicalParent); Assert.IsFalse(first.IsDisposed);
        Assert.IsFalse(strip.IsBorrowedChild(first)); Assert.IsFalse(strip.Context!.InlineItems.Contains(first));
        Assert.AreEqual(1, strip.Context.Items.Count); Assert.AreSame(second, strip.Context.InlineItems[0]);
        Assert.IsTrue(strip.PublishAll());
    }

    [TestMethod]
    public void ChangeNotificationFailureStillInvalidatesOtherSubscribersAndRetirementClearsAll()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); var strip = new ForeignStrip();
        bar.Items.Add(first); bar.Template = Template(strip); var context = strip.Context!; var later = 0;
        context.Changed += (_, _) => throw new InvalidOperationException("changed failed");
        context.Changed += (_, _) => later++;
        var revision = context.Revision;
        Assert.ThrowsExactly<InvalidOperationException>(() => bar.Spacing = 17);
        Assert.IsTrue(context.Revision > revision); Assert.AreEqual(1, later); Assert.IsTrue(strip.Changes > 0);
        bar.Template = null; Assert.IsFalse(context.IsActive); Assert.IsNull(first.VisualParent); Assert.IsFalse(first.IsDisposed);
    }

    [TestMethod]
    public void MembershipReentryDuringBorrowedMountCannotReinsertRetiredCommands()
    {
        using var bar = new DrawingToolBar { Theme = null }; using var first = Item(); using var second = Item();
        var strip = new ForeignStrip(); bar.Items.Add(first); bar.Items.Add(second);
        var cleared = false;
        first.AncestryChanged += (_, _) => { if (!cleared && first.VisualParent is not null) { cleared = true; bar.Items.Clear(); } };
        bar.Template = Template(strip);
        Assert.AreEqual(0, bar.Items.Count); Assert.IsNull(first.VisualParent); Assert.IsNull(second.VisualParent);
        Assert.IsFalse(first.IsDisposed); Assert.IsFalse(second.IsDisposed);
        Assert.IsFalse(strip.IsBorrowedChild(first)); Assert.IsFalse(strip.IsBorrowedChild(second));
        Assert.AreEqual(0, strip.Context!.InlineItems.Count);
    }

    [TestMethod]
    public void SharedXamlExampleActuallyUsesForeignInlineAndOverflowImplementations()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); var page = new RenderSampleCommands();
        scene.Children.Add(page); scene.Arrange(new(0, 0, 800, 700)); scene.OnLoaded();
        try
        {
            var bar = page.CustomCommands;
            Assert.IsInstanceOfType<RenderSampleToolBarPresenter>(bar.TemplateNameScope!.Get<IDrawingToolBarPresenter>("PART_ItemsPresenter"));
            Assert.IsInstanceOfType<RenderSampleBorrowedStack>(bar.TemplateNameScope.Get<IDrawingBorrowedItemsPresenter>("PART_OverflowPresenter"));
            Assert.AreEqual(5, bar.Items.Count); bar.Measure(460, 44); bar.Arrange(new(0, 0, 460, 44));
            Assert.IsTrue(bar.HasOverflowItems); Assert.AreEqual(2, bar.OverflowItems.Count);
            ((DrawingButton)bar.Items[1]).OnClick(); StringAssert.Contains(page.Status.Text!, "打开");
            page.AddTool.OnClick(); Assert.AreEqual(6, bar.Items.Count);
            bar.Template = null; Assert.IsTrue(bar.Items.All(item => !item.IsDisposed && item.VisualParent is null));
        }
        finally { page.Dispose(); }
    }
}
