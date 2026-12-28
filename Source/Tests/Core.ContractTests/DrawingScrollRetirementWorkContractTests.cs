using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingScrollRetirementWorkContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate()
    { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    [TestMethod]
    public void ExitRangeReconcilesStyleMembershipOnceBeforeResettingReusableRows()
    {
        var resets = 0; var detached = 0; var scans = 0;
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(),
            ContainerRecycleLimit = 14, ItemTemplate = new DrawingRecyclingDataTemplate(
                item => new DrawingButton { Theme = null, Content = item },
                (root, item) => ((DrawingButton)root).Content = item,
                root => { Assert.AreEqual(1d, ((DrawingElement)root).Opacity, "Attached style must be withdrawn before Reset."); resets++; }) };
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
            [new DrawingStyleSetter(DrawingElement.OpacityProperty, .4)])]).AttachScope(items);
        items.SetRealizationIndexes(Enumerable.Range(0, 7)); var old = items.ItemContainers.ToArray();
        foreach (var container in old) container.VisualParentChanged += (_, _) => {
            if (container.VisualParent is null) { detached++; Assert.AreEqual(0, resets, "Tree callbacks run during detach, not after resetting a partially detached range."); } };
        var saved = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage is "Styles.Membership.Reconcile" or "Styles.Membership.Update") scans++; };
        try
        {
            items.SetRealizationIndexes(Enumerable.Range(7, 7));
            Assert.AreEqual(7, detached); Assert.AreEqual(7, resets); Assert.AreEqual(7, items.RecycledContainerCount);
            Assert.IsTrue(scans is >= 1 and <= 2, "At most one exit and one entry reconciliation, with a shared commit allowed.");
            Assert.IsTrue(old.All(c => !c.IsDisposed && c.Item is null));
            Assert.IsTrue(items.ItemContainers.All(c => ((DrawingElement)c.TemplateRoot!).Opacity == .4));
            TestContext.WriteLine($"7 exiting rows: {scans} scope scans (1 detach + 1 attach), {resets} resets, synchronous ownership notifications.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    public void DisjointSpatialGroupsShareOneExitAndOneEntryStyleMembershipCommit()
    {
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 30).ToArray(), ContainerRecycleLimit = 8,
            ItemTemplate = new DrawingRecyclingDataTemplate(item => new DrawingButton { Theme = null, Content = item },
                (root, item) => ((DrawingButton)root).Content = item, root => ((DrawingButton)root).Content = "") };
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingItemContainer>(),
            [new DrawingStyleSetter(DrawingElement.OpacityProperty, .4)])]).AttachScope(items);
        items.SetRealizationIndexes(new[] { 0, 1, 10, 11, 20, 21 });
        var saved = RenderPerformanceDiagnostics.Sink; var scans = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage is "Styles.Membership.Reconcile" or "Styles.Membership.Update") scans++; };
        try
        {
            items.SetRealizationIndexes(new[] { 1, 2, 11, 12, 21, 22 });
            Assert.IsTrue(scans is >= 1 and <= 2, "At most one exit and one entry reconciliation, with a shared commit allowed.");
            CollectionAssert.AreEqual(new[] { 1, 2, 11, 12, 21, 22 }, items.RealizationIndexes.ToArray());
            Assert.IsTrue(items.ItemContainers.All(container => container.Opacity == .4));
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ResetFailureCleansOtherRowsAndEnclosingStyleBatchDoesNotPoolStaleContributions(bool enclosingBatch)
    {
        var resets = 0; var roots = new List<DrawingButton>();
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 20).ToArray(),
            ContainerRecycleLimit = 6, ItemTemplate = new DrawingRecyclingDataTemplate(item => {
                var root = new DrawingButton { Theme = null, Content = item }; roots.Add(root); return root; },
                (root, item) => ((DrawingButton)root).Content = item,
                root => { resets++; if ((int)((DrawingButton)root).Content! == 1) throw new InvalidOperationException("reset"); }) };
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingItemContainer>(),
            [new DrawingStyleSetter(DrawingElement.OpacityProperty, .4)])]).AttachScope(items);
        items.SetRealizationIndexes(Enumerable.Range(0, 3));
        if (enclosingBatch)
        {
            using (DrawingStyles.BeginUpdate()) items.SetRealizationIndexes(Enumerable.Range(3, 3));
            Assert.AreEqual(0, resets); Assert.AreEqual(0, items.RecycledContainerCount);
            Assert.IsTrue(roots.Take(3).All(root => root.IsDisposed), "Stale outer-scope contributions must conservatively prevent pooling.");
        }
        else
        {
            Assert.Throws<Exception>(() => items.SetRealizationIndexes(Enumerable.Range(3, 3)));
            Assert.AreEqual(3, resets); Assert.IsTrue(roots[1].IsDisposed);
            Assert.IsTrue(roots.Skip(3).All(root => root.IsDisposed), "Uncommitted incoming candidates must be disposed after failure.");
        }
        items.Dispose(); Assert.IsTrue(roots.All(root => root.IsDisposed));
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    [TestMethod]
    public void ResetCanReplaceSourceWithoutRevivingOldItemsOrLeakingCandidates()
    {
        var roots = new List<DrawingTextBlock>(); var replace = true;
        using var items = new DrawingSpatialItemsControl { ItemsSource = new[] { 0, 1, 2, 3, 4, 5 }, ContainerRecycleLimit = 4 };
        items.ItemTemplate = new DrawingRecyclingDataTemplate(item => { var root = new DrawingTextBlock { Text = item!.ToString() }; roots.Add(root); return root; },
            (root, item) => ((DrawingTextBlock)root).Text = item!.ToString(), root => {
                if (replace) { replace = false; items.ItemsSource = new[] { 100, 101 }; } ((DrawingTextBlock)root).Text = ""; });
        items.SetRealizationIndexes(new[] { 0, 1 }); items.SetRealizationIndexes(new[] { 2, 3 });
        Assert.IsTrue(items.ItemContainers.All(c => (int)c.Item! >= 100));
        items.SetRealizationIndexes(new[] { 0, 1 });
        CollectionAssert.AreEqual(new[] { 100, 101 }, items.ItemContainers.Select(c => (int)c.Item!).ToArray());
        items.Dispose(); Assert.IsTrue(roots.All(root => root.IsDisposed));
    }
}
