using MicroSugar.Mxui.DrawControls;
using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleHostContractTests
{
    [TestMethod]
    public void NestedTemplateSelectorObservesEachOwnerAndRetiresWithItsScope()
    {
        using var nested = new DrawingButton { Theme = null,
            Template = new DrawingControlTemplate(_ => new DrawingTextBlock()) };
        using var owner = new DrawingContentControl { Theme = null,
            Template = new DrawingControlTemplate(_ => nested) };
        var text = (DrawingTextBlock)nested.TemplateRoot!;
        var original = text.FontSize;
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>().TemplateOf(
                DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForClass("current"))
                    .TemplateOf(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForClass("active")))),
                [new DrawingStyleSetter(DrawingTextBlock.FontSizeProperty, 27d)])]);
        using var host = sheet.AttachScope(owner);
        nested.StyleClasses.Add("current"); Assert.AreEqual(original, text.FontSize);
        owner.StyleClasses.Add("active"); Assert.AreEqual(27d, text.FontSize);
        owner.StyleClasses.Remove("active"); Assert.AreEqual(original, text.FontSize);
        owner.StyleClasses.Add("active"); Assert.AreEqual(27d, text.FontSize);
        nested.StyleClasses.Remove("current"); Assert.AreEqual(original, text.FontSize);
        nested.StyleClasses.Add("current"); Assert.AreEqual(27d, text.FontSize);
        host.Dispose(); Assert.AreEqual(original, text.FontSize);
        owner.StyleClasses.Remove("active"); owner.StyleClasses.Add("active");
        Assert.AreEqual(original, text.FontSize);
    }

    [TestMethod]
    public void HostStopsAllRetiringObserversBeforeWithdrawingAncestorSetters()
    {
        using var root = new DrawingPanel { Theme = null };
        using var child = new MatchCountingButton { Theme = null };
        root.Children.Add(child);
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Scope,
                [new DrawingStyleSetter(DrawingControl.StyleIdProperty, "active")]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>()
                .DescendantOf(DrawingStyleSelector.ForId("active")),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]);
        using var host = sheet.AttachScope(root);
        Assert.AreEqual(31d, child.Width);
        child.MatchReads = 0;
        host.Dispose();
        Assert.AreEqual(0, child.MatchReads, "A retiring ancestor must not rematch retiring descendants.");
        Assert.IsNull(root.StyleId);
        Assert.IsTrue(double.IsNaN(child.Width));
    }

    [TestMethod]
    public void CapturedAncestryCallbackCannotResubscribeDisposedSessionToLiveAncestor()
    {
        using var root = new DrawingPanel { Theme = null };
        var retired = RetireCapturedSession(root);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(retired.IsAlive, "A callback captured before disposal must not restore ancestor subscriptions.");
        GC.KeepAlive(root);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RetireCapturedSession(DrawingPanel root)
    {
        var child = new DrawingButton { Theme = null };
        root.Children.Add(child);
        IDisposable? lease = null;
        child.AncestryChanged += (_, _) => lease!.Dispose();
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>()
                .DescendantOf(DrawingStyleSelector.ForType<DrawingPanel>()),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]);
        lease = sheet.Attach(child);
        child.OnAncestryChanged();
        root.Children.Remove(child);
        child.Dispose();
        return new WeakReference(child);
    }

    private sealed class MatchCountingButton : DrawingButton, IStyleable
    {
        public int MatchReads;
        Type IStyleable.StyleKey { get { MatchReads++; return typeof(DrawingButton); } }
    }

    [TestMethod]
    public void AncestryWalkMatchesDescendantOnceRatherThanOncePerAncestor()
    {
        using var root = new DrawingPanel { Theme = null }; root.StyleClasses.Add("marked");
        var parent = root;
        for (var depth = 0; depth < 10; depth++)
        {
            var child = new DrawingPanel { Theme = null }; parent.Children.Add(child); parent = child;
        }
        using var button = new MatchCountingButton { Theme = null }; parent.Children.Add(button);
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>()
                .DescendantOf(DrawingStyleSelector.ForClass("marked")),
                [new DrawingStyleSetter(DrawingButton.ContentProperty, "styled")])]);
        using var styles = sheet.AttachScope(root);
        Assert.AreEqual("styled", button.Content);
        var notifications = 0; button.StyleChanged += (_, _) => notifications++;
        button.MatchReads = 0;
        root.OnAncestryChanged();
        Assert.AreEqual(1, notifications, "Public ancestry style notifications are preserved.");
        Assert.AreEqual(1, button.MatchReads, "Each target already receives its own ancestry notification.");
        root.StyleClasses.Remove("marked"); Assert.IsNull(button.Content);
        root.StyleClasses.Add("marked"); Assert.AreEqual("styled", button.Content);
    }

    [TestMethod]
    public void TemplateScopeDiscoversLaterOwnedPartsInsideBorrowedContentButNotNestedTemplates()
    {
        using var borrowed = new DrawingPanel();
        using var nested = new DrawingButton { Theme = null, Template = new DrawingControlTemplate(_ => new DrawingTextBlock()) };
        borrowed.Children.Add(nested);
        DrawingTemplateContext? context = null;
        using var owner = new DrawingContentControl { Theme = null, Content = borrowed,
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), c =>
            { context = c; c.PresentContent((DrawingContentPresenter)c.Root); }) };
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>().TemplateOf(DrawingStyleSelector.Scope),
                [new DrawingStyleSetter(DrawingTextBlock.FontSizeProperty, 27d)])]);
        using var styles = sheet.AttachScope(owner);
        var nestedText = (DrawingTextBlock)nested.TemplateRoot!;
        Assert.AreNotEqual(27d, nestedText.FontSize);
        var later = new DrawingTextBlock();
        context!.OwnGeneratedElement(later);
        borrowed.Children.Add(later);
        Assert.AreEqual(27d, later.FontSize);
        Assert.AreNotEqual(27d, nestedText.FontSize);
        borrowed.Children.Remove(later);
        Assert.AreNotEqual(27d, later.FontSize);
    }

    private sealed class NotifyingContainer : DrawingControl, IDrawingContainer
    {
        public CustomChildren Children { get; }
        IDrawingElementCollection IDrawingContainer.Children => Children;
        public NotifyingContainer() => Children = new CustomChildren(this);
    }

    private sealed class CustomChildren : Collection<IDrawingElement>, IDrawingElementCollection, IDrawingCollectionChangeNotifier
    {
        private readonly NotifyingContainer _owner;
        public event EventHandler? ContentsChanged;
        internal bool HasSubscribers => ContentsChanged is not null;
        public CustomChildren(NotifyingContainer owner) => _owner = owner;
        protected override void InsertItem(int index, IDrawingElement item)
        {
            if (item.VisualParent is not null || item.LogicalParent is not null)
                throw new InvalidOperationException("Child already has a parent.");
            DrawingTree.AttachVisual(item, _owner);
            DrawingTree.AttachLogical(item, _owner);
            base.InsertItem(index, item);
            item.OnAncestryChanged();
            ContentsChanged?.Invoke(this, EventArgs.Empty);
        }
        protected override void RemoveItem(int index)
        {
            var item = this[index];
            base.RemoveItem(index);
            DrawingTree.DetachVisual(item, _owner);
            DrawingTree.DetachLogical(item, _owner);
            item.OnAncestryChanged();
            ContentsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static DrawingStyleSheet Sheet() => new(new[]
    {
        new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
            new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "styled") })
    });

    private sealed class CountingPanel : DrawingPanel
    {
        public int LogicalReads;
        public override IReadOnlyList<IDrawingElement> LogicalChildren
        { get { LogicalReads++; return base.LogicalChildren; } }
    }
    [TestMethod]
    public void DetachedCollectionsNoLongerTriggerScopeWork()
    {
        using var root = new DrawingPanel();
        using var stable = new CountingPanel();
        using var branch = new DrawingPanel();
        using var custom = new NotifyingContainer();
        using var visual = new DrawingButton();
        using var logical = new DrawingButton();
        using var other = new DrawingButton();
        root.Children.Add(stable);
        root.Children.Add(branch);
        using var scope = Sheet().AttachScope(root);

        root.Children.Remove(branch);
        var reads = stable.LogicalReads;
        branch.Children.Add(visual);
        branch.LogicalOnlyChildren.Add(logical);
        Assert.AreEqual(reads, stable.LogicalReads);
        Assert.IsNull(visual.Content);
        Assert.IsNull(logical.Content);

        root.Children.Add(branch);
        Assert.AreEqual("styled", visual.Content);
        Assert.AreEqual("styled", logical.Content);
        using (DrawingStyles.BeginUpdate())
        {
            root.Children.Remove(branch);
            branch.Dispose();
        }
        Assert.IsNull(visual.Content);
        Assert.IsNull(logical.Content);

        root.Children.Add(custom);
        Assert.IsTrue(custom.Children.HasSubscribers);
        root.Children.Remove(custom);
        Assert.IsFalse(custom.Children.HasSubscribers);
        reads = stable.LogicalReads;
        custom.Children.Add(other);
        Assert.AreEqual(reads, stable.LogicalReads);
        Assert.IsNull(other.Content);
        custom.Children.Remove(other);
    }

    [TestMethod]
    public void AppendingAndRemovingBranchesNeverRevisitsUnrelatedMembership()
    {
        using var scene = new DrawingScene();
        using var stable = new CountingPanel(); using var changing = new DrawingPanel();
        scene.Children.Add(stable); scene.Children.Add(changing);
        using var first = new DrawingButton(); stable.Children.Add(first);
        using var scope = Sheet().AttachScope(scene);
        var reads = stable.LogicalReads;
        using var added = new DrawingButton(); changing.Children.Add(added);
        Assert.AreEqual("styled", added.Content);
        Assert.AreEqual(reads, stable.LogicalReads);
        changing.Children.Remove(added);
        Assert.IsNull(added.Content);
        Assert.AreEqual("styled", first.Content);
        Assert.AreEqual(reads, stable.LogicalReads);
    }

    [TestMethod]
    public void RemovingVisualBranchKeepsAChildStillLogicallyOwnedInTheScope()
    {
        using var root = new DrawingPanel { Theme = null };
        using var owner = new DrawingPanel { Theme = null };
        using var visual = new DrawingTemplatedControl { Theme = null };
        using var button = new DrawingButton { Theme = null };
        root.Children.Add(owner); root.Children.Add(visual);
        owner.LogicalOnlyChildren.Add(button); visual.Children.Add(button);
        using var styles = Sheet().AttachScope(root);
        root.Children.Remove(visual);
        Assert.AreEqual("styled", button.Content);
        owner.LogicalOnlyChildren.Remove(button);
        Assert.IsNull(button.Content);
        Assert.IsFalse(button.IsDisposed);
    }

    [TestMethod]
    public void MovingIntoANewBranchInTheSameTransactionKeepsTheExistingContribution()
    {
        using var root = new DrawingPanel { Theme = null };
        using var previous = new DrawingPanel { Theme = null };
        using var fresh = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        root.Children.Add(previous); previous.Children.Add(button);
        using var styles = Sheet().AttachScope(root);
        var changes = 0;
        button.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingButton.Content)) changes++; };
        using (DrawingStyles.BeginUpdate())
        {
            DrawingTree.MoveVisual(button, fresh.Children, 0);
            root.Children.Add(fresh); root.Children.Remove(previous);
        }
        Assert.AreEqual("styled", button.Content); Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void RetirementCallbackCanReattachTheCommittedRemovedBranch()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        root.Children.Add(button);
        using var styles = Sheet().AttachScope(root);
        button.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DrawingButton.Content) && button.Content is null && button.VisualParent is null)
                root.Children.Add(button);
        };
        root.Children.Remove(button);
        Assert.AreSame(root, button.VisualParent); Assert.AreEqual("styled", button.Content);
    }

    [TestMethod]
    public void ScopeStylesExistingAndFutureControlsAndWithdrawsOnRemoval()
    {
        using var scene = new DrawingScene();
        using var panel = new DrawingPanel(); scene.Children.Add(panel);
        using var first = new DrawingButton(); panel.Children.Add(first);
        var sheet = Sheet();
        using var host = sheet.AttachScope(scene);
        Assert.AreEqual("styled", first.Content);
        using var later = new DrawingButton(); panel.Children.Add(later);
        Assert.AreEqual("styled", later.Content);
        panel.Children.Remove(first); Assert.IsNull(first.Content);
        host.Dispose(); Assert.IsNull(later.Content);
        panel.Children.Add(first); Assert.IsNull(first.Content);
    }

    [TestMethod]
    public void MovingWithinScopeKeepsStyleAndLeavingScopeWithdrawsIt()
    {
        using var scene = new DrawingScene();
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var outside = new DrawingPanel();
        scene.Children.Add(first); scene.Children.Add(second);
        using var button = new DrawingButton(); first.Children.Add(button);
        using var host = Sheet().AttachScope(scene);
        var changes = 0; button.PropertyChanged += (_, e) =>
        { if (e.PropertyName == nameof(DrawingButton.Content)) changes++; };
        Assert.AreEqual("styled", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual("styled", button.Content);
        Assert.AreEqual(0, changes, "Moving inside a scope should retain its contribution.");
        DrawingTree.MoveVisual(button, outside.Children, 0);
        Assert.IsNull(button.Content);
        using var later = new DrawingButton(); second.Children.Add(later);
        Assert.AreEqual("styled", later.Content); // Existing host remains active.
    }

    [TestMethod]
    public void LogicalOnlyChildrenJoinAndLeaveTheScope()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        using var host = Sheet().AttachScope(panel);
        panel.LogicalOnlyChildren.Add(button);
        Assert.AreEqual("styled", button.Content);
        panel.LogicalOnlyChildren.Remove(button);
        Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void EarlierCollectionSubscriberFailureDoesNotHideCommittedChildFromHost()
    {
        using var panel = new DrawingPanel();
        var failure = new InvalidOperationException("notification failure");
        EventHandler throwing = (_, _) => throw failure;
        panel.Children.ContentsChanged += throwing;
        using var host = Sheet().AttachScope(panel);
        using var button = new DrawingButton();
        Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() => panel.Children.Add(button)));
        Assert.AreSame(panel, button.VisualParent);
        Assert.AreEqual("styled", button.Content);
        panel.Children.ContentsChanged -= throwing;
    }

    [TestMethod]
    public void CustomNotifyingCollectionTracksLaterMembership()
    {
        using var scene = new DrawingScene();
        using var container = new NotifyingContainer();
        scene.Children.Add(container);
        using var host = Sheet().AttachScope(scene);
        using var button = new DrawingButton();
        container.Children.Add(button);
        Assert.AreEqual("styled", button.Content);
        container.Children.Remove(button);
        Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void NestedStyleHostsUseCloserScopeRegardlessOfAttachOrder()
    {
        using var scene = new DrawingScene();
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        scene.Children.Add(panel); panel.Children.Add(button);
        var outer = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "outer") })
        });
        var inner = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, "inner") })
        });
        using var innerHost = inner.AttachScope(panel);
        using var outerHost = outer.AttachScope(scene);
        Assert.AreEqual("inner", button.Content);
        innerHost.Dispose(); Assert.AreEqual("outer", button.Content);
    }

    [TestMethod]
    public void PanelMovesRetainLogicalMembershipWithoutWalkingUnrelatedBranches()
    {
        using var scene = new DrawingScene();
        using var stable = new CountingPanel();
        using var items = new DrawingItemsControl
        {
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton { Theme = null }),
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack()),
            ItemsSource = new[] { 0, 1, 2 }
        };
        scene.Children.Add(stable); scene.Children.Add(items);
        using var scope = Sheet().AttachScope(scene);
        var first = items.ItemContainers[0];
        var button = (DrawingButton)first.TemplateRoot!;
        Assert.AreEqual("styled", button.Content);
        var reads = stable.LogicalReads;
        var duringMove = reads;
        first.AncestryChanged += (_, _) => duringMove = stable.LogicalReads;
        items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack());
        Assert.AreEqual(reads, duringMove, "Moving retained containers must not reconcile unrelated branches.");
        Assert.AreSame(first, items.ItemContainers[0]);
        Assert.AreEqual("styled", button.Content);
        // Removing the complete owner must not mistake now-detached internal edges for a root path.
        scene.Children.Remove(items);
        Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void ScopedVariableProviderFeedsAnotherSheetAndWithdrawsOnHostRemoval()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        var reader = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption", "fallback"))])]);
        var provider = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForClass("theme"), [],
                variables: [new DrawingStyleVariable("--caption", "inherited")])]);
        using var readerLease = reader.Attach(button);
        Assert.AreEqual("fallback", button.Content);
        using var ancestorOnly = provider.Attach(panel);
        panel.StyleClasses.Add("theme");
        Assert.AreEqual("fallback", button.Content,
            "A direct ancestor attachment does not implicitly attach the sheet to descendants.");
        using var host = provider.AttachScope(panel);
        Assert.AreEqual("inherited", button.Content);
        using var later = new DrawingButton();
        panel.Children.Add(later);
        using var laterReader = reader.Attach(later);
        Assert.AreEqual("inherited", later.Content);
        host.Dispose();
        Assert.AreEqual("fallback", button.Content);
        Assert.AreEqual("fallback", later.Content);
    }
}
